using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Desktop_Frames.NativeDesktop
{
    /// <summary>
    /// A short animation where an icon in a desktop group is clicked: petals,
    /// a ripple or a few fireflies. It plays in a small click-through window
    /// that closes itself when the animation ends, so nothing runs between clicks.
    /// </summary>
    internal static class ClickEffects
    {
        public static readonly (string Id, string Name)[] Styles =
        {
            ("off", "关闭"), ("sakura", "樱花"), ("tide", "潮汐"), ("firefly", "萤火")
        };

        private const int MaxLive = 4;
        private const uint LVM_GETSELECTEDCOUNT = 0x1000 + 50;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        private static int _live;
        private static Point _lastPoint;
        private static long _lastTicks;

        public static string Current
        {
            get
            {
                string style = SettingsManager.ClickEffect ?? "sakura";
                return Styles.Any(s => s.Id == style) ? style : "sakura";
            }
        }

        /// <summary>
        /// Called from the low-level mouse hook for every left button press.
        /// It only queues work: the hook has to return at once.
        /// </summary>
        public static void OnMouseDown(int x, int y)
        {
            if (Current == "off") return;
            var app = System.Windows.Application.Current;
            if (app == null) return;
            app.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await PlayIfIconClicked(x, y); }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General, $"Click effect skipped: {ex.Message}");
                }
            }));
        }

        private static async Task PlayIfIconClicked(int x, int y)
        {
            IntPtr hwnd = DesktopChromeDpi.InPhysicalPixels(() => WindowFromPoint(new POINT { x = x, y = y }));
            if (ClassOf(hwnd) != "SysListView32" || ClassOf(GetParent(hwnd)) != "SHELLDLL_DefView") return;
            if (!InsideAGroup(x, y)) return;
            // Explorer selects the icon under the pointer when the press reaches it;
            // a press on empty desktop clears the selection instead.
            await Task.Delay(80);
            if (SelectedCount(hwnd) <= 0) return;
            PlayAtDevice(x, y, DesktopGroupHeaderManager.CurrentPlan?.Dpi ?? 0);
        }

        private static bool InsideAGroup(int x, int y)
        {
            DesktopLayoutPlan? plan = DesktopGroupHeaderManager.CurrentPlan;
            if (plan == null || !SettingsManager.ShowDesktopGroups) return true;
            int spacingX = Math.Max(1, plan.GridSpacingX);
            int spacingY = Math.Max(1, plan.GridSpacingY);
            int pad = spacingX / 4;
            bool anyGroup = false;
            foreach (DesktopLayoutGroup group in plan.Groups)
            {
                if (group.Columns <= 0) continue;
                anyGroup = true;
                int left = group.IconBoundingLeft - pad;
                int top = group.IconBoundingTop - pad;
                int right = group.IconBoundingLeft + (group.Columns * spacingX) + pad;
                int bottom = group.IconBoundingTop + (Math.Max(1, group.Rows) * spacingY) + pad;
                if (x >= left && x <= right && y >= top && y <= bottom) return true;
            }
            return !anyGroup;
        }

        /// <summary>Plays the chosen effect at a point given in desktop pixels.</summary>
        public static void PlayAtDevice(double x, double y, int desktopDpi)
        {
            double scale = DesktopChromeDpi.ScaleFor(desktopDpi);
            PlayAtDip(Current, x / scale, y / scale);
        }

        /// <summary>Plays an effect at a point given in DIPs; the quick panel uses this for its preview.</summary>
        public static void PlayAtDip(string style, double x, double y)
        {
            if (style == "off" || _live >= MaxLive) return;
            // A double-click is two presses on the same spot: one effect is enough.
            long now = Stopwatch.GetTimestamp();
            if ((now - _lastTicks) < Stopwatch.Frequency * 35 / 100 &&
                Math.Abs(x - _lastPoint.X) < 8 && Math.Abs(y - _lastPoint.Y) < 8) return;
            _lastTicks = now;
            _lastPoint = new Point(x, y);

            var window = new ClickEffectWindow(style, x, y);
            _live++;
            window.Closed += (_, _) => _live--;
            window.Show();
        }

        private static int SelectedCount(IntPtr listView)
        {
            IntPtr ok = SendMessageTimeout(listView, LVM_GETSELECTEDCOUNT, IntPtr.Zero, IntPtr.Zero,
                SMTO_ABORTIFHUNG, 150, out IntPtr result);
            return ok == IntPtr.Zero ? 0 : (int)result;
        }

        private static string ClassOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            var name = new StringBuilder(64);
            GetClassName(hwnd, name, name.Capacity);
            return name.ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);
    }

    /// <summary>One effect: a transparent window that ignores the mouse, animates once and closes.</summary>
    internal sealed class ClickEffectWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private static readonly Random Rng = new();

        private readonly Canvas _canvas = new() { IsHitTestVisible = false };
        private readonly List<Particle> _particles = new();
        private readonly Stopwatch _clock = new();
        private readonly double _duration;
        private bool _done;

        public ClickEffectWindow(string style, double x, double y)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Content = _canvas;

            // Each style draws in its own box around the click; the box is only as
            // large as the animation needs, so the transparent window stays cheap.
            (double width, double height, double originX, double originY) = style switch
            {
                "tide" => (240.0, 200.0, 120.0, 110.0),
                "firefly" => (220.0, 240.0, 110.0, 170.0),
                _ => (260.0, 300.0, 130.0, 110.0)
            };
            Width = width;
            Height = height;
            Left = x - originX;
            Top = y - originY;
            var origin = new Point(originX, originY);

            _duration = style switch
            {
                "tide" => 1.45,
                "firefly" => 1.9,
                _ => 1.7
            };
            switch (style)
            {
                case "tide": BuildTide(origin); break;
                case "firefly": BuildFireflies(origin); break;
                default: BuildSakura(origin); break;
            }

            SourceInitialized += (_, _) =>
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                int ex = GetWindowLong(handle, GWL_EXSTYLE);
                SetWindowLong(handle, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
            };
            Loaded += (_, _) =>
            {
                _clock.Start();
                CompositionTarget.Rendering += OnFrame;
                OnFrame(this, EventArgs.Empty);
            };
            Closed += (_, _) => CompositionTarget.Rendering -= OnFrame;
        }

        /// <summary>
        /// Draws each style at a few moments into PNGs (style-ms.png) without showing
        /// a window, so the animation can be checked frame by frame.
        /// </summary>
        public static void SaveFrames(string directory)
        {
            System.IO.Directory.CreateDirectory(directory);
            foreach ((string id, _) in ClickEffects.Styles)
            {
                if (id == "off") continue;
                // One window per style, so every frame shows the same particles moving on.
                var window = new ClickEffectWindow(id, 0, 0);
                var canvas = window._canvas;
                window.Content = null;
                var backdrop = new Border
                {
                    Width = window.Width, Height = window.Height,
                    Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x3B, 0x4A)),
                    Child = canvas
                };
                foreach (int ms in new[] { 60, 200, 450, 800, 1200 })
                {
                    foreach (Particle particle in window._particles) particle.Update(ms / 1000.0);
                    backdrop.Measure(new Size(window.Width, window.Height));
                    backdrop.Arrange(new Rect(0, 0, window.Width, window.Height));
                    backdrop.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)(window.Width * 2), (int)(window.Height * 2), 192, 192, PixelFormats.Pbgra32);
                    bitmap.Render(backdrop);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, $"{id}-{ms:0000}.png"));
                    encoder.Save(stream);
                }
                window.Close();
            }
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            if (_done) return;
            double t = _clock.Elapsed.TotalSeconds;
            if (t >= _duration)
            {
                _done = true;
                CompositionTarget.Rendering -= OnFrame;
                Close();
                return;
            }
            foreach (Particle particle in _particles) particle.Update(t);
        }

        private static double Between(double low, double high) => low + (Rng.NextDouble() * (high - low));

        private static double Envelope(double t, double fadeIn, double life)
        {
            if (t <= 0 || t >= life) return 0;
            double rise = Math.Min(1, t / fadeIn);
            double fall = Math.Min(1, (life - t) / (life * 0.45));
            return Math.Max(0, Math.Min(rise, fall));
        }

        // ---------- sakura: petals pop out of the icon and drift down ----------

        private static readonly Geometry PetalShape = Frozen(Geometry.Parse(
            "M0,8 C-5.5,4 -6,-3 -2.6,-7.5 L0,-5.4 L2.6,-7.5 C6,-3 5.5,4 0,8 Z"));

        private void BuildSakura(Point origin)
        {
            AddBloom(origin, Color.FromRgb(0xFF, 0xC8, 0xDA), 26, 0.45);
            int count = 13;
            for (int i = 0; i < count; i++)
            {
                double angle = (-90 + Between(-75, 75)) * Math.PI / 180;
                double speed = Between(70, 175);
                double size = Between(0.75, 1.35);
                bool deep = Rng.NextDouble() < 0.35;
                var fill = new RadialGradientBrush(
                    Color.FromRgb(0xFF, 0xF6, 0xF9),
                    deep ? Color.FromRgb(0xF4, 0x8F, 0xB1) : Color.FromRgb(0xF9, 0xB8, 0xCE))
                { GradientOrigin = new Point(0.5, 0.75), Center = new Point(0.5, 0.6), RadiusX = 0.7, RadiusY = 0.7 };
                fill.Freeze();
                var petal = new Path
                {
                    Data = PetalShape,
                    Fill = fill,
                    Stroke = new SolidColorBrush(Color.FromArgb(0x55, 0xE0, 0x7A, 0x9C)),
                    StrokeThickness = 0.5
                };
                double vx = Math.Cos(angle) * speed;
                double vy = Math.Sin(angle) * speed;
                double spin = Between(-260, 260);
                double startRotation = Between(0, 360);
                double flip = Between(5, 9);
                double sway = Between(8, 18);
                double swayRate = Between(3, 5.5);
                double phase = Between(0, Math.PI * 2);
                double delay = Between(0, 0.12);
                double life = Between(1.25, 1.65);
                AddParticle(petal, origin, (t, place) =>
                {
                    double local = t - delay;
                    if (local < 0) { place(0, 0, 0, 0, size, size); return; }
                    // Light petals: drag slows the burst, then gravity and a sideways sway take over.
                    double drag = (1 - Math.Exp(-2.2 * local)) / 2.2;
                    double px = (vx * drag) + (Math.Sin((local * swayRate) + phase) * sway * Math.Min(1, local * 2));
                    double py = (vy * drag) + (95 * local * local);
                    double rotation = startRotation + (spin * local);
                    double flutter = Math.Cos((local * flip) + phase);
                    // The petal turning over in the air shows as its width narrowing and widening.
                    place(px, py, rotation, Envelope(local, 0.08, life), size * (0.35 + (0.65 * Math.Abs(flutter))), size);
                });
            }
        }

        // ---------- tide: rings spread on the water and a few drops jump ----------

        private void BuildTide(Point origin)
        {
            Color ring = Color.FromRgb(0x4F, 0xB6, 0xDE);
            for (int i = 0; i < 3; i++)
            {
                double delay = i * 0.2;
                var ellipse = new Ellipse
                {
                    Stroke = new SolidColorBrush(i == 0 ? Color.FromRgb(0x9E, 0xE2, 0xF7) : ring),
                    StrokeThickness = 2.4,
                    Fill = i == 0
                        ? new SolidColorBrush(Color.FromArgb(0x30, 0x9A, 0xE0, 0xF5))
                        : Brushes.Transparent
                };
                _canvas.Children.Add(ellipse);
                _particles.Add(new Particle(t =>
                {
                    double local = t - delay;
                    double life = 1.05;
                    if (local <= 0 || local >= life) { ellipse.Opacity = 0; return; }
                    double k = local / life;
                    double eased = 1 - Math.Pow(1 - k, 3);
                    double radius = 4 + (eased * (95 - (i * 14)));
                    ellipse.Width = radius * 2;
                    ellipse.Height = radius * 2 * 0.55;
                    Canvas.SetLeft(ellipse, origin.X - radius);
                    Canvas.SetTop(ellipse, origin.Y - (radius * 0.55));
                    ellipse.StrokeThickness = 2.6 - (1.9 * k);
                    ellipse.Opacity = Math.Min(1, local / 0.06) * (1 - k);
                }));
            }

            for (int i = 0; i < 7; i++)
            {
                double angle = (-90 + Between(-55, 55)) * Math.PI / 180;
                double speed = Between(110, 190);
                double size = Between(3, 5.5);
                var drop = new Ellipse
                {
                    Width = size,
                    Height = size * 1.25,
                    Fill = new RadialGradientBrush(Colors.White, Color.FromRgb(0x8F, 0xD9, 0xF2))
                };
                double vx = Math.Cos(angle) * speed * 0.55;
                double vy = Math.Sin(angle) * speed;
                double delay = Between(0.02, 0.1);
                AddParticle(drop, origin, (t, place) =>
                {
                    double local = t - delay;
                    if (local < 0) { place(0, 0, 0, 0, 1, 1); return; }
                    double py = (vy * local) + (420 * local * local);
                    // A drop disappears where it lands back on the water.
                    double opacity = py > 6 && local > 0.2 ? 0 : Envelope(local, 0.05, 0.9);
                    place(vx * local, py, 0, opacity, 1, 1);
                });
            }
        }

        // ---------- firefly: a handful of soft lights rise and twinkle ----------

        private void BuildFireflies(Point origin)
        {
            AddBloom(origin, Color.FromRgb(0xF4, 0xFF, 0xB0), 22, 0.35);
            for (int i = 0; i < 12; i++)
            {
                bool warm = Rng.NextDouble() < 0.5;
                Color core = warm ? Color.FromRgb(0xFF, 0xF1, 0x9A) : Color.FromRgb(0xE4, 0xFF, 0x9C);
                double size = Between(18, 30);
                var glow = new RadialGradientBrush();
                glow.GradientStops.Add(new GradientStop(Colors.White, 0));
                glow.GradientStops.Add(new GradientStop(core, 0.22));
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, core.R, core.G, core.B), 0.45));
                glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, core.R, core.G, core.B), 1));
                glow.Freeze();
                var light = new Ellipse { Width = size, Height = size, Fill = glow };

                double startX = Between(-22, 22);
                double startY = Between(-12, 10);
                double rise = Between(40, 80);
                double drift = Between(-34, 34);
                double wander = Between(6, 14);
                double rate = Between(2.5, 4.5);
                double twinkle = Between(7, 12);
                double phase = Between(0, Math.PI * 2);
                double delay = Between(0, 0.35);
                double life = Between(1.2, 1.5);
                AddParticle(light, origin, (t, place) =>
                {
                    double local = t - delay;
                    if (local < 0) { place(startX, startY, 0, 0, 1, 1); return; }
                    double px = startX + (drift * local) + (Math.Sin((local * rate) + phase) * wander);
                    double py = startY - (rise * local) - (8 * local * local);
                    double shimmer = 0.55 + (0.45 * Math.Sin((local * twinkle) + phase));
                    double glowSize = 0.8 + (0.25 * shimmer);
                    place(px, py, 0, Envelope(local, 0.18, life) * shimmer, glowSize, glowSize);
                });
            }
        }

        // ---------- shared pieces ----------

        private void AddBloom(Point origin, Color color, double maxRadius, double peak)
        {
            var brush = new RadialGradientBrush(Color.FromArgb(0xC0, color.R, color.G, color.B),
                Color.FromArgb(0, color.R, color.G, color.B));
            brush.Freeze();
            var bloom = new Ellipse { Fill = brush };
            _canvas.Children.Add(bloom);
            _particles.Add(new Particle(t =>
            {
                double life = 0.45;
                if (t >= life) { bloom.Opacity = 0; return; }
                double k = t / life;
                double radius = 6 + ((1 - Math.Pow(1 - k, 2)) * maxRadius);
                bloom.Width = bloom.Height = radius * 2;
                Canvas.SetLeft(bloom, origin.X - radius);
                Canvas.SetTop(bloom, origin.Y - radius);
                bloom.Opacity = peak * (1 - k);
            }));
        }

        private delegate void Place(double x, double y, double rotation, double opacity, double scaleX, double scaleY);

        /// <summary>
        /// Adds a shape centred on the click. The motion callback receives the time
        /// and a setter for offset, rotation, opacity and scale.
        /// </summary>
        private void AddParticle(Shape shape, Point origin, Action<double, Place> motion)
        {
            shape.IsHitTestVisible = false;
            shape.RenderTransformOrigin = new Point(0.5, 0.5);
            var scale = new ScaleTransform();
            var rotate = new RotateTransform();
            var move = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(rotate);
            group.Children.Add(move);
            shape.RenderTransform = group;
            shape.Opacity = 0;

            double width = shape.Width;
            double height = shape.Height;
            if (shape is Path petal)
            {
                // The petal is drawn around 0,0; move it into a box of its own size
                // so the transform origin is the middle of the petal.
                Rect bounds = petal.Data.Bounds;
                width = bounds.Width;
                height = bounds.Height;
                Geometry shifted = petal.Data.Clone();
                shifted.Transform = new TranslateTransform(-bounds.Left, -bounds.Top);
                shifted.Freeze();
                petal.Data = shifted;
                petal.Stretch = Stretch.None;
                petal.Width = width;
                petal.Height = height;
            }
            Canvas.SetLeft(shape, origin.X - (width / 2));
            Canvas.SetTop(shape, origin.Y - (height / 2));
            _canvas.Children.Add(shape);

            _particles.Add(new Particle(t => motion(t, (x, y, rotation, opacity, scaleX, scaleY) =>
            {
                move.X = x;
                move.Y = y;
                rotate.Angle = rotation;
                scale.ScaleX = scaleX;
                scale.ScaleY = scaleY;
                shape.Opacity = Math.Max(0, Math.Min(1, opacity));
            })));
        }

        private static Geometry Frozen(Geometry geometry)
        {
            geometry.Freeze();
            return geometry;
        }

        private sealed class Particle
        {
            private readonly Action<double> _update;
            public Particle(Action<double> update) => _update = update;
            public void Update(double t) => _update(t);
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    }
}

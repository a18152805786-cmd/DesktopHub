using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Desktop_Frames.NativeDesktop;

namespace Desktop_Frames
{
    /// <summary>
    /// The everyday face of DesktopHub: a small card above the tray with the
    /// four switches a person actually uses and two buttons. Everything else
    /// stays in the full options window, one click away under "更多设置".
    /// </summary>
    internal sealed class QuickPanelWindow : Window
    {
        private static QuickPanelWindow? _open;
        private static DateTime _closedAt = DateTime.MinValue;

        private static readonly Color Ink = Color.FromRgb(0x24, 0x22, 0x20);
        private static readonly Color Muted = Color.FromRgb(0x8C, 0x86, 0x7F);
        private static readonly Color Paper = Color.FromRgb(0xFC, 0xFB, 0xF9);
        private static readonly Color Line = Color.FromRgb(0xEE, 0xEA, 0xE5);
        private static readonly Color Hover = Color.FromRgb(0xF4, 0xF1, 0xED);
        private static readonly Color Accent = Color.FromRgb(0x4E, 0x7D, 0x6E);
        private static readonly Color AccentSoft = Color.FromRgb(0xE6, 0xEF, 0xEB);
        private static readonly Color Off = Color.FromRgb(0xD9, 0xD5, 0xCF);
        private static readonly Color Warn = Color.FromRgb(0xB0, 0x5E, 0x3C);

        private static readonly FontFamily TextFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        private static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        private readonly TextBlock _subtitle = new TextBlock();
        private readonly TextBlock _message = new TextBlock();
        private readonly Border _messageBox = new Border();
        private readonly TextBlock _editLabel = new TextBlock();
        private readonly TextBlock _editHint = new TextBlock();
        private Switch? _groupsSwitch;
        private bool _closing;

        /// <summary>Opens the panel, or closes it when it is already open (a second tray click).</summary>
        public static void Toggle()
        {
            if (_open != null) { _open.CloseOnce(); return; }
            // The click that deactivated the panel arrives a moment later as a
            // tray click; without this it would reopen the panel at once.
            if ((DateTime.Now - _closedAt).TotalMilliseconds < 300) return;
            _open = new QuickPanelWindow();
            _open.Show();
            _open.Activate();
        }

        /// <summary>Shows the panel, saves it as a PNG once it has settled, then calls done.</summary>
        public static void Snapshot(string path, Action done)
        {
            var window = new QuickPanelWindow { ShowActivated = false };
            window.Show();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                var visual = (FrameworkElement)window.Content;
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)Math.Ceiling(visual.ActualWidth * scale) + 32, (int)Math.Ceiling(visual.ActualHeight * scale) + 32,
                    96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using (var stream = System.IO.File.Create(path)) encoder.Save(stream);
                window.CloseOnce();
                done();
            };
            timer.Start();
        }

        private QuickPanelWindow()
        {
            Title = "DesktopHub";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 372;
            SizeToContent = SizeToContent.Height;
            FontFamily = TextFont;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            var card = new Border
            {
                Margin = new Thickness(16),
                Background = new SolidColorBrush(Paper),
                BorderBrush = new SolidColorBrush(Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(20, 20, 20, 14),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.16, Color = Colors.Black }
            };
            var stack = new StackPanel();
            card.Child = stack;
            Content = card;

            stack.Children.Add(BuildHeader());
            stack.Children.Add(Rule(new Thickness(0, 16, 0, 6)));

            _groupsSwitch = AddRow(stack, "", "桌面分组", "在桌面上显示分组标题和边框",
                SettingsManager.ShowDesktopGroups, SetGroups);
            AddRow(stack, "", "自动整理", "新放到桌面的文件会自动归类",
                SettingsManager.EnableAutoOrganize, SetAutoOrganize);
            AddRow(stack, "", "显示桌面图标", "关闭后桌面变干净，图标不会被删除",
                !SettingsManager.HideDesktopElementsOnStart, SetIconsVisible);
            AddRow(stack, "", "开机启动", "开机后自动运行 DesktopHub",
                TrayManager.IsStartWithWindows, SetStartWithWindows);
            stack.Children.Add(BuildEffectPicker());

            stack.Children.Add(Rule(new Thickness(0, 6, 0, 16)));
            stack.Children.Add(BuildButtons());

            _editHint.Text = "拖动分组标题可移动分组，拖动边框可调整大小";
            _editHint.FontSize = 12;
            _editHint.Foreground = new SolidColorBrush(Muted);
            _editHint.Margin = new Thickness(2, 10, 0, 0);
            _editHint.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(_editHint);

            _message.FontSize = 12.5;
            _message.TextWrapping = TextWrapping.Wrap;
            _messageBox.Child = _message;
            _messageBox.CornerRadius = new CornerRadius(10);
            _messageBox.Padding = new Thickness(12, 9, 12, 9);
            _messageBox.Margin = new Thickness(0, 12, 0, 0);
            stack.Children.Add(_messageBox);

            stack.Children.Add(BuildFooter());

            RefreshState();
            HideMessage();

            Loaded += (s, e) => { PlaceAboveTray(); AnimateIn(); };
            SizeChanged += (s, e) => PlaceAboveTray();
            // Closing deactivates the window, so every path goes through CloseOnce:
            // a second Close() while closing throws and takes the whole app down.
            Closing += (s, e) => _closing = true;
            Deactivated += (s, e) => { if (IsLoaded) CloseOnce(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) CloseOnce(); };
            Closed += (s, e) => { _open = null; _closedAt = DateTime.Now; };
        }

        private void CloseOnce()
        {
            if (_closing) return;
            _closing = true;
            Close();
        }

        // ---------- layout pieces ----------

        private UIElement BuildHeader()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Border
            {
                Width = 40, Height = 40,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Accent),
                Margin = new Thickness(0, 0, 14, 0),
                Child = new TextBlock
                {
                    Text = "", FontFamily = IconFont, FontSize = 18,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            grid.Children.Add(badge);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = "我的桌面", FontSize = 17, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Ink)
            });
            _subtitle.FontSize = 12.5;
            _subtitle.Foreground = new SolidColorBrush(Muted);
            _subtitle.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(_subtitle);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            return grid;
        }

        private Switch AddRow(Panel parent, string glyph, string title, string detail, bool on, Func<bool, string?> apply)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(-10, 0, -10, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new Border
            {
                Width = 34, Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(AccentSoft),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = glyph, FontFamily = IconFont, FontSize = 15,
                    Foreground = new SolidColorBrush(Accent),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            grid.Children.Add(icon);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Ink)
            });
            text.Children.Add(new TextBlock
            {
                Text = detail, FontSize = 12, Margin = new Thickness(0, 2, 8, 0),
                Foreground = new SolidColorBrush(Muted), TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var toggle = new Switch(on) { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(toggle, 2);
            grid.Children.Add(toggle);
            row.Child = grid;

            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Hover);
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) =>
            {
                bool wanted = !toggle.IsOn;
                toggle.IsOn = wanted;
                string? problem;
                try { problem = apply(wanted); }
                catch (Exception ex)
                {
                    LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Quick panel '{title}': {ex.Message}");
                    problem = "没能改好这一项，请再试一次。";
                }
                if (problem != null) { toggle.IsOn = !wanted; ShowMessage(problem, true); }
                else HideMessage();
                RefreshState();
            };
            parent.Children.Add(row);
            return toggle;
        }

        /// <summary>
        /// "点击特效": four small chips. Picking one saves it and plays it once on
        /// the chip itself, so the choice is seen rather than described.
        /// </summary>
        private UIElement BuildEffectPicker()
        {
            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.Children.Add(new Border
            {
                Width = 34, Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(AccentSoft),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "\uE734", FontFamily = IconFont, FontSize = 15,
                    Foreground = new SolidColorBrush(Accent),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = "点击特效", FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Ink)
            });
            text.Children.Add(new TextBlock
            {
                Text = "点分组里的图标时，飘出一点小动画", FontSize = 12, Margin = new Thickness(0, 2, 8, 0),
                Foreground = new SolidColorBrush(Muted), TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(text, 1);
            head.Children.Add(text);
            panel.Children.Add(head);

            var chips = new System.Windows.Controls.Primitives.UniformGrid { Columns = ClickEffects.Styles.Length, Margin = new Thickness(46, 10, 0, 6) };
            var all = new System.Collections.Generic.List<(string Id, Border Chip, TextBlock Label)>();
            foreach ((string id, string name) in ClickEffects.Styles)
            {
                var label = new TextBlock
                {
                    Text = name, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                content.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 8, Height = 8, Margin = new Thickness(0, 1, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = new SolidColorBrush(EffectColor(id))
                });
                content.Children.Add(label);
                var chip = new Border
                {
                    Height = 30,
                    Margin = new Thickness(0, 0, 6, 0),
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = content
                };
                all.Add((id, chip, label));
                chip.MouseLeftButtonUp += (s, e) =>
                {
                    SettingsManager.ClickEffect = id;
                    SettingsManager.SaveSettings();
                    PaintChips(all);
                    Point middle = chip.TranslatePoint(new Point(chip.ActualWidth / 2, chip.ActualHeight / 2), this);
                    ClickEffects.PlayAtDip(id, Left + middle.X, Top + middle.Y);
                    e.Handled = true;
                };
                chips.Children.Add(chip);
            }
            PaintChips(all);
            panel.Children.Add(chips);
            return panel;
        }

        private static void PaintChips(System.Collections.Generic.List<(string Id, Border Chip, TextBlock Label)> chips)
        {
            string current = ClickEffects.Current;
            foreach ((string id, Border chip, TextBlock label) in chips)
            {
                bool on = id == current;
                chip.Background = new SolidColorBrush(on ? Accent : Colors.White);
                chip.BorderBrush = new SolidColorBrush(on ? Accent : Line);
                label.Foreground = new SolidColorBrush(on ? Colors.White : Ink);
            }
        }

        private static Color EffectColor(string id) => id switch
        {
            "sakura" => Color.FromRgb(0xF4, 0x9A, 0xBA),
            "tide" => Color.FromRgb(0x5C, 0xC0, 0xE4),
            "firefly" => Color.FromRgb(0xE2, 0xD2, 0x4A),
            _ => Off
        };

        private UIElement BuildButtons()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var tidyLabel = new TextBlock();
            Border tidy = PillButton("", "重新整理桌面", tidyLabel, primary: true, onClick: Tidy);
            grid.Children.Add(tidy);

            Border edit = PillButton("", "调整分组", _editLabel, primary: false, onClick: ToggleEdit);
            Grid.SetColumn(edit, 2);
            grid.Children.Add(edit);
            return grid;
        }

        private static Border PillButton(string glyph, string label, TextBlock labelBlock, bool primary, Action onClick)
        {
            Color fill = primary ? Accent : Colors.White;
            Color hover = primary ? Color.FromRgb(0x43, 0x6D, 0x60) : Hover;
            Color ink = primary ? Colors.White : Ink;

            labelBlock.Text = label;
            labelBlock.FontSize = 13;
            labelBlock.FontWeight = FontWeights.SemiBold;
            labelBlock.Foreground = new SolidColorBrush(ink);
            labelBlock.VerticalAlignment = VerticalAlignment.Center;

            var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = IconFont, FontSize = 13,
                Foreground = new SolidColorBrush(ink),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 8, 0)
            });
            content.Children.Add(labelBlock);

            var button = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(fill),
                BorderBrush = new SolidColorBrush(primary ? Accent : Line),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = content
            };
            button.MouseEnter += (s, e) => button.Background = new SolidColorBrush(hover);
            button.MouseLeave += (s, e) => button.Background = new SolidColorBrush(fill);
            button.MouseLeftButtonUp += (s, e) => onClick();
            return button;
        }

        private UIElement BuildFooter()
        {
            var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock more = Link("更多设置", () =>
            {
                CloseOnce();
                // Open the options window after the panel has gone, not inside its close.
                Dispatcher.BeginInvoke(new Action(OptionsFormManager.ShowOptionsForm));
            });
            grid.Children.Add(more);

            TextBlock quit = Link("退出", () =>
            {
                CloseOnce();
                Dispatcher.BeginInvoke(new Action(() => System.Windows.Application.Current.Shutdown()));
            });
            Grid.SetColumn(quit, 1);
            grid.Children.Add(quit);
            return grid;
        }

        private static TextBlock Link(string text, Action onClick)
        {
            var link = new TextBlock
            {
                Text = text, FontSize = 12.5, Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(Muted), Padding = new Thickness(2, 4, 2, 2)
            };
            link.MouseEnter += (s, e) => link.Foreground = new SolidColorBrush(Ink);
            link.MouseLeave += (s, e) => link.Foreground = new SolidColorBrush(Muted);
            link.MouseLeftButtonUp += (s, e) => onClick();
            return link;
        }

        private static Border Rule(Thickness margin) =>
            new Border { Height = 1, Background = new SolidColorBrush(Line), Margin = margin };

        // ---------- what the controls do ----------

        private static string? SetGroups(bool on)
        {
            SettingsManager.ShowDesktopGroups = on;
            SettingsManager.SaveSettings();
            if (!on)
            {
                DesktopGroupHeaderManager.EditMode = false;
                DesktopGroupHeaderManager.CloseAll();
                return null;
            }
            if (DesktopGroupHeaderManager.CurrentPlan is DesktopLayoutPlan plan)
            {
                DesktopGroupHeaderManager.Show(plan);
                return null;
            }
            // Nothing was ever laid out on this computer: lay it out now.
            return RunTidy();
        }

        private static string? SetAutoOrganize(bool on)
        {
            SettingsManager.EnableAutoOrganize = on;
            SettingsManager.SaveSettings();
            if (on) AutoOrganizeManager.Start(); else AutoOrganizeManager.Stop();
            return null;
        }

        private static string? SetIconsVisible(bool on)
        {
            SettingsManager.HideDesktopElementsOnStart = !on;
            if (on) SettingsManager.HideDesktopElementsOnAllFramesHide = false;
            SettingsManager.SaveSettings();
            DesktopIconManager.SetDesktopIconsVisible(on);
            return null;
        }

        private static string? SetStartWithWindows(bool on)
        {
            if (TrayManager.Instance == null) return "暂时改不了，请稍后再试。";
            TrayManager.Instance.ToggleStartWithWindows(on);
            return null;
        }

        private void Tidy()
        {
            ShowMessage("正在整理…", false);
            // Let the message paint before the layout work blocks the UI thread.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                string? problem = RunTidy();
                if (problem == null)
                {
                    if (!SettingsManager.ShowDesktopGroups)
                    {
                        SettingsManager.ShowDesktopGroups = true;
                        SettingsManager.SaveSettings();
                        if (_groupsSwitch != null) _groupsSwitch.IsOn = true;
                    }
                    ShowMessage("整理好了，新放的图标也已经归到对应分组。", false);
                }
                else ShowMessage(problem, true);
                RefreshState();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>Runs the same refresh as the tray, but answers in words a person can act on.</summary>
        private static string? RunTidy()
        {
            bool wasShown = SettingsManager.ShowDesktopGroups;
            try
            {
                SettingsManager.ShowDesktopGroups = true;
                DesktopLayoutRefreshCommand.Run(DesktopGroupHeaderManager.AuditDirectory);
                return null;
            }
            catch (Exception ex)
            {
                SettingsManager.ShowDesktopGroups = wasShown;
                if (!wasShown) DesktopGroupHeaderManager.CloseAll();
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Quick panel tidy failed: {ex}");
                return Explain(ex.Message);
            }
        }

        internal static string Explain(string reason)
        {
            if (reason.Contains("AUTO_ARRANGE"))
                return "请先在桌面空白处右键 → 查看，取消勾选「自动排列图标」，再点一次整理。";
            if (reason.Contains("TOO_TALL") || reason.Contains("TOO_NARROW") || reason.Contains("NO_ALIGNED_COLUMN") || reason.Contains("CAPACITY"))
                return "桌面图标有点多，屏幕放不下所有分组。可以把不常用的图标收进文件夹，或在「显示设置」里把缩放调小一档，再试一次。";
            return "这次没能排好，请稍后再试。如果一直不行，可以把这句话截图发给帮你装电脑的人。\n（" + FirstLine(reason) + "）";
        }

        private static string FirstLine(string text)
        {
            string line = text.Split('\n')[0].Trim();
            return line.Length <= 80 ? line : line.Substring(0, 77) + "...";
        }

        private void ToggleEdit()
        {
            if (DesktopGroupHeaderManager.CurrentPlan == null || !SettingsManager.ShowDesktopGroups)
            {
                ShowMessage("先打开「桌面分组」，或点「重新整理桌面」排出分组，再来调整。", true);
                return;
            }
            DesktopGroupHeaderManager.ToggleEditMode();
            HideMessage();
            RefreshState();
        }

        // ---------- state ----------

        private void RefreshState()
        {
            DesktopLayoutPlan? plan = DesktopGroupHeaderManager.CurrentPlan;
            int groups = plan?.Groups.Count(g => g.PlannedItemCount > 0) ?? 0;
            string layout = !SettingsManager.ShowDesktopGroups ? "分组已隐藏"
                : groups > 0 ? $"{groups} 个分组"
                : "还没有排过分组";
            string organize = SettingsManager.EnableAutoOrganize ? "自动整理中" : "自动整理已关闭";
            _subtitle.Text = layout + "  ·  " + organize;

            bool editing = DesktopGroupHeaderManager.EditMode;
            _editLabel.Text = editing ? "完成调整" : "调整分组";
            _editHint.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowMessage(string text, bool problem)
        {
            _message.Text = text;
            _message.Foreground = new SolidColorBrush(problem ? Warn : Accent);
            _messageBox.Background = new SolidColorBrush(problem ? Color.FromRgb(0xFA, 0xEE, 0xE8) : AccentSoft);
            _messageBox.Visibility = Visibility.Visible;
        }

        private void HideMessage() => _messageBox.Visibility = Visibility.Collapsed;

        private void PlaceAboveTray()
        {
            Rect area = SystemParameters.WorkArea;
            double bottom = area.Bottom;
            // An auto-hidden taskbar leaves the work area at full height, but it
            // slides back up while the mouse is down there, over the footer.
            if (Math.Abs(area.Bottom - SystemParameters.PrimaryScreenHeight) < 1) bottom -= 52;
            Left = area.Right - ActualWidth + 4;
            Top = bottom - ActualHeight + 4;
        }

        private void AnimateIn()
        {
            var duration = TimeSpan.FromMilliseconds(180);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            var shift = new TranslateTransform(0, 10);
            ((Border)Content).RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = ease });
        }

        /// <summary>A pill switch: grey when off, accent when on, the knob sliding between.</summary>
        private sealed class Switch : Border
        {
            private readonly Border _knob;
            private bool _on;

            public Switch(bool on)
            {
                Width = 42; Height = 24;
                CornerRadius = new CornerRadius(12);
                Margin = new Thickness(8, 0, 0, 0);
                _knob = new Border
                {
                    Width = 18, Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.18 }
                };
                Child = _knob;
                _on = on;
                Background = new SolidColorBrush(on ? Accent : Off);
                _knob.Margin = new Thickness(on ? 21 : 3, 0, 0, 0);
            }

            public bool IsOn
            {
                get => _on;
                set
                {
                    if (_on == value) return;
                    _on = value;
                    var duration = TimeSpan.FromMilliseconds(160);
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    _knob.BeginAnimation(MarginProperty, new ThicknessAnimation(
                        new Thickness(value ? 21 : 3, 0, 0, 0), duration) { EasingFunction = ease });
                    var brush = new SolidColorBrush(((SolidColorBrush)Background).Color);
                    Background = brush;
                    brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(value ? Accent : Off, duration));
                }
            }
        }
    }
}

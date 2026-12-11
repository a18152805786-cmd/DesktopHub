using DesktopFrames;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Desktop_Frames.Localization;
using Desktop_Frames.NativeDesktop;
using Desktop_Frames.Search;
using System.IO;

namespace Desktop_Frames
{
    public partial class App : Application
    {
        private TrayManager _trayManager;
        private TargetChecker _targetChecker;
        private static bool _desktopIsShown = false;
        private static Mutex _mutex;
        private const string UNIQUE_APP_NAME = "Global\\DesktopFramesPlus_Mutex_UniqueId_v2";



        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // DesktopHub lives in the tray and is closed explicitly from the tray
            // menu. Without this, momentarily closing the last window - which is
            // exactly what rebuilding the desktop group headers does when no
            // Frame is open - would terminate the application.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (e.Args.Any(arg => arg.StartsWith("--native-final-", StringComparison.OrdinalIgnoreCase)))
                NonActivatingWindow.CertificationInteractionMode = true;
            // --- 1. INITIALIZE PROFILES & SETTINGS FIRST ---
            // This ensures we know the user's true DisableSingleInstance preference immediately
            try
            {
                ProfileManager.Initialize();
                System.IO.Directory.SetCurrentDirectory(ProfileManager.CurrentProfileDir);
                SettingsManager.LoadSettings();
                // Before any window is built, or half the interface would be
                // laid out in the language the setting is replacing.
                Desktop_Frames.Localization.Strings.SetLanguage(SettingsManager.Language);

                string? spotSearchRegression = e.Args.FirstOrDefault(arg =>
                    arg.StartsWith("--spotsearch-regression=", StringComparison.OrdinalIgnoreCase));
                if (spotSearchRegression != null)
                {
                    SpotSearchRegressionHarness.Run(spotSearchRegression.Substring("--spotsearch-regression=".Length));
                    Shutdown(0);
                    return;
                }

                // Renders the quick panel to a PNG and exits; used to review its look
                // without disturbing the DesktopHub that is already running.
                string? panelSnapshot = e.Args.FirstOrDefault(arg =>
                    arg.StartsWith("--quick-panel-snapshot=", StringComparison.OrdinalIgnoreCase));
                if (panelSnapshot != null)
                {
                    QuickPanelWindow.Snapshot(panelSnapshot.Substring("--quick-panel-snapshot=".Length).Trim('"'),
                        () => Shutdown(0));
                    return;
                }

                // Review aid: plays one effect for real in the middle of the primary screen, then exits.
                string? effectDemo = e.Args.FirstOrDefault(arg =>
                    arg.StartsWith("--click-effect-demo=", StringComparison.OrdinalIgnoreCase));
                if (effectDemo != null)
                {
                    string style = effectDemo.Substring("--click-effect-demo=".Length).Trim('"');
                    Desktop_Frames.NativeDesktop.ClickEffects.PlayAtDip(style,
                        SystemParameters.PrimaryScreenWidth / 2, SystemParameters.PrimaryScreenHeight / 2);
                    var demoTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                    demoTimer.Tick += (_, _) => { demoTimer.Stop(); Shutdown(0); };
                    demoTimer.Start();
                    return;
                }

                // Review aid: draws a few frames of every click effect into a folder, then exits.
                string? effectSnapshot = e.Args.FirstOrDefault(arg =>
                    arg.StartsWith("--click-effect-snapshot=", StringComparison.OrdinalIgnoreCase));
                if (effectSnapshot != null)
                {
                    Desktop_Frames.NativeDesktop.ClickEffectWindow.SaveFrames(
                        effectSnapshot.Substring("--click-effect-snapshot=".Length).Trim('"'));
                    Shutdown(0);
                    return;
                }

                // Phase 5.3 is a self-contained, manual native-coordinate
                // command. Run it before mutex/startup side effects so it can
                // safely operate while the normal DesktopHub instance remains
                // open, then exit without starting any watcher or Frame code.
                if (NativeDesktopLayoutApplicationService.IsNativeLayoutCommand(e.Args))
                {
                    int exitCode = NativeDesktopLayoutApplicationService.Run(e.Args);
                    Shutdown(exitCode);
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Profile Initialization Error: {ex.Message}", "Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }

            // --- 2. SINGLE INSTANCE PROTECTION START ---
            bool isNewInstance;
            _mutex = new Mutex(true, UNIQUE_APP_NAME, out isNewInstance);

            // Only exit if it's not a new instance AND the user hasn't explicitly disabled the check
            if (!isNewInstance && !SettingsManager.DisableSingleInstance)
            {
                // --- DEBUGGING GHOSTS START ---
                try
                {
                    string debugLog = $"[{DateTime.Now}] Instance 2 Started.\n";
                    debugLog += $"Args (e.Args): {string.Join(" | ", e.Args)}\n";
                    debugLog += $"Args (Environment): {string.Join(" | ", Environment.GetCommandLineArgs())}\n";

                    bool isDrawCommand = e.Args.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0)
                                         || Environment.GetCommandLineArgs().Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isDrawCommand)
                    {
                        RegistryHelper.WriteTrigger($"CMD_DRAW|{Guid.NewGuid()}");
                    }
                    else
                    {
                        RegistryHelper.WriteTrigger(null);
                    }
                }
                catch { }
                // --- DEBUGGING GHOSTS END ---

                Shutdown();
                return;
            }
            // --- SINGLE INSTANCE PROTECTION END ---

            try
            {
                // --- NEW: Sanitize Registry on Startup ---
                RegistryHelper.DeleteTrigger();

                LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                    $"Startup: Working Directory set to {ProfileManager.CurrentProfileDir}");

                // 3. Continue Normal Startup
                {
                    // Initialize settings (Now loads from Profile/options.json)
                    SettingsManager.LoadSettings();

                    // --- NEW: Self-Heal Context Menu Path ---
                    // Ensures the registry key points to the current EXE location
                    RegistryHelper.RefreshContextMenuPath();

                    // Initialize InterCore system
                    InterCore.Initialize();

                    // --- CHAMELEON ENGINE ---
                    WallpaperColorManager.Initialize();
                    // --- AUTO-ORGANIZE ENGINE ---
                    AutoOrganizeManager.Initialize();
                    WallpaperColorManager.WallpaperColorChanged += (s, ev) =>
                    {
                        // Magically update all visuals live when Windows wallpaper changes
                        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            Utility.UpdateFrameVisuals();
                        }));
                    };

                    // Initialize TrayManager BEFORE frames
                    _trayManager = new TrayManager();
                    _trayManager.InitializeTray();

         

                    // Initialize TargetChecker
                    _targetChecker = new TargetChecker(1000);
                    _targetChecker.Start();

                    // Start the Background Icon Loader Engine
                    LazyIconLoader.Start();

                    // Load frames (Now loads from Profile/frames.json)
                    Framemanager.LoadAndCreateFrames(_targetChecker);

                    // Phase 5.5 lightweight desktop headers are restored only when a Dual-Rail plan exists.
                    try
                    {
                        DesktopGroupHeaderManager.RestoreOnStartup(Path.Combine(auditDirectoryFromArgs(), "ui-phase5-5-layout-plan.json"));
                    }
                    catch (Exception headerEx)
                    {
                        LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                            $"Desktop group headers were not restored: {headerEx.Message}");
                    }


                    // Explicit certification-only commands. They are inert in
                    // normal startup and never enable a background watcher.
                    RunNativeFinalCertificationCommand(e.Args);

                    // Explicit production rollout hook: reuse the existing guarded
                    // organizer for one initial sweep without changing normal startup.
                    bool isInitialOrganizeStartup = e.Args.Any(arg => arg.Equals("--initial-organize", StringComparison.OrdinalIgnoreCase))
                                                     || Environment.GetCommandLineArgs().Any(arg => arg.Equals("--initial-organize", StringComparison.OrdinalIgnoreCase));
                    if (isInitialOrganizeStartup && SettingsManager.EnableAutoOrganize)
                    {
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                            "Startup: Explicit initial Auto-Organize sweep requested.");
                        AutoOrganizeManager.ProcessDesktopNow(true);
                    }

                    // --- PRODUCTION START LOGIC ---
                    if (SettingsManager.EnableProfileAutomation)
                    {
                        AutomationManager.Start();
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, "Startup: Profile Automation Engine ignited.");
                    }

                    // Ensure UI reflects the current state of profiles and automation
                    _trayManager.UpdateProfilesMenu();
                    _trayManager.UpdateTrayIcon();
                    _trayManager.UpdateHiddenFramesMenu();

                    // Initialize global hotkey monitoring
                    try
                    {
                        GlobalHotkeyManager.WindowsPlusDDetected += OnWindowsPlusDDetected;
                        GlobalHotkeyManager.StartMonitoring();
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                            "GlobalHotkeyManager: Successfully initialized hotkey monitoring");
                    }
                    catch (System.Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General,
                            $"GlobalHotkeyManager: Failed to initialize: {ex.Message}");
                    }



                    // --- NEW: Start Desktop Double-Click Listener ---
                    try
                    {
                        DesktopMouseHook.Start();
                        LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General, "DesktopMouseHook started.");
                    }
                    catch (Exception ex)
                    {
                        LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, $"Failed to start DesktopMouseHook: {ex.Message}");
                    }



                    // --- NEW: Direct Draw Mode Check ---
                    // If this MAIN instance was started via Context Menu, trigger draw mode now.
                    // Use the same robust check as above.
                    var allArgs = Environment.GetCommandLineArgs();
                    bool isDrawStartup = e.Args.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0)
                                         || allArgs.Any(arg => arg.IndexOf("-create", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isDrawStartup)
                    {
                        // Wait 500ms for UI to settle, then draw
                        Task.Delay(500).ContinueWith(t => Dispatcher.Invoke(() => Framemanager.StartDrawMode()));
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Critical Startup Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }

        private static void RunNativeFinalCertificationCommand(string[] startupArgs)
        {
            string[] args = startupArgs.Concat(Environment.GetCommandLineArgs()).ToArray();
            string? auditArgument = args.FirstOrDefault(arg => arg.StartsWith("--native-final-audit=", StringComparison.OrdinalIgnoreCase));
            string auditDirectory = auditArgument == null
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "audit")
                : auditArgument.Substring("--native-final-audit=".Length).Trim('"');

            try
            {
                string? testArgument = args.FirstOrDefault(arg => arg.StartsWith("--native-final-test=", StringComparison.OrdinalIgnoreCase));
                if (testArgument != null)
                {
                    string testPath = testArgument.Substring("--native-final-test=".Length).Trim('"');
                    NativeDesktopFinalCertificationService.PrepareTestFrame(testPath, auditDirectory);
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                        "Native final certification TEST frame prepared.");
                    return;
                }

                if (args.Any(arg => arg.Equals("--native-final-cleanup-test", StringComparison.OrdinalIgnoreCase)))
                {
                    NativeDesktopFinalCertificationService.CleanupTestFrame(auditDirectory);
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                        "Native final certification TEST frame cleaned up and layout restored.");
                    return;
                }

                string? previewArgument = args.FirstOrDefault(arg => arg.StartsWith("--native-final-production-preview=", StringComparison.OrdinalIgnoreCase));
                if (previewArgument != null)
                {
                    string previewPath = previewArgument.Substring("--native-final-production-preview=".Length).Trim('"');
                    int highConfidence = NativeDesktopFinalCertificationService.WriteProductionPreview(previewPath);
                    LogManager.Log(LogManager.LogLevel.Info, LogManager.LogCategory.General,
                        $"Native final production preview written: highConfidence={highConfidence}; path={previewPath}");
                    return;
                }

                if (args.Any(arg => arg.Equals("--native-final-apply-batch1", StringComparison.OrdinalIgnoreCase)))
                {
                    NativeProductionBatchResult result = NativeDesktopFinalCertificationService.ApplyProductionBatchOne(auditDirectory);
                    LogManager.Log(result.Applied ? LogManager.LogLevel.Info : LogManager.LogLevel.Warn,
                        LogManager.LogCategory.General,
                        $"Native final Batch 1: {result.Reason}; count={result.Items.Count}; frame={result.FrameTitle}");
                    return;
                }

                if (args.Any(arg => arg.Equals("--native-final-restore-batch1", StringComparison.OrdinalIgnoreCase)))
                {
                    NativeDesktopRestoreResult result = NativeDesktopFinalCertificationService.RestoreProductionLayout(auditDirectory);
                    LogManager.Log(result.Failed == 0 ? LogManager.LogLevel.Info : LogManager.LogLevel.Error,
                        LogManager.LogCategory.General,
                        $"Native final Batch 1 restore: restored={result.Restored}; failed={result.Failed}");
                }
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General,
                    $"Native final certification command failed: {ex.Message}");
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            InterCore.Cleanup();
            try
            {
                GlobalHotkeyManager.StopMonitoring();
            }
            catch { }

            // --- NEW: Stop Desktop Double-Click Listener ---
            try
            {
                DesktopMouseHook.Stop();
            }
            catch { }

            _trayManager?.Dispose();
            base.OnExit(e);
        }

        private static void OnWindowsPlusDDetected(object sender, System.EventArgs e)
        {
            try
            {
                _desktopIsShown = !_desktopIsShown;
                if (_desktopIsShown)
                {
                    var restoreTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(800)
                    };
                    restoreTimer.Tick += (timerSender, timerArgs) =>
                    {
                        restoreTimer.Stop();
                        RestoreAllframeWindows();
                    };
                    restoreTimer.Start();
                }

                var resetTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(10)
                };
                resetTimer.Tick += (timerSender, timerArgs) =>
                {
                    resetTimer.Stop();
                    _desktopIsShown = false;
                };
                resetTimer.Start();
            }
            catch { }
        }

        private static string auditDirectoryFromArgs()
    {
        string? arg = Environment.GetCommandLineArgs()
            .FirstOrDefault(value => value.StartsWith("--native-layout-audit=", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(arg)
            ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "audit")
            : arg.Substring("--native-layout-audit=".Length).Trim('"');
    }

    private static void RestoreAllframeWindows()
        {
            try
            {
                var frameWindows = System.Windows.Application.Current.Windows
                    .OfType<NonActivatingWindow>()
                    .ToList();

                foreach (var frameWindow in frameWindows)
                {
                    try
                    {
                        if (frameWindow.WindowState == WindowState.Minimized)
                            frameWindow.WindowState = WindowState.Normal;

                        if (!frameWindow.IsVisible)
                            frameWindow.Show();

                        frameWindow.Topmost = true;
                        frameWindow.Topmost = false;
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}

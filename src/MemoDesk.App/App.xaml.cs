using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MemoDesk.App.Services;
using MemoDesk.App.ViewModels;
using MemoDesk.App.Views;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Paths;
using MemoDesk.Infrastructure.Persistence;
using MemoDesk.Network;
using MemoDesk.Updater;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using Serilog;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App;

public partial class App : WpfApplication
{
    private IHost? _host;
    private SingleInstanceService? _singleInstance;
    private TrayIconService? _trayIcon;
    private GlobalHotkeyService? _hotkeys;
    private MainWindow? _mainWindow;
    private DispatcherTimer? _updateTimer;
    private bool _isUpdateCheckActive;
    private bool _wasOnlineBeforeLock;
    private SessionSwitchEventHandler? _sessionSwitchHandler;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.TryAcquirePrimary())
        {
            SingleInstanceService.SignalExistingInstance("SHOW_CENTRAL");
            Shutdown();
            return;
        }

        var paths = new LocalAppPaths();
        paths.EnsureCreated();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "memodesk-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Exceção não tratada na thread de interface.");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                Log.Fatal(ex, "Exceção fatal não tratada no domínio da aplicação.");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Exceção não observada em tarefa em segundo plano.");
            args.SetObserved();
        };

        var splash = new SplashWindow();
        splash.Show();

        try
        {
            _host = Host.CreateDefaultBuilder(e.Args)
                .UseSerilog()
                .ConfigureServices(services =>
                {
                    services.AddMemoDeskInfrastructure();
                    services.AddMemoDeskNetwork();
                    services.AddMemoDeskUpdater();

                    services.AddSingleton<ThemeService>();
                    services.AddSingleton<StartupService>();
                    services.AddSingleton<TrayIconService>();
                    services.AddSingleton<ReminderNotificationService>();
                    services.AddSingleton<GlobalHotkeyService>();
                    services.AddSingleton<IWidgetManagerService, WidgetManagerService>();

                    services.AddSingleton<MainViewModel>();
                    services.AddSingleton<MessengerViewModel>();
                    services.AddSingleton<MainWindow>();
                })
                .Build();

            await _host.StartAsync();

            var sp = _host.Services;
            splash.SetStatus("Carregando configurações...");
            var settingsService = sp.GetRequiredService<ISettingsService>();
            var settings = await settingsService.LoadAsync();

            var isFreshInstall = !File.Exists(paths.DatabaseFilePath) &&
                                 !e.Args.Contains("--updated", StringComparer.OrdinalIgnoreCase) &&
                                 !settings.HasCompletedInitialSetup;

            var themeService = sp.GetRequiredService<ThemeService>();
            themeService.ApplyTheme(settings.Theme);

            splash.SetStatus("Verificando banco de dados...");
            var dbInit = sp.GetRequiredService<DatabaseInitializer>();
            await dbInit.InitializeAsync();

            if (!isFreshInstall && !settings.HasCompletedInitialSetup)
            {
                settings.HasCompletedInitialSetup = true;
                await settingsService.SaveAsync(settings);
            }

            if (isFreshInstall)
            {
                if (splash.IsVisible) splash.Close();
                var wizard = new SetupWizardWindow(
                    settingsService,
                    sp.GetRequiredService<ICategoryRepository>(),
                    themeService);
                wizard.ShowDialog();
                settings = await settingsService.LoadAsync();
            }
            else if (!string.IsNullOrWhiteSpace(settings.NotesPasswordHash))
            {
                if (splash.IsVisible) splash.Close();
                var unlock = new UnlockWindow(settings.UserName, settings.NotesPasswordHash);
                if (unlock.ShowDialog() != true)
                {
                    Shutdown();
                    return;
                }
            }

            splash.SetStatus("Restaurando widgets...");
            var mainVm = sp.GetRequiredService<MainViewModel>();
            await mainVm.InitializeAsync();

            _mainWindow = sp.GetRequiredService<MainWindow>();
            var widgetManager = sp.GetRequiredService<IWidgetManagerService>();
            await widgetManager.RestoreOpenWidgetsAsync();

            var shareServer = sp.GetRequiredService<ILocalShareServer>();
            try { await shareServer.EnsureStateAsync(); } catch (Exception ex) { Log.Warning(ex, "LAN share server não iniciado."); }

            var p2pMessenger = sp.GetRequiredService<IP2pMessengerService>();
            var chatRepo = sp.GetRequiredService<IChatRepository>();
            p2pMessenger.MessageReceived += (_, msg) =>
            {
                _ = Dispatcher.InvokeAsync(async () =>
                {
                    if (p2pMessenger.CurrentPresence == Core.Enums.UserPresenceStatus.Busy) return;
                    if (IsWithinQuietHours(settingsService.Current)) return;

                    var conv = await chatRepo.GetConversationByIdAsync(msg.ConversationId);
                    if (conv?.IsMuted == true) return;

                    var isLookingAtChat = _mainWindow is not null &&
                                          _mainWindow.IsVisible &&
                                          _mainWindow.IsActive &&
                                          mainVm.IsMessengerView;
                    if (isLookingAtChat) return;

                    string preview;
                    if (settingsService.Current.HideMessagePreviewInNotifications)
                    {
                        preview = "Nova mensagem protegida (clique para abrir)";
                    }
                    else
                    {
                        preview = msg.Kind switch
                        {
                            Core.Enums.ChatMessageKind.File => $"📎 Arquivo: {msg.FileName}",
                            Core.Enums.ChatMessageKind.NoteShare => $"📝 Nota: {msg.SharedNoteTitle}",
                            Core.Enums.ChatMessageKind.ChecklistShare => $"☑ Checklist: {msg.SharedNoteTitle}",
                            Core.Enums.ChatMessageKind.TaskShare => $"✅ Tarefa: {msg.SharedNoteTitle}",
                            _ => msg.TextContent
                        };
                        if (preview.Length > 120) preview = preview[..117] + "...";
                    }

                    _trayIcon?.ShowBalloon($"Nova mensagem de {msg.SenderName}", preview);
                });
            };
            p2pMessenger.ContactKeyChanged += (_, alert) =>
            {
                Dispatcher.Invoke(() =>
                    _trayIcon?.ShowBalloon(
                        "Alerta de segurança — MemoDesk",
                        $"A chave pública de {alert.DisplayName} foi alterada. Verifique a identidade antes de continuar.",
                        System.Windows.Forms.ToolTipIcon.Warning));
            };
            try { await p2pMessenger.StartAsync(); } catch (Exception ex) { Log.Warning(ex, "P2P Messenger não iniciado."); }

            _sessionSwitchHandler = (_, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    if (args.Reason == SessionSwitchReason.SessionLock)
                    {
                        if (mainVm.CurrentPresence == Core.Enums.UserPresenceStatus.Online)
                        {
                            _wasOnlineBeforeLock = true;
                            mainVm.CurrentPresence = Core.Enums.UserPresenceStatus.Away;
                        }
                    }
                    else if (args.Reason == SessionSwitchReason.SessionUnlock)
                    {
                        if (_wasOnlineBeforeLock && mainVm.CurrentPresence == Core.Enums.UserPresenceStatus.Away)
                        {
                            mainVm.CurrentPresence = Core.Enums.UserPresenceStatus.Online;
                        }
                        _wasOnlineBeforeLock = false;
                    }
                });
            };
            SystemEvents.SessionSwitch += _sessionSwitchHandler;

            InitializeTrayAndHotkeys(sp, mainVm, widgetManager, settings);

            _singleInstance.StartListening(cmd =>
            {
                Dispatcher.Invoke(() =>
                {
                    if (cmd == "SHOW_CENTRAL") ShowMainWindow();
                });
            });

            if (splash.IsVisible) splash.Close();

            var startMinimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
            if (!startMinimized && settings.StartupWindowMode != Core.Enums.StartupWindowMode.Tray)
            {
                ShowMainWindow();
                if (_mainWindow is not null)
                {
                    if (settings.StartupWindowMode == Core.Enums.StartupWindowMode.Minimized)
                        _mainWindow.WindowState = WindowState.Minimized;
                    else if (settings.StartupWindowMode == Core.Enums.StartupWindowMode.Maximized)
                        _mainWindow.WindowState = WindowState.Maximized;
                }
            }

            await CheckWhatsNewAsync(sp, settingsService);
            if (settings.AutoCheckUpdates)
                _ = CheckUpdatesAndPromptAsync(sp, settingsService, mainVm);

            var checkHours = Math.Clamp(settings.UpdateCheckIntervalHours, 1, 168);
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(checkHours) };
            _updateTimer.Tick += (_, _) =>
            {
                if (settingsService.Current.AutoCheckUpdates)
                    _ = CheckUpdatesAndPromptAsync(sp, settingsService, mainVm);
            };
            _updateTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Erro crítico na inicialização do MemoDesk.");
            if (splash.IsVisible) splash.Close();
            System.Windows.MessageBox.Show(
                $"Não foi possível iniciar o MemoDesk:\n{ex.Message}",
                "Erro de Inicialização — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void InitializeTrayAndHotkeys(
        IServiceProvider sp,
        MainViewModel mainVm,
        IWidgetManagerService widgetManager,
        Core.Entities.AppSettings settings)
    {
        _trayIcon = sp.GetRequiredService<TrayIconService>();
        _trayIcon.OpenCentralRequested += () => Dispatcher.Invoke(ShowMainWindow);
        _trayIcon.QuickMessageRequested += () => Dispatcher.Invoke(() =>
        {
            var quickWin = new QuickMessageWindow(
                sp.GetRequiredService<IP2pMessengerService>(),
                sp.GetRequiredService<IChatRepository>(),
                ShowMainWindow);
            quickWin.Show();
        });
        _trayIcon.NewNoteRequested += () => Dispatcher.InvokeAsync(() => mainVm.CreateQuickNoteAsync());
        _trayIcon.NewChecklistRequested += () => Dispatcher.InvokeAsync(() => mainVm.CreateChecklistAsync());
        _trayIcon.RestoreWidgetsRequested += () => Dispatcher.InvokeAsync(() => widgetManager.RestoreOpenWidgetsAsync());
        _trayIcon.HideWidgetsRequested += () => Dispatcher.Invoke(() => widgetManager.ToggleAllWidgetsVisibility());
        _trayIcon.ExitRequested += () => Dispatcher.Invoke(ExitApplication);
        _trayIcon.BalloonClicked += target => Dispatcher.InvokeAsync(async () =>
        {
            ShowMainWindow();
            await mainVm.NavigateCommand.ExecuteAsync(
                target == TrayBalloonTarget.Reminders ? "Reminders" : "Messenger");
        });
        _trayIcon.Initialize();

        var reminderNotifier = sp.GetRequiredService<ReminderNotificationService>();
        reminderNotifier.ReminderTriggered += _ => Dispatcher.InvokeAsync(() => mainVm.RefreshRemindersCommand.ExecuteAsync(null));
        reminderNotifier.Start();

        _hotkeys = sp.GetRequiredService<GlobalHotkeyService>();
        var helper = new WindowInteropHelper(_mainWindow!);
        var hwnd = helper.EnsureHandle();
        _hotkeys.Initialize(hwnd);
        _hotkeys.RegisterAll(
            settings.HotkeyNewNote, () => Dispatcher.InvokeAsync(() => mainVm.CreateQuickNoteAsync()),
            settings.HotkeyNewChecklist, () => Dispatcher.InvokeAsync(() => mainVm.CreateChecklistAsync()),
            settings.HotkeyToggleWidgets, () => Dispatcher.Invoke(() => widgetManager.ToggleAllWidgetsVisibility()));
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        if (!_mainWindow.IsVisible) _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private static bool IsWithinQuietHours(Core.Entities.AppSettings settings)
    {
        if (!settings.QuietHoursEnabled) return false;
        if (!TimeSpan.TryParse(settings.QuietHoursStart, out var start)) return false;
        if (!TimeSpan.TryParse(settings.QuietHoursEnd, out var end)) return false;

        var now = DateTime.Now.TimeOfDay;
        if (start <= end)
            return now >= start && now <= end;
        return now >= start || now <= end;
    }

    private async Task CheckWhatsNewAsync(IServiceProvider sp, ISettingsService settingsService)
    {
        var updater = sp.GetRequiredService<IUpdateService>();
        var current = updater.CurrentVersion;
        if (settingsService.Current.LastShownWhatsNewVersion == current) return;

        var changelogPath = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
        if (!File.Exists(changelogPath)) return;

        var md = await File.ReadAllTextAsync(changelogPath);
        var entries = ChangelogParser.ParseAll(md);
        if (entries.Count > 0)
        {
            var win = new WhatsNewWindow(entries, current);
            win.Show();
        }

        settingsService.Current.LastShownWhatsNewVersion = current;
        await settingsService.SaveAsync(settingsService.Current);
    }

    private async Task CheckUpdatesAndPromptAsync(
        IServiceProvider sp,
        ISettingsService settingsService,
        MainViewModel mainVm)
    {
        if (!settingsService.Current.AutoCheckUpdates || _isUpdateCheckActive) return;
        _isUpdateCheckActive = true;

        try
        {
            var updater = sp.GetRequiredService<IUpdateService>();
            var res = await updater.CheckForUpdatesAsync();
            settingsService.Current.LastUpdateCheckUtc = DateTime.UtcNow;
            await settingsService.SaveAsync(settingsService.Current);

            if (res.UpdateAvailable)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!mainVm.IsUpdating)
                    {
                        mainVm.UpdateStatusMessage = $"Nova versão disponível: v{res.LatestVersion}";
                        mainVm.ShowUpdatePrompt(res);
                    }
                });
            }
        }
        finally
        {
            _isUpdateCheckActive = false;
        }
    }

    private void ExitApplication()
    {
        if (_host is not null)
        {
            var widgetManager = _host.Services.GetRequiredService<IWidgetManagerService>();
            widgetManager.CloseAllWindowsForShutdown();
        }
        _mainWindow?.AllowShutdown();
        _mainWindow?.Close();
        Shutdown();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_sessionSwitchHandler is not null)
            SystemEvents.SessionSwitch -= _sessionSwitchHandler;
        _updateTimer?.Stop();
        _hotkeys?.Dispose();
        _trayIcon?.Dispose();
        _singleInstance?.Dispose();

        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(3));
            _host.Dispose();
        }
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}

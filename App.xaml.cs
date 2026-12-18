using System.Threading;
using System.Windows;
using QuickBar.Services;
using QuickBar.UI;

namespace QuickBar;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private AudioService? _audioService;
    private SystemMonitorService? _systemMonitorService;
    private DisplayService? _displayService;
    private HotkeyService? _hotkeyService;
    private TrayService? _trayService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
        };

        _singleInstanceMutex = new Mutex(true, "QuickBar_SingleInstance_Mutex_v1", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        var settingsService = new SettingsService();
        _audioService = new AudioService
        {
            MuteAllMicrophones = settingsService.Current.MuteAllMicrophones,
            PlayMuteSound = settingsService.Current.PlayMuteSound
        };
        _systemMonitorService = new SystemMonitorService();
        _displayService = new DisplayService();
        _hotkeyService = new HotkeyService();
        _trayService = new TrayService();

        var mainWindow = new MainPillWindow(
            _audioService,
            _systemMonitorService,
            _displayService,
            settingsService,
            _hotkeyService,
            _trayService);

        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeyService?.Dispose();
        _trayService?.Dispose();
        _displayService?.Dispose();
        _audioService?.Dispose();
        _systemMonitorService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}

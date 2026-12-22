using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Avalonia.ViewModels;
using LenovoLegionToolkit.Avalonia.Views;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Utils;

namespace LenovoLegionToolkit.Avalonia;

public partial class App : Application
{
    private const string MUTEX_NAME = "LenovoLegionToolkit_Avalonia_Mutex_b9a3d5a7-1f5e-4e8e-b7d8-7a2a6c9e1234";

    private Mutex? _singleInstanceMutex;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private TrayIcon? _trayIcon;
    private FlyoutWindow? _flyoutWindow;
    private MainWindow? _mainWindow;
    private HardwareStateService? _hardwareStateService;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        _desktop = desktop;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        base.OnFrameworkInitializationCompleted();

        Dispatcher.UIThread.Post(() => _ = InitializeApplicationAsync(desktop));
    }

    private async Task InitializeApplicationAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var args = desktop.Args ?? [];
        var isTrace = args.Contains("--trace", StringComparer.OrdinalIgnoreCase);
        var skipCompat = args.Contains("--skip-compat-check", StringComparer.OrdinalIgnoreCase);
        var startMinimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        var allowModesOnBattery = args.Contains("--allow-all-power-modes-on-battery", StringComparer.OrdinalIgnoreCase);

        Log.Instance.IsTraceEnabled = isTrace;

        if (Log.Instance.IsTraceEnabled)
            Log.Instance.Trace($"Starting Avalonia app... [args={string.Join(" ", args)}]");

        _singleInstanceMutex = new Mutex(true, MUTEX_NAME, out var isOwned);
        if (!isOwned)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Another instance is already running, exiting.");
            desktop.Shutdown(0);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            if (exArgs.ExceptionObject is Exception ex)
            {
                Log.Instance.ErrorReport("AppDomain_UnhandledException", ex);
                Log.Instance.Trace($"Unhandled exception.", ex);
            }
        };

        try
        {
            if (!skipCompat)
            {
                var compatible = await CheckCompatibilityAsync();
                if (!compatible)
                {
                    desktop.Shutdown(202);
                    return;
                }

                if (Log.Instance.IsTraceEnabled)
                    Log.Instance.Trace($"Compatibility check passed.");
            }

            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Initializing IoCContainer...");

            await Task.Run(() => IoCContainer.Initialize(
                new Lib.IoCModule(),
                new IoCModule()
            ));

            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"IoCContainer initialized.");

            IoCContainer.Resolve<PowerModeFeature>().AllowAllPowerModesOnBattery = allowModesOnBattery;

            _hardwareStateService = IoCContainer.Resolve<HardwareStateService>();
            var osdService = IoCContainer.Resolve<OsdNotificationService>();
            var flyoutVm = IoCContainer.Resolve<FlyoutViewModel>();
            var mainVm = IoCContainer.Resolve<MainWindowViewModel>();

            _flyoutWindow = new FlyoutWindow(flyoutVm, _hardwareStateService);
            _mainWindow = new MainWindow(mainVm, _hardwareStateService);

            flyoutVm.OpenMainWindowRequested += ShowMainWindow;
            flyoutVm.ExitRequested += () => _ = ShutdownAppAsync();

            SetupTrayIcon();
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"TrayIcon initialized.");

            osdService.Start();

            await _hardwareStateService.InitializeAsync();
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"HardwareStateService initialized.");

            if (!startMinimized)
            {
                if (Log.Instance.IsTraceEnabled)
                    Log.Instance.Trace($"Showing FlyoutWindow...");
                _flyoutWindow.ShowNearTaskbar();
            }
        }
        catch (Exception ex)
        {
            Log.Instance.ErrorReport("Startup", ex);
            Log.Instance.Trace($"Startup failed.", ex);
            await ShowFatalErrorAsync($"Başlatma sırasında beklenmeyen bir hata oluştu:\n{ex.Message}");
            _singleInstanceMutex?.Dispose();
            desktop.Shutdown(100);
        }
    }

    private void SetupTrayIcon()
    {
        var menu = new NativeMenu();

        var quickItem = new NativeMenuItem("Hızlı Kontrol Paneli");
        quickItem.Click += (_, _) => Dispatcher.UIThread.Post(() => _flyoutWindow?.ShowNearTaskbar());

        var mainItem = new NativeMenuItem("Tam Pencereyi Aç");
        mainItem.Click += (_, _) => Dispatcher.UIThread.Post(ShowMainWindow);

        var exitItem = new NativeMenuItem("Çıkış");
        exitItem.Click += (_, _) => _ = ShutdownAppAsync();

        menu.Items.Add(quickItem);
        menu.Items.Add(mainItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        using var iconStream = AssetLoader.Open(new Uri("avares://LenovoLegionToolkit.Next/Assets/icon.ico"));
        _trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            ToolTipText = "Lenovo Legion Toolkit Next",
            Menu = menu,
            IsVisible = true
        };

        _trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(() => _flyoutWindow?.ToggleNearTaskbar());

        TrayIcon.SetIcons(this, [_trayIcon]);
    }

    private void ShowMainWindow()
    {
        _flyoutWindow?.Hide();
        if (_mainWindow is null)
            return;

        if (!_mainWindow.IsVisible)
            _mainWindow.Show();

        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;

        _mainWindow.Activate();
    }

    private async Task ShutdownAppAsync()
    {
        try
        {
            if (_trayIcon is not null)
                _trayIcon.IsVisible = false;

            if (_mainWindow is not null)
            {
                _mainWindow.AllowClose = true;
                _mainWindow.Close();
            }

            _flyoutWindow?.Close();

            if (_hardwareStateService is not null)
                await _hardwareStateService.ShutdownAsync();
        }
        catch
        {
            // Ignored on shutdown.
        }
        finally
        {
            _singleInstanceMutex?.Dispose();
            _desktop?.Shutdown(0);
        }
    }

    private static async Task<bool> CheckCompatibilityAsync()
    {
        try
        {
            if (!await Compatibility.CheckBasicCompatibilityAsync())
                return await ShowUnsupportedPromptAsync("Lenovo WMI (GameZone) arayüzü bulunamadı. Yine de devam edilsin mi?");

            var (isCompatible, mi) = await Compatibility.IsCompatibleAsync();
            if (isCompatible)
                return true;

            return await ShowUnsupportedPromptAsync($"Desteklenmeyen model algılandı ({mi.Vendor} {mi.Model}). Yine de devam edilsin mi?");
        }
        catch (Exception ex)
        {
            return await ShowUnsupportedPromptAsync($"Uyumluluk kontrolü başarısız oldu: {ex.Message}\nYine de devam edilsin mi?");
        }
    }

    private static Task<bool> ShowUnsupportedPromptAsync(string message)
    {
        var tcs = new TaskCompletionSource<bool>();

        var continueBtn = new Button { Content = "Devam Et", MinWidth = 90 };
        var exitBtn = new Button { Content = "Çıkış", MinWidth = 90 };

        var window = new Window
        {
            Title = "Lenovo Legion Toolkit Next",
            Width = 430,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = new SolidColorBrush(Color.Parse("#14171E")),
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
                        FontSize = 13
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { exitBtn, continueBtn }
                    }
                }
            }
        };

        continueBtn.Click += (_, _) =>
        {
            Log.Instance.IsTraceEnabled = true;
            tcs.TrySetResult(true);
            window.Close();
        };

        exitBtn.Click += (_, _) =>
        {
            tcs.TrySetResult(false);
            window.Close();
        };

        window.Closed += (_, _) => tcs.TrySetResult(false);
        window.Show();

        return tcs.Task;
    }

    private static Task ShowFatalErrorAsync(string message)
    {
        var tcs = new TaskCompletionSource();
        var okBtn = new Button { Content = "Kapat", MinWidth = 90 };

        var window = new Window
        {
            Title = "Lenovo Legion Toolkit Next - Hata",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = new SolidColorBrush(Color.Parse("#14171E")),
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = new SolidColorBrush(Color.Parse("#FCA5A5")),
                        FontSize = 13
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { okBtn }
                    }
                }
            }
        };

        okBtn.Click += (_, _) =>
        {
            tcs.TrySetResult();
            window.Close();
        };

        window.Closed += (_, _) => tcs.TrySetResult();
        window.Show();

        return tcs.Task;
    }
}

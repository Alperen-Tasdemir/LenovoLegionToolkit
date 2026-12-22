using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Avalonia.ViewModels;

namespace LenovoLegionToolkit.Avalonia.Views;

public partial class FlyoutWindow : Window
{
    private readonly HardwareStateService _hardware;
    private bool _telemetryAcquired;

    public DateTime LastDeactivatedUtc { get; private set; } = DateTime.MinValue;

    public FlyoutWindow()
    {
        InitializeComponent();
        _hardware = null!;
    }

    public FlyoutWindow(FlyoutViewModel viewModel, HardwareStateService hardware) : this()
    {
        DataContext = viewModel;
        _hardware = hardware;

        Deactivated += OnDeactivated;
        PropertyChanged += OnWindowPropertyChanged;
    }

    public void ShowNearTaskbar()
    {
        if (!IsVisible)
        {
            Show();
        }

        PositionNearTaskbar();
        Activate();
    }

    public void ToggleNearTaskbar()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        // Guard against TrayIcon click arriving right after focus loss hid the flyout.
        if ((DateTime.UtcNow - LastDeactivatedUtc).TotalMilliseconds < 250)
            return;

        ShowNearTaskbar();
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty)
            return;

        if (IsVisible)
        {
            if (!_telemetryAcquired)
            {
                _telemetryAcquired = true;
                _hardware.AcquireTelemetry();
            }
            PositionNearTaskbar();
        }
        else if (_telemetryAcquired)
        {
            _telemetryAcquired = false;
            _hardware.ReleaseTelemetry();
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        PositionNearTaskbar();
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        LastDeactivatedUtc = DateTime.UtcNow;
        Hide();
    }

    private void HideButton_Click(object? sender, RoutedEventArgs e) => Hide();

    private void PositionNearTaskbar()
    {
        var screen = Screens.Primary;
        if (screen is null)
            return;

        var working = screen.WorkingArea;
        var scale = screen.Scaling;
        var widthPx = (int)(Width * scale);
        var actualHeight = Bounds.Height > 0 ? Bounds.Height : 520;
        var heightPx = (int)(actualHeight * scale);
        var margin = (int)(10 * scale);

        var x = working.Right - widthPx - margin;
        var y = working.Bottom - heightPx - margin;
        Position = new PixelPoint(x, y);
    }
}

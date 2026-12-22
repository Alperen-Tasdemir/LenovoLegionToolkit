using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Avalonia.ViewModels;

namespace LenovoLegionToolkit.Avalonia.Views;

public partial class MainWindow : Window
{
    private readonly HardwareStateService _hardware;
    private bool _telemetryAcquired;

    public bool AllowClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        _hardware = null!;
    }

    public MainWindow(MainWindowViewModel viewModel, HardwareStateService hardware) : this()
    {
        DataContext = viewModel;
        _hardware = hardware;

        PropertyChanged += OnWindowPropertyChanged;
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
        }
        else if (_telemetryAcquired)
        {
            _telemetryAcquired = false;
            _hardware.ReleaseTelemetry();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }
}

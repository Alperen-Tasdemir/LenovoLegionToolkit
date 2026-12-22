using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Lib;

namespace LenovoLegionToolkit.Avalonia.ViewModels;

public sealed partial class FlyoutViewModel : ObservableObject
{
    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#22C55E"));
    private static readonly IBrush AmberBrush = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush RedBrush = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly IBrush BlueBrush = new SolidColorBrush(Color.Parse("#3B82F6"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#64748B"));

    private readonly HardwareStateService _hardware;

    [ObservableProperty] private string _modelName = "Lenovo Legion / LOQ";
    [ObservableProperty] private string _batteryBadgeText = "—";
    [ObservableProperty] private IBrush _batteryBadgeBrush = MutedBrush;

    [ObservableProperty] private bool _hasConflictingSoftware;
    [ObservableProperty] private string _conflictingSoftwareText = string.Empty;

    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private string _errorText = string.Empty;

    [ObservableProperty] private string _cpuTempText = "—";
    [ObservableProperty] private IBrush _cpuTempBrush = MutedBrush;
    [ObservableProperty] private string _cpuDetailsText = "Yük: —  •  Fan: —";
    [ObservableProperty] private IReadOnlyList<double> _cpuHistory = [];

    [ObservableProperty] private string _gpuTempText = "—";
    [ObservableProperty] private IBrush _gpuTempBrush = MutedBrush;
    [ObservableProperty] private string _gpuDetailsText = "Fan: —";
    [ObservableProperty] private IReadOnlyList<double> _gpuHistory = [];

    [ObservableProperty] private bool _isPowerModeSupported;
    [ObservableProperty] private bool _isPowerModeSwitching;
    [ObservableProperty] private bool _isQuietSelected;
    [ObservableProperty] private bool _isBalanceSelected;
    [ObservableProperty] private bool _isPerformanceSelected;
    [ObservableProperty] private bool _isGodModeSelected;
    [ObservableProperty] private bool _isGodModeAvailable;

    [ObservableProperty] private string _microphoneStatusText = "—";
    [ObservableProperty] private IBrush _microphoneAccentBrush = MutedBrush;
    [ObservableProperty] private bool _isMicrophoneOn = true;

    [ObservableProperty] private string _cameraStatusText = "—";
    [ObservableProperty] private IBrush _cameraAccentBrush = MutedBrush;
    [ObservableProperty] private bool _isCameraOpen = true;

    [ObservableProperty] private string _touchpadStatusText = "—";
    [ObservableProperty] private IBrush _touchpadAccentBrush = MutedBrush;
    [ObservableProperty] private bool _isTouchpadOpen = true;
    [ObservableProperty] private bool _isTouchpadSupported;

    [ObservableProperty] private string _keyboardStatusText = "—";
    [ObservableProperty] private IBrush _keyboardAccentBrush = MutedBrush;
    [ObservableProperty] private bool _isKeyboardAvailable;

    [ObservableProperty] private bool _isBatteryModeSupported;
    [ObservableProperty] private bool _isConservationSelected;
    [ObservableProperty] private bool _isNormalBatterySelected;
    [ObservableProperty] private bool _isRapidChargeSelected;

    public event Action? OpenMainWindowRequested;
    public event Action? ExitRequested;

    public FlyoutViewModel(HardwareStateService hardware)
    {
        _hardware = hardware;
        _hardware.StateUpdated += OnHardwareChanged;
        _hardware.TelemetryUpdated += OnHardwareChanged;
        _hardware.ErrorOccurred += OnError;
        SyncFromHardware();
    }

    private void OnHardwareChanged()
    {
        Dispatcher.UIThread.Post(SyncFromHardware);
    }

    private void OnError(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ErrorText = message;
            HasError = true;
        });
    }

    private void SyncFromHardware()
    {
        var model = _hardware.MachineInfo?.Model;
        ModelName = string.IsNullOrWhiteSpace(model) ? "Lenovo Legion / LOQ" : model;

        if (_hardware.BatteryInfo is { } bat)
        {
            var statusPart = bat.IsCharging ? "Şarj" : "Pil";
            BatteryBadgeText = $"{bat.BatteryPercentage}% • {statusPart}";
            BatteryBadgeBrush = bat.IsCharging ? GreenBrush : (bat.IsLowBattery ? RedBrush : BlueBrush);
        }

        if (_hardware.HasConflictingSoftware)
        {
            var apps = new List<string>();
            if (_hardware.IsVantageEnabled) apps.Add("Vantage");
            if (_hardware.IsLegionZoneEnabled) apps.Add("LegionZone");
            if (_hardware.IsFnKeysEnabled) apps.Add("FnKeys");
            ConflictingSoftwareText = $"Çakışan yazılım açık: {string.Join(", ", apps)}";
            HasConflictingSoftware = true;
        }
        else
        {
            HasConflictingSoftware = false;
        }

        var sensors = _hardware.LatestSensors;
        if (_hardware.IsSensorsSupported && sensors.CPU.Temperature > 0)
        {
            CpuTempText = $"{sensors.CPU.Temperature}°C";
            CpuTempBrush = GetTempBrush(sensors.CPU.Temperature);
            var cpuFan = sensors.CPU.FanSpeed >= 0 ? $"{sensors.CPU.FanSpeed} RPM" : "—";
            var cpuUtil = sensors.CPU.Utilization >= 0 ? $"%{sensors.CPU.Utilization}" : "—";
            CpuDetailsText = $"Yük: {cpuUtil}  •  Fan: {cpuFan}";
        }
        else
        {
            CpuTempText = "—";
            CpuTempBrush = MutedBrush;
            CpuDetailsText = _hardware.IsSensorsSupported ? "Okunuyor..." : "Sensör yok";
        }

        if (_hardware.IsSensorsSupported && sensors.GPU.Temperature > 0)
        {
            GpuTempText = $"{sensors.GPU.Temperature}°C";
            GpuTempBrush = GetTempBrush(sensors.GPU.Temperature);
            var gpuFan = sensors.GPU.FanSpeed >= 0 ? $"{sensors.GPU.FanSpeed} RPM" : "—";
            var gpuState = _hardware.LatestGpuStatus?.State switch
            {
                GPUState.Active => "Aktif",
                GPUState.Inactive => "Boşta",
                GPUState.PoweredOff => "Kapalı",
                _ => "—"
            };
            GpuDetailsText = $"dGPU: {gpuState}  •  Fan: {gpuFan}";
        }
        else if (_hardware.LatestGpuStatus?.State is GPUState.PoweredOff or GPUState.Inactive)
        {
            GpuTempText = "Uyuyor";
            GpuTempBrush = GreenBrush;
            GpuDetailsText = "dGPU güç tasarrufunda";
        }
        else
        {
            GpuTempText = "—";
            GpuTempBrush = MutedBrush;
            GpuDetailsText = _hardware.IsSensorsSupported ? "dGPU beklemede" : "Sensör yok";
        }

        CpuHistory = _hardware.CpuTempHistory;
        GpuHistory = _hardware.GpuTempHistory;

        IsPowerModeSupported = _hardware.IsPowerModeSupported;
        IsPowerModeSwitching = _hardware.IsPowerModeSwitching;
        IsGodModeAvailable = _hardware.AvailablePowerModes.Contains(PowerModeState.GodMode);
        IsQuietSelected = _hardware.CurrentPowerMode == PowerModeState.Quiet;
        IsBalanceSelected = _hardware.CurrentPowerMode == PowerModeState.Balance;
        IsPerformanceSelected = _hardware.CurrentPowerMode == PowerModeState.Performance;
        IsGodModeSelected = _hardware.CurrentPowerMode == PowerModeState.GodMode;

        if (_hardware.IsMicrophoneSupported)
        {
            IsMicrophoneOn = _hardware.MicrophoneState == MicrophoneState.On;
            MicrophoneStatusText = IsMicrophoneOn ? "Açık" : "Kapalı";
            MicrophoneAccentBrush = IsMicrophoneOn ? GreenBrush : RedBrush;
        }
        else
        {
            IsMicrophoneOn = false;
            MicrophoneStatusText = "Bulunamadı";
            MicrophoneAccentBrush = MutedBrush;
        }

        IsCameraOpen = _hardware.CameraState == CameraLockState.Open;
        (CameraStatusText, CameraAccentBrush) = _hardware.CameraState switch
        {
            CameraLockState.Open => ("Açık", GreenBrush),
            CameraLockState.Locked => ("Kilitli", RedBrush),
            _ => ("Bilinmiyor", MutedBrush)
        };

        IsTouchpadSupported = _hardware.IsTouchpadLockSupported;
        if (_hardware.IsTouchpadLockSupported)
        {
            IsTouchpadOpen = _hardware.TouchpadState == TouchpadLockState.Off;
            TouchpadStatusText = IsTouchpadOpen ? "Açık" : "Kilitli";
            TouchpadAccentBrush = IsTouchpadOpen ? GreenBrush : AmberBrush;
        }
        else
        {
            IsTouchpadOpen = true;
            TouchpadStatusText = "Desteklenmiyor";
            TouchpadAccentBrush = MutedBrush;
        }

        IsKeyboardAvailable = _hardware.KeyboardKind != KeyboardBacklightKind.None;
        KeyboardStatusText = _hardware.KeyboardBacklightLabel;
        KeyboardAccentBrush = _hardware.IsKeyboardBacklightOn ? BlueBrush : MutedBrush;

        IsBatteryModeSupported = _hardware.IsBatteryModeSupported;
        IsConservationSelected = _hardware.BatteryMode == BatteryState.Conservation;
        IsNormalBatterySelected = _hardware.BatteryMode == BatteryState.Normal;
        IsRapidChargeSelected = _hardware.BatteryMode == BatteryState.RapidCharge;
    }

    private static IBrush GetTempBrush(int temp) => temp switch
    {
        < 65 => GreenBrush,
        <= 82 => AmberBrush,
        _ => RedBrush
    };

    [RelayCommand]
    private async Task SetPowerModeAsync(string modeName)
    {
        HasError = false;
        if (Enum.TryParse<PowerModeState>(modeName, out var state))
            await _hardware.SetPowerModeAsync(state);
    }

    [RelayCommand]
    private Task ToggleMicrophoneAsync() => _hardware.ToggleMicrophoneAsync();

    [RelayCommand]
    private Task RefreshCameraAsync() => _hardware.RefreshCameraAsync();

    [RelayCommand]
    private Task ToggleTouchpadAsync() => _hardware.ToggleTouchpadLockAsync();

    [RelayCommand]
    private Task CycleKeyboardAsync() => _hardware.CycleKeyboardBacklightAsync();

    [RelayCommand]
    private async Task SetBatteryModeAsync(string modeName)
    {
        if (Enum.TryParse<BatteryState>(modeName, out var state))
            await _hardware.SetBatteryModeAsync(state);
    }

    [RelayCommand]
    private void DismissError() => HasError = false;

    [RelayCommand]
    private void OpenMainWindow() => OpenMainWindowRequested?.Invoke();

    [RelayCommand]
    private void ExitApp() => ExitRequested?.Invoke();
}

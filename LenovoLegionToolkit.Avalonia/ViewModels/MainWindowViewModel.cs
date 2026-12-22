using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.System;
using LenovoLegionToolkit.Lib.Utils;

namespace LenovoLegionToolkit.Avalonia.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#22C55E"));
    private static readonly IBrush AmberBrush = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush RedBrush = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly IBrush BlueBrush = new SolidColorBrush(Color.Parse("#3B82F6"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#64748B"));

    private readonly HardwareStateService _hardware;
    private readonly OsdNotificationService _osdService;

    [ObservableProperty] private int _selectedTabIndex;

    [ObservableProperty] private string _modelName = "Lenovo Legion / LOQ";
    [ObservableProperty] private string _machineTypeText = "—";
    [ObservableProperty] private string _biosVersionText = "—";
    [ObservableProperty] private string _smartFanVersionText = "—";
    [ObservableProperty] private string _capabilitiesSummaryText = "—";

    [ObservableProperty] private string _vantageStatusText = "—";
    [ObservableProperty] private string _legionZoneStatusText = "—";
    [ObservableProperty] private string _fnKeysStatusText = "—";

    [ObservableProperty] private string _cpuTempText = "—";
    [ObservableProperty] private IBrush _cpuTempBrush = MutedBrush;
    [ObservableProperty] private string _cpuMetaText = "—";
    [ObservableProperty] private IReadOnlyList<double> _cpuHistory = [];

    [ObservableProperty] private string _gpuTempText = "—";
    [ObservableProperty] private IBrush _gpuTempBrush = MutedBrush;
    [ObservableProperty] private string _gpuMetaText = "—";
    [ObservableProperty] private IReadOnlyList<double> _gpuHistory = [];

    [ObservableProperty] private string _gpuActivityText = "—";
    [ObservableProperty] private bool _canDeactivateGpu;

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

    [ObservableProperty] private string _keyboardStatusText = "—";
    [ObservableProperty] private string _keyboardKindText = "—";
    [ObservableProperty] private IBrush _keyboardAccentBrush = MutedBrush;

    [ObservableProperty] private bool _isBatteryModeSupported;
    [ObservableProperty] private bool _isConservationSelected;
    [ObservableProperty] private bool _isNormalBatterySelected;
    [ObservableProperty] private bool _isRapidChargeSelected;
    [ObservableProperty] private string _batteryStatsText = "—";
    [ObservableProperty] private string _batteryHealthText = "—";

    [ObservableProperty] private bool _osdEnabled;
    [ObservableProperty] private bool _autorunEnabled;
    [ObservableProperty] private string _feedbackMessage = string.Empty;
    [ObservableProperty] private bool _hasFeedbackMessage;

    public MainWindowViewModel(HardwareStateService hardware, OsdNotificationService osdService)
    {
        _hardware = hardware;
        _osdService = osdService;
        _hardware.StateUpdated += () => Dispatcher.UIThread.Post(SyncFromHardware);
        _hardware.TelemetryUpdated += () => Dispatcher.UIThread.Post(SyncFromHardware);
        _hardware.ErrorOccurred += msg => Dispatcher.UIThread.Post(() =>
        {
            FeedbackMessage = msg;
            HasFeedbackMessage = true;
        });

        _osdEnabled = _osdService.IsEnabled;
        try
        {
            _autorunEnabled = Autorun.State != AutorunState.Disabled;
        }
        catch
        {
            _autorunEnabled = false;
        }

        SyncFromHardware();
    }

    partial void OnOsdEnabledChanged(bool value) => _osdService.IsEnabled = value;

    partial void OnAutorunEnabledChanged(bool value)
    {
        try
        {
            Autorun.Set(value ? AutorunState.Enabled : AutorunState.Disabled);
        }
        catch (Exception ex)
        {
            FeedbackMessage = $"Otomatik başlatma ayarlanamadı: {ex.Message}";
            HasFeedbackMessage = true;
        }
    }

    private void SyncFromHardware()
    {
        if (_hardware.MachineInfo is { } mi)
        {
            ModelName = string.IsNullOrWhiteSpace(mi.Model) ? "Lenovo Legion / LOQ" : mi.Model;
            MachineTypeText = string.IsNullOrWhiteSpace(mi.MachineType) ? "—" : mi.MachineType;
            BiosVersionText = string.IsNullOrWhiteSpace(mi.BiosVersionRaw) ? "—" : mi.BiosVersionRaw;
            SmartFanVersionText = mi.SmartFanVersion >= 0 ? $"v{mi.SmartFanVersion} (LZ: {mi.LegionZoneVersion})" : "—";

            if (mi.Features.Source != MachineInformation.FeatureData.SourceType.Unknown)
            {
                var caps = mi.Features.All.Select(c => c.ToString()).Take(10).ToArray();
                CapabilitiesSummaryText = caps.Length > 0 ? string.Join(", ", caps) : "Standart WMI / EC";
            }
            else
            {
                CapabilitiesSummaryText = "Standart WMI / EC";
            }
        }

        VantageStatusText = _hardware.IsVantageEnabled ? "Aktif (Çakışma Riski)" : "Devre Dışı / Yok";
        LegionZoneStatusText = _hardware.IsLegionZoneEnabled ? "Aktif (Çakışma Riski)" : "Devre Dışı / Yok";
        FnKeysStatusText = _hardware.IsFnKeysEnabled ? "Aktif (Kısayol Çakışması)" : "Devre Dışı / Yok";

        var sensors = _hardware.LatestSensors;
        if (_hardware.IsSensorsSupported && sensors.CPU.Temperature > 0)
        {
            CpuTempText = $"{sensors.CPU.Temperature}°C";
            CpuTempBrush = GetTempBrush(sensors.CPU.Temperature);
            var util = sensors.CPU.Utilization >= 0 ? $"%{sensors.CPU.Utilization}" : "—";
            var clk = sensors.CPU.CoreClock > 0 ? $"{sensors.CPU.CoreClock} MHz" : "—";
            var fan = sensors.CPU.FanSpeed >= 0 ? $"{sensors.CPU.FanSpeed} RPM" : "—";
            CpuMetaText = $"Yük: {util}  •  Saat: {clk}  •  Fan: {fan}";
        }
        else
        {
            CpuTempText = "—";
            CpuTempBrush = MutedBrush;
            CpuMetaText = _hardware.IsSensorsSupported ? "Bekleniyor..." : "Sensör desteklenmiyor";
        }

        if (_hardware.IsSensorsSupported && sensors.GPU.Temperature > 0)
        {
            GpuTempText = $"{sensors.GPU.Temperature}°C";
            GpuTempBrush = GetTempBrush(sensors.GPU.Temperature);
            var util = sensors.GPU.Utilization >= 0 ? $"%{sensors.GPU.Utilization}" : "—";
            var clk = sensors.GPU.CoreClock > 0 ? $"{sensors.GPU.CoreClock} MHz" : "—";
            var fan = sensors.GPU.FanSpeed >= 0 ? $"{sensors.GPU.FanSpeed} RPM" : "—";
            GpuMetaText = $"Yük: {util}  •  Saat: {clk}  •  Fan: {fan}";
        }
        else if (_hardware.LatestGpuStatus?.State is GPUState.PoweredOff or GPUState.Inactive)
        {
            GpuTempText = "Uyuyor";
            GpuTempBrush = GreenBrush;
            GpuMetaText = "Harici GPU güç tasarrufunda";
        }
        else
        {
            GpuTempText = "—";
            GpuTempBrush = MutedBrush;
            GpuMetaText = "Beklemede";
        }

        CpuHistory = _hardware.CpuTempHistory;
        GpuHistory = _hardware.GpuTempHistory;

        if (_hardware.LatestGpuStatus is { } gpu)
        {
            var procCount = gpu.ProcessCount;
            var pState = string.IsNullOrWhiteSpace(gpu.PerformanceState) ? "—" : gpu.PerformanceState;
            GpuActivityText = gpu.State switch
            {
                GPUState.Active => $"Aktif ({pState}) • {procCount} işlem kullanıyor",
                GPUState.Inactive => $"Boşta ({pState})",
                GPUState.PoweredOff => "Güç Kapalı (D3)",
                _ => "Bilinmiyor"
            };
            CanDeactivateGpu = gpu.State == GPUState.Active && procCount > 0;
        }
        else
        {
            GpuActivityText = _hardware.IsGpuMonitoringSupported ? "Okunuyor..." : "NVAPI desteklenmiyor";
            CanDeactivateGpu = false;
        }

        IsPowerModeSupported = _hardware.IsPowerModeSupported;
        IsPowerModeSwitching = _hardware.IsPowerModeSwitching;
        IsGodModeAvailable = _hardware.AvailablePowerModes.Contains(PowerModeState.GodMode);
        IsQuietSelected = _hardware.CurrentPowerMode == PowerModeState.Quiet;
        IsBalanceSelected = _hardware.CurrentPowerMode == PowerModeState.Balance;
        IsPerformanceSelected = _hardware.CurrentPowerMode == PowerModeState.Performance;
        IsGodModeSelected = _hardware.CurrentPowerMode == PowerModeState.GodMode;

        IsMicrophoneOn = _hardware.MicrophoneState == MicrophoneState.On;
        MicrophoneStatusText = _hardware.IsMicrophoneSupported ? (IsMicrophoneOn ? "Açık" : "Kapalı") : "Yok";
        MicrophoneAccentBrush = _hardware.IsMicrophoneSupported ? (IsMicrophoneOn ? GreenBrush : RedBrush) : MutedBrush;

        IsCameraOpen = _hardware.CameraState == CameraLockState.Open;
        (CameraStatusText, CameraAccentBrush) = _hardware.CameraState switch
        {
            CameraLockState.Open => ("Açık", GreenBrush),
            CameraLockState.Locked => ("Kilitli (E-Shutter)", RedBrush),
            _ => ("Bilinmiyor", MutedBrush)
        };

        IsTouchpadOpen = _hardware.TouchpadState == TouchpadLockState.Off;
        TouchpadStatusText = _hardware.IsTouchpadLockSupported ? (IsTouchpadOpen ? "Açık" : "Kilitli") : "Desteklenmiyor";
        TouchpadAccentBrush = _hardware.IsTouchpadLockSupported ? (IsTouchpadOpen ? GreenBrush : AmberBrush) : MutedBrush;

        KeyboardStatusText = _hardware.KeyboardBacklightLabel;
        KeyboardAccentBrush = _hardware.IsKeyboardBacklightOn ? BlueBrush : MutedBrush;
        KeyboardKindText = _hardware.KeyboardKind switch
        {
            KeyboardBacklightKind.WhiteThreeLevel => "Beyaz (2 Kademe)",
            KeyboardBacklightKind.WhiteOneLevel => "Beyaz (Tek Kademe)",
            KeyboardBacklightKind.RgbFourZone => "4 Bölge RGB",
            KeyboardBacklightKind.Spectrum => "Spectrum Per-Key",
            _ => "Desteklenmiyor"
        };

        IsBatteryModeSupported = _hardware.IsBatteryModeSupported;
        IsConservationSelected = _hardware.BatteryMode == BatteryState.Conservation;
        IsNormalBatterySelected = _hardware.BatteryMode == BatteryState.Normal;
        IsRapidChargeSelected = _hardware.BatteryMode == BatteryState.RapidCharge;

        if (_hardware.BatteryInfo is { } bat)
        {
            var rateW = bat.DischargeRate / 1000.0;
            var status = bat.IsCharging ? $"Şarj ({rateW:+0.0;-0.0;0.0} W)" : $"Deşarj ({rateW:+0.0;-0.0;0.0} W)";
            var tempStr = bat.BatteryTemperatureC is { } bt ? $" • {bt:0.0}°C" : string.Empty;
            BatteryStatsText = $"%{bat.BatteryPercentage} • {status}{tempStr}";
            BatteryHealthText = $"Sağlık: %{bat.BatteryHealth:0.0} ({bat.FullChargeCapacity / 1000.0:0.1}/{bat.DesignCapacity / 1000.0:0.1} Wh) • {bat.CycleCount} döngü";
        }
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
        HasFeedbackMessage = false;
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
    private Task DeactivateGpuAsync() => _hardware.DeactivateGpuKillProcessesAsync();

    [RelayCommand]
    private Task RefreshAllAsync() => _hardware.RefreshAllAsync();

    [RelayCommand]
    private void OpenLogsFolder()
    {
        try
        {
            var logDir = Path.Combine(Folders.AppData, "log");
            Directory.CreateDirectory(logDir);
            Process.Start(new ProcessStartInfo("explorer.exe", logDir) { UseShellExecute = true });
        }
        catch { /* Ignored */ }
    }

    [RelayCommand]
    private void DismissFeedback() => HasFeedbackMessage = false;
}

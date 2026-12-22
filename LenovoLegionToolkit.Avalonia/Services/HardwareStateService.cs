using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;
using LenovoLegionToolkit.Lib.Controllers.Sensors;
using LenovoLegionToolkit.Lib.Extensions;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Features.WhiteKeyboardBacklight;
using LenovoLegionToolkit.Lib.Listeners;
using LenovoLegionToolkit.Lib.SoftwareDisabler;
using LenovoLegionToolkit.Lib.System;
using LenovoLegionToolkit.Lib.Utils;

namespace LenovoLegionToolkit.Avalonia.Services;

public enum KeyboardBacklightKind
{
    None,
    WhiteThreeLevel,
    WhiteOneLevel,
    RgbFourZone,
    Spectrum
}

public sealed class HardwareStateService : IDisposable
{
    private const int MaxHistorySamples = 30;

    private readonly PowerModeFeature _powerModeFeature;
    private readonly PowerModeListener _powerModeListener;
    private readonly WhiteKeyboardBacklightFeature _whiteKeyboardBacklightFeature;
    private readonly OneLevelWhiteKeyboardBacklightFeature _oneLevelWhiteKeyboardBacklightFeature;
    private readonly RGBKeyboardBacklightController _rgbKeyboardBacklightController;
    private readonly SpectrumKeyboardBacklightController _spectrumKeyboardBacklightController;
    private readonly RGBKeyboardBacklightListener _rgbKeyboardBacklightListener;
    private readonly TouchpadLockFeature _touchpadLockFeature;
    private readonly DriverKeyListener _driverKeyListener;
    private readonly SpecialKeyListener _specialKeyListener;
    private readonly BatteryFeature _batteryFeature;
    private readonly SensorsController _sensorsController;
    private readonly GPUController _gpuController;
    private readonly MicrophoneMonitorService _microphoneMonitor;
    private readonly CameraMonitorService _cameraMonitor;
    private readonly VantageDisabler _vantageDisabler;
    private readonly LegionZoneDisabler _legionZoneDisabler;
    private readonly FnKeysDisabler _fnKeysDisabler;
    private readonly AIController _aiController;

    private readonly object _telemetryLock = new();
    private readonly List<double> _cpuTempHistory = [];
    private readonly List<double> _gpuTempHistory = [];

    private CancellationTokenSource? _telemetryCts;
    private Task? _telemetryTask;
    private int _telemetryRefCount;
    private int _telemetryTick;
    private bool _isInitialized;
    private bool _disposed;

    public HardwareStateService(
        PowerModeFeature powerModeFeature,
        PowerModeListener powerModeListener,
        WhiteKeyboardBacklightFeature whiteKeyboardBacklightFeature,
        OneLevelWhiteKeyboardBacklightFeature oneLevelWhiteKeyboardBacklightFeature,
        RGBKeyboardBacklightController rgbKeyboardBacklightController,
        SpectrumKeyboardBacklightController spectrumKeyboardBacklightController,
        RGBKeyboardBacklightListener rgbKeyboardBacklightListener,
        TouchpadLockFeature touchpadLockFeature,
        DriverKeyListener driverKeyListener,
        SpecialKeyListener specialKeyListener,
        BatteryFeature batteryFeature,
        SensorsController sensorsController,
        GPUController gpuController,
        MicrophoneMonitorService microphoneMonitor,
        CameraMonitorService cameraMonitor,
        VantageDisabler vantageDisabler,
        LegionZoneDisabler legionZoneDisabler,
        FnKeysDisabler fnKeysDisabler,
        AIController aiController)
    {
        _powerModeFeature = powerModeFeature;
        _powerModeListener = powerModeListener;
        _whiteKeyboardBacklightFeature = whiteKeyboardBacklightFeature;
        _oneLevelWhiteKeyboardBacklightFeature = oneLevelWhiteKeyboardBacklightFeature;
        _rgbKeyboardBacklightController = rgbKeyboardBacklightController;
        _spectrumKeyboardBacklightController = spectrumKeyboardBacklightController;
        _rgbKeyboardBacklightListener = rgbKeyboardBacklightListener;
        _touchpadLockFeature = touchpadLockFeature;
        _driverKeyListener = driverKeyListener;
        _specialKeyListener = specialKeyListener;
        _batteryFeature = batteryFeature;
        _sensorsController = sensorsController;
        _gpuController = gpuController;
        _microphoneMonitor = microphoneMonitor;
        _cameraMonitor = cameraMonitor;
        _vantageDisabler = vantageDisabler;
        _legionZoneDisabler = legionZoneDisabler;
        _fnKeysDisabler = fnKeysDisabler;
        _aiController = aiController;
    }

    public MachineInformation? MachineInfo { get; private set; }

    public bool IsVantageEnabled { get; private set; }
    public bool IsFnKeysEnabled { get; private set; }
    public bool IsLegionZoneEnabled { get; private set; }
    public bool HasConflictingSoftware => IsVantageEnabled || IsFnKeysEnabled || IsLegionZoneEnabled;

    public bool IsPowerModeSupported { get; private set; }
    public PowerModeState CurrentPowerMode { get; private set; } = PowerModeState.Balance;
    public PowerModeState[] AvailablePowerModes { get; private set; } = [];
    public bool IsPowerModeSwitching { get; private set; }

    public KeyboardBacklightKind KeyboardKind { get; private set; } = KeyboardBacklightKind.None;
    public string KeyboardBacklightLabel { get; private set; } = "Desteklenmiyor";
    public bool IsKeyboardBacklightOn { get; private set; }

    public bool IsMicrophoneSupported => _microphoneMonitor.IsSupported;
    public MicrophoneState MicrophoneState => _microphoneMonitor.CurrentState;

    public CameraLockState CameraState => _cameraMonitor.CurrentState;

    public bool IsTouchpadLockSupported { get; private set; }
    public TouchpadLockState TouchpadState { get; private set; } = TouchpadLockState.Off;

    public bool IsBatteryModeSupported { get; private set; }
    public BatteryState BatteryMode { get; private set; } = BatteryState.Normal;
    public BatteryInformation? BatteryInfo { get; private set; }
    public PowerAdapterStatus AdapterStatus { get; private set; } = PowerAdapterStatus.Connected;

    public bool IsSensorsSupported { get; private set; }
    public SensorsData LatestSensors { get; private set; } = SensorsData.Empty;

    public bool IsGpuMonitoringSupported { get; private set; }
    public GPUStatus? LatestGpuStatus { get; private set; }

    public IReadOnlyList<double> CpuTempHistory
    {
        get
        {
            lock (_telemetryLock)
                return _cpuTempHistory.ToArray();
        }
    }

    public IReadOnlyList<double> GpuTempHistory
    {
        get
        {
            lock (_telemetryLock)
                return _gpuTempHistory.ToArray();
        }
    }

    public event Action? StateUpdated;
    public event Action? TelemetryUpdated;
    public event Action<string>? ErrorOccurred;

    public async Task InitializeAsync()
    {
        if (_isInitialized)
            return;

        _isInitialized = true;

        try
        {
            MachineInfo = await Compatibility.GetMachineInformationAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to load machine info.", ex);
        }

        await RefreshSoftwareStatusAsync().ConfigureAwait(false);

        await Task.WhenAll(
            InitPowerModeAsync(),
            InitKeyboardBacklightAsync(),
            InitTouchpadAsync(),
            InitBatteryAsync(),
            InitSensorsAsync(),
            InitGpuAsync(),
            _microphoneMonitor.InitializeAsync(),
            _cameraMonitor.InitializeAsync()
        ).ConfigureAwait(false);

        try
        {
            await _aiController.StartIfNeededAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to start AIController.", ex);
        }

        WireEventListeners();
        StateUpdated?.Invoke();
    }

    private async Task RefreshSoftwareStatusAsync()
    {
        try
        {
            IsVantageEnabled = await _vantageDisabler.GetStatusAsync().ConfigureAwait(false) == SoftwareStatus.Enabled;
            IsLegionZoneEnabled = await _legionZoneDisabler.GetStatusAsync().ConfigureAwait(false) == SoftwareStatus.Enabled;
            IsFnKeysEnabled = await _fnKeysDisabler.GetStatusAsync().ConfigureAwait(false) == SoftwareStatus.Enabled;
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to check software status.", ex);
        }
    }

    private async Task InitPowerModeAsync()
    {
        try
        {
            IsPowerModeSupported = await _powerModeFeature.IsSupportedAsync().ConfigureAwait(false);
            if (!IsPowerModeSupported)
                return;

            AvailablePowerModes = await _powerModeFeature.GetAllStatesAsync().ConfigureAwait(false);
            await _powerModeFeature.EnsureGodModeStateIsAppliedAsync().ConfigureAwait(false);
            await _powerModeFeature.EnsureCorrectWindowsPowerSettingsAreSetAsync().ConfigureAwait(false);
            CurrentPowerMode = await _powerModeFeature.GetStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to init PowerMode.", ex);
        }
    }

    private async Task InitKeyboardBacklightAsync()
    {
        try
        {
            if (await _spectrumKeyboardBacklightController.IsSupportedAsync().ConfigureAwait(false))
            {
                KeyboardKind = KeyboardBacklightKind.Spectrum;
                try
                {
                    await _spectrumKeyboardBacklightController.StartAuroraIfNeededAsync().ConfigureAwait(false);
                }
                catch { /* Ignored */ }
            }
            else if (await _rgbKeyboardBacklightController.IsSupportedAsync().ConfigureAwait(false))
            {
                KeyboardKind = KeyboardBacklightKind.RgbFourZone;
                try
                {
                    await _rgbKeyboardBacklightController.SetLightControlOwnerAsync(true, true).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    if (Log.Instance.IsTraceEnabled)
                        Log.Instance.Trace($"Could not take RGB keyboard ownership (Vantage may be running).", ex);
                }
            }
            else if (await _whiteKeyboardBacklightFeature.IsSupportedAsync().ConfigureAwait(false))
            {
                KeyboardKind = KeyboardBacklightKind.WhiteThreeLevel;
            }
            else if (await _oneLevelWhiteKeyboardBacklightFeature.IsSupportedAsync().ConfigureAwait(false))
            {
                KeyboardKind = KeyboardBacklightKind.WhiteOneLevel;
            }
            else
            {
                KeyboardKind = KeyboardBacklightKind.None;
            }

            await RefreshKeyboardStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to init keyboard backlight.", ex);
        }
    }

    private async Task InitTouchpadAsync()
    {
        try
        {
            IsTouchpadLockSupported = await _touchpadLockFeature.IsSupportedAsync().ConfigureAwait(false);
            if (IsTouchpadLockSupported)
                TouchpadState = await _touchpadLockFeature.GetStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to init touchpad lock.", ex);
        }
    }

    private async Task InitBatteryAsync()
    {
        try
        {
            IsBatteryModeSupported = await _batteryFeature.IsSupportedAsync().ConfigureAwait(false);
            if (IsBatteryModeSupported)
            {
                await _batteryFeature.EnsureCorrectBatteryModeIsSetAsync().ConfigureAwait(false);
                BatteryMode = await _batteryFeature.GetStateAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to init battery feature.", ex);
        }

        await RefreshBatteryInfoAsync().ConfigureAwait(false);
    }

    private async Task InitSensorsAsync()
    {
        try
        {
            IsSensorsSupported = await _sensorsController.IsSupportedAsync().ConfigureAwait(false);
            if (IsSensorsSupported)
            {
                await _sensorsController.PrepareAsync().ConfigureAwait(false);
                LatestSensors = await _sensorsController.GetDataAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to init sensors.", ex);
            IsSensorsSupported = false;
        }
    }

    private Task InitGpuAsync()
    {
        try
        {
            IsGpuMonitoringSupported = _gpuController.IsSupported();
        }
        catch
        {
            IsGpuMonitoringSupported = false;
        }

        return Task.CompletedTask;
    }

    private void WireEventListeners()
    {
        _powerModeListener.Changed += (_, e) =>
        {
            CurrentPowerMode = e.State;
            StateUpdated?.Invoke();
        };

        _driverKeyListener.Changed += async (_, e) =>
        {
            if (e.DriverKey.HasFlag(DriverKey.FnF10))
                await RefreshTouchpadAsync().ConfigureAwait(false);

            if (e.DriverKey.HasFlag(DriverKey.FnSpace))
                await RefreshKeyboardStateAsync().ConfigureAwait(false);

            StateUpdated?.Invoke();
        };

        _specialKeyListener.Changed += async (_, e) =>
        {
            switch (e.SpecialKey)
            {
                case SpecialKey.WhiteBacklightOff or SpecialKey.WhiteBacklight1 or SpecialKey.WhiteBacklight2:
                case SpecialKey.SpectrumBacklightOff or SpecialKey.SpectrumBacklight1 or SpecialKey.SpectrumBacklight2 or SpecialKey.SpectrumBacklight3:
                case SpecialKey.SpectrumPreset1 or SpecialKey.SpectrumPreset2 or SpecialKey.SpectrumPreset3 or SpecialKey.SpectrumPreset4 or SpecialKey.SpectrumPreset5 or SpecialKey.SpectrumPreset6:
                    await RefreshKeyboardStateAsync().ConfigureAwait(false);
                    StateUpdated?.Invoke();
                    break;
            }
        };

        _rgbKeyboardBacklightListener.Changed += async (_, _) =>
        {
            await RefreshKeyboardStateAsync().ConfigureAwait(false);
            StateUpdated?.Invoke();
        };

        _microphoneMonitor.StateChanged += _ => StateUpdated?.Invoke();
        _cameraMonitor.StateChanged += _ => StateUpdated?.Invoke();
    }

    public void AcquireTelemetry()
    {
        lock (_telemetryLock)
        {
            _telemetryRefCount++;
            if (_telemetryRefCount == 1)
                StartTelemetryLoopUnsafe();
        }
    }

    public void ReleaseTelemetry()
    {
        lock (_telemetryLock)
        {
            if (_telemetryRefCount > 0)
                _telemetryRefCount--;

            if (_telemetryRefCount == 0)
                StopTelemetryLoopUnsafe();
        }
    }

    private void StartTelemetryLoopUnsafe()
    {
        _telemetryCts?.Cancel();
        _telemetryCts?.Dispose();
        _telemetryCts = new CancellationTokenSource();
        var token = _telemetryCts.Token;

        _telemetryTask = Task.Run(async () =>
        {
            await PollTelemetryOnceAsync(forceGpu: true).ConfigureAwait(false);

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1500));
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    await PollTelemetryOnceAsync(forceGpu: _telemetryTick % 3 == 0).ConfigureAwait(false);
                    _telemetryTick++;
                }
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    private void StopTelemetryLoopUnsafe()
    {
        _telemetryCts?.Cancel();
        _telemetryCts?.Dispose();
        _telemetryCts = null;
        _telemetryTask = null;
    }

    private async Task PollTelemetryOnceAsync(bool forceGpu)
    {
        if (IsSensorsSupported)
        {
            try
            {
                var data = await _sensorsController.GetDataAsync().ConfigureAwait(false);
                LatestSensors = data;

                lock (_telemetryLock)
                {
                    if (data.CPU.Temperature > 0)
                    {
                        _cpuTempHistory.Add(data.CPU.Temperature);
                        if (_cpuTempHistory.Count > MaxHistorySamples)
                            _cpuTempHistory.RemoveAt(0);
                    }

                    if (data.GPU.Temperature > 0)
                    {
                        _gpuTempHistory.Add(data.GPU.Temperature);
                        if (_gpuTempHistory.Count > MaxHistorySamples)
                            _gpuTempHistory.RemoveAt(0);
                    }
                }
            }
            catch (Exception ex)
            {
                if (Log.Instance.IsTraceEnabled)
                    Log.Instance.Trace($"Sensor polling failed.", ex);
            }
        }

        await RefreshBatteryInfoAsync().ConfigureAwait(false);

        if (forceGpu && IsGpuMonitoringSupported)
        {
            try
            {
                LatestGpuStatus = await _gpuController.RefreshNowAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (Log.Instance.IsTraceEnabled)
                    Log.Instance.Trace($"GPU polling failed.", ex);
            }
        }

        TelemetryUpdated?.Invoke();
    }

    private async Task RefreshBatteryInfoAsync()
    {
        try
        {
            BatteryInfo = Battery.GetBatteryInformation();
            AdapterStatus = await Power.IsPowerAdapterConnectedAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Battery info read failed.", ex);
        }
    }

    public async Task SetPowerModeAsync(PowerModeState target)
    {
        if (!IsPowerModeSupported || IsPowerModeSwitching)
            return;

        IsPowerModeSwitching = true;
        StateUpdated?.Invoke();

        try
        {
            await _powerModeFeature.SetStateAsync(target).ConfigureAwait(false);
            CurrentPowerMode = await _powerModeFeature.GetStateAsync().ConfigureAwait(false);
        }
        catch (PowerModeUnavailableWithoutACException)
        {
            ErrorOccurred?.Invoke("Performans / Özel modu pilde kullanılamaz. Şarj adaptörünü takın.");
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to switch power mode to {target}.", ex);
            ErrorOccurred?.Invoke($"Güç modu değiştirilemedi: {ex.Message}");
        }
        finally
        {
            IsPowerModeSwitching = false;
            StateUpdated?.Invoke();
        }
    }

    public async Task CycleKeyboardBacklightAsync()
    {
        try
        {
            switch (KeyboardKind)
            {
                case KeyboardBacklightKind.WhiteThreeLevel:
                    {
                        var current = await _whiteKeyboardBacklightFeature.GetStateAsync().ConfigureAwait(false);
                        var next = current switch
                        {
                            WhiteKeyboardBacklightState.Off => WhiteKeyboardBacklightState.Low,
                            WhiteKeyboardBacklightState.Low => WhiteKeyboardBacklightState.High,
                            _ => WhiteKeyboardBacklightState.Off
                        };
                        await _whiteKeyboardBacklightFeature.SetStateAsync(next).ConfigureAwait(false);
                        break;
                    }
                case KeyboardBacklightKind.WhiteOneLevel:
                    {
                        var current = await _oneLevelWhiteKeyboardBacklightFeature.GetStateAsync().ConfigureAwait(false);
                        var next = current == OneLevelWhiteKeyboardBacklightState.Off
                            ? OneLevelWhiteKeyboardBacklightState.On
                            : OneLevelWhiteKeyboardBacklightState.Off;
                        await _oneLevelWhiteKeyboardBacklightFeature.SetStateAsync(next).ConfigureAwait(false);
                        break;
                    }
                case KeyboardBacklightKind.RgbFourZone:
                    {
                        await _rgbKeyboardBacklightController.SetLightControlOwnerAsync(true).ConfigureAwait(false);
                        await _rgbKeyboardBacklightController.SetNextPresetAsync().ConfigureAwait(false);
                        break;
                    }
                case KeyboardBacklightKind.Spectrum:
                    {
                        var brightness = await _spectrumKeyboardBacklightController.GetBrightnessAsync().ConfigureAwait(false);
                        var next = brightness switch
                        {
                            0 => 3,
                            <= 3 => 6,
                            <= 6 => 9,
                            _ => 0
                        };
                        await _spectrumKeyboardBacklightController.SetBrightnessAsync(next).ConfigureAwait(false);
                        break;
                    }
            }

            await RefreshKeyboardStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to cycle keyboard backlight.", ex);
            ErrorOccurred?.Invoke($"Klavye ışığı değiştirilemedi: {ex.Message}");
        }
        finally
        {
            StateUpdated?.Invoke();
        }
    }

    public async Task RefreshKeyboardStateAsync()
    {
        try
        {
            switch (KeyboardKind)
            {
                case KeyboardBacklightKind.WhiteThreeLevel:
                    {
                        var state = await _whiteKeyboardBacklightFeature.GetStateAsync().ConfigureAwait(false);
                        IsKeyboardBacklightOn = state != WhiteKeyboardBacklightState.Off;
                        KeyboardBacklightLabel = state switch
                        {
                            WhiteKeyboardBacklightState.Off => "Kapalı",
                            WhiteKeyboardBacklightState.Low => "Düşük",
                            WhiteKeyboardBacklightState.High => "Yüksek",
                            _ => state.ToString()
                        };
                        break;
                    }
                case KeyboardBacklightKind.WhiteOneLevel:
                    {
                        var state = await _oneLevelWhiteKeyboardBacklightFeature.GetStateAsync().ConfigureAwait(false);
                        IsKeyboardBacklightOn = state == OneLevelWhiteKeyboardBacklightState.On;
                        KeyboardBacklightLabel = IsKeyboardBacklightOn ? "Açık" : "Kapalı";
                        break;
                    }
                case KeyboardBacklightKind.RgbFourZone:
                    {
                        var state = await _rgbKeyboardBacklightController.GetStateAsync().ConfigureAwait(false);
                        IsKeyboardBacklightOn = state.SelectedPreset != RGBKeyboardBacklightPreset.Off;
                        KeyboardBacklightLabel = state.SelectedPreset switch
                        {
                            RGBKeyboardBacklightPreset.Off => "Kapalı",
                            RGBKeyboardBacklightPreset.One => "Profil 1",
                            RGBKeyboardBacklightPreset.Two => "Profil 2",
                            RGBKeyboardBacklightPreset.Three => "Profil 3",
                            RGBKeyboardBacklightPreset.Four => "Profil 4",
                            _ => state.SelectedPreset.ToString()
                        };
                        break;
                    }
                case KeyboardBacklightKind.Spectrum:
                    {
                        var brightness = await _spectrumKeyboardBacklightController.GetBrightnessAsync().ConfigureAwait(false);
                        IsKeyboardBacklightOn = brightness > 0;
                        KeyboardBacklightLabel = brightness switch
                        {
                            0 => "Kapalı",
                            <= 3 => "Düşük",
                            <= 6 => "Orta",
                            _ => "Yüksek"
                        };
                        break;
                    }
                default:
                    IsKeyboardBacklightOn = false;
                    KeyboardBacklightLabel = "Yok";
                    break;
            }
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to refresh keyboard backlight state.", ex);

            KeyboardBacklightLabel = IsVantageEnabled ? "Vantage Aktif" : "Okunamadı";
            IsKeyboardBacklightOn = false;
        }
    }

    public async Task ToggleMicrophoneAsync()
    {
        try
        {
            await _microphoneMonitor.ToggleAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"Mikrofon değiştirilemedi: {ex.Message}");
        }
        finally
        {
            StateUpdated?.Invoke();
        }
    }

    public async Task ToggleTouchpadLockAsync()
    {
        if (!IsTouchpadLockSupported)
            return;

        try
        {
            var next = TouchpadState == TouchpadLockState.Off ? TouchpadLockState.On : TouchpadLockState.Off;
            await _touchpadLockFeature.SetStateAsync(next).ConfigureAwait(false);
            await RefreshTouchpadAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"Touchpad değiştirilemedi: {ex.Message}");
        }
        finally
        {
            StateUpdated?.Invoke();
        }
    }

    public async Task RefreshTouchpadAsync()
    {
        if (!IsTouchpadLockSupported)
            return;

        try
        {
            TouchpadState = await _touchpadLockFeature.GetStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to refresh touchpad state.", ex);
        }
    }

    public async Task RefreshCameraAsync()
    {
        await _cameraMonitor.RefreshFromHardwareAsync().ConfigureAwait(false);
        StateUpdated?.Invoke();
    }

    public async Task SetBatteryModeAsync(BatteryState state)
    {
        if (!IsBatteryModeSupported)
            return;

        try
        {
            await _batteryFeature.SetStateAsync(state).ConfigureAwait(false);
            BatteryMode = await _batteryFeature.GetStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"Pil modu değiştirilemedi: {ex.Message}");
        }
        finally
        {
            StateUpdated?.Invoke();
        }
    }

    public async Task DeactivateGpuKillProcessesAsync()
    {
        if (!IsGpuMonitoringSupported)
            return;

        try
        {
            await _gpuController.KillGPUProcessesAsync().ConfigureAwait(false);
            LatestGpuStatus = await _gpuController.RefreshNowAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"dGPU işlemleri sonlandırılamadı: {ex.Message}");
        }
        finally
        {
            TelemetryUpdated?.Invoke();
        }
    }

    public async Task RefreshAllAsync()
    {
        await RefreshSoftwareStatusAsync().ConfigureAwait(false);
        if (IsPowerModeSupported)
            CurrentPowerMode = await _powerModeFeature.GetStateAsync().ConfigureAwait(false);
        await RefreshKeyboardStateAsync().ConfigureAwait(false);
        await RefreshTouchpadAsync().ConfigureAwait(false);
        await _microphoneMonitor.RefreshAsync().ConfigureAwait(false);
        await _cameraMonitor.RefreshFromHardwareAsync().ConfigureAwait(false);
        if (IsBatteryModeSupported)
            BatteryMode = await _batteryFeature.GetStateAsync().ConfigureAwait(false);
        await PollTelemetryOnceAsync(forceGpu: true).ConfigureAwait(false);
        StateUpdated?.Invoke();
    }

    public async Task ShutdownAsync()
    {
        lock (_telemetryLock)
        {
            _telemetryRefCount = 0;
            StopTelemetryLoopUnsafe();
        }

        try { await _aiController.StopAsync().ConfigureAwait(false); } catch { }
        try
        {
            if (KeyboardKind == KeyboardBacklightKind.RgbFourZone)
                await _rgbKeyboardBacklightController.SetLightControlOwnerAsync(false).ConfigureAwait(false);
        }
        catch { }

        Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        lock (_telemetryLock)
            StopTelemetryLoopUnsafe();

        _microphoneMonitor.Dispose();
        _cameraMonitor.Dispose();
    }
}

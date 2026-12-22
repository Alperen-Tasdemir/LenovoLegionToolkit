using System;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Listeners;
using LenovoLegionToolkit.Lib.Utils;

namespace LenovoLegionToolkit.Avalonia.Services;

public enum CameraLockState
{
    Unknown,
    Open,
    Locked
}

public sealed class CameraMonitorService(
    SpecialKeyListener specialKeyListener,
    NativeWindowsMessageListener nativeWindowsMessageListener) : IDisposable
{
    private static readonly string[] VirtualCameraKeywords =
    [
        "OBS",
        "Virtual",
        "Snap",
        "Broadcast",
        "DroidCam",
        "Iriun",
        "SplitCam",
        "ManyCam",
        "XSplit",
        "Logi Capture"
    ];

    private readonly object _sync = new();
    private CancellationTokenSource? _debounceCts;
    private bool _disposed;
    private bool _hasExplicitKeyUpdate;

    public CameraLockState CurrentState { get; private set; } = CameraLockState.Unknown;

    public event Action<CameraLockState>? StateChanged;

    public async Task InitializeAsync()
    {
        specialKeyListener.Changed += SpecialKeyListener_Changed;
        nativeWindowsMessageListener.Changed += NativeWindowsMessageListener_Changed;

        await RefreshFromHardwareAsync().ConfigureAwait(false);
    }

    public Task RefreshFromHardwareAsync() => Task.Run(() =>
    {
        var probed = ProbeHardwareState();
        SetState(probed, isExplicitKey: false);
    });

    private void SpecialKeyListener_Changed(object? sender, SpecialKeyListener.ChangedEventArgs e)
    {
        switch (e.SpecialKey)
        {
            case SpecialKey.CameraOn:
                SetState(CameraLockState.Open, isExplicitKey: true);
                break;
            case SpecialKey.CameraOff:
                SetState(CameraLockState.Locked, isExplicitKey: true);
                break;
        }
    }

    private void NativeWindowsMessageListener_Changed(object? sender, NativeWindowsMessageListener.ChangedEventArgs e)
    {
        if (e.Message is not (NativeWindowsMessage.DeviceConnected or NativeWindowsMessage.DeviceDisconnected))
            return;

        lock (_sync)
        {
            if (_disposed)
                return;

            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = new CancellationTokenSource();
            var token = _debounceCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(350, token).ConfigureAwait(false);
                    var probed = ProbeHardwareState();
                    if (!_hasExplicitKeyUpdate || probed != CameraLockState.Unknown)
                        SetState(probed, isExplicitKey: false);
                }
                catch (OperationCanceledException) { }
            }, token);
        }
    }

    private void SetState(CameraLockState next, bool isExplicitKey)
    {
        var changed = false;
        lock (_sync)
        {
            if (isExplicitKey)
                _hasExplicitKeyUpdate = true;

            if (CurrentState != next)
            {
                CurrentState = next;
                changed = true;
            }
        }

        if (changed)
            StateChanged?.Invoke(next);
    }

    private static CameraLockState ProbeHardwareState()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, Status, Present, PNPClass, DeviceID FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'");

            var anyPhysicalCameraFound = false;
            var anyPhysicalCameraActive = false;

            foreach (var obj in searcher.Get())
            {
                using (obj)
                {
                    var name = obj["Name"]?.ToString() ?? string.Empty;
                    var deviceId = obj["DeviceID"]?.ToString() ?? string.Empty;
                    var status = obj["Status"]?.ToString() ?? string.Empty;
                    var present = obj["Present"] is bool p && p;

                    if (string.IsNullOrWhiteSpace(name) || IsVirtualCamera(name, deviceId))
                        continue;

                    anyPhysicalCameraFound = true;
                    if (present && status.Equals("OK", StringComparison.OrdinalIgnoreCase))
                        anyPhysicalCameraActive = true;
                }
            }

            if (anyPhysicalCameraActive)
                return CameraLockState.Open;

            if (anyPhysicalCameraFound)
                return CameraLockState.Locked;

            // Many Lenovo/LOQ laptops physically disconnect USB UVC camera when e-shutter is switched off,
            // so zero present physical cameras on a laptop indicates shutter locked.
            return CameraLockState.Locked;
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to probe camera hardware state.", ex);

            return CameraLockState.Unknown;
        }
    }

    private static bool IsVirtualCamera(string name, string deviceId)
    {
        if (deviceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var keyword in VirtualCameraKeywords)
        {
            if (name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;
        }

        specialKeyListener.Changed -= SpecialKeyListener_Changed;
        nativeWindowsMessageListener.Changed -= NativeWindowsMessageListener_Changed;
    }
}

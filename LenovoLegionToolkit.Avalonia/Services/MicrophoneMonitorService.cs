using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Utils;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace LenovoLegionToolkit.Avalonia.Services;

public sealed class MicrophoneMonitorService(MicrophoneFeature microphoneFeature) : IMMNotificationClient, IDisposable
{
    private readonly object _sync = new();
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly List<(MMDevice Device, AudioEndpointVolume Volume)> _trackedEndpoints = [];
    private bool _disposed;

    public bool IsSupported { get; private set; }
    public MicrophoneState CurrentState { get; private set; } = MicrophoneState.On;

    public event Action<MicrophoneState>? StateChanged;

    public async Task InitializeAsync()
    {
        try
        {
            _enumerator.RegisterEndpointNotificationCallback(this);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to register NAudio endpoint callback.", ex);
        }

        await RefreshEndpointsAndStateAsync().ConfigureAwait(false);
    }

    public async Task ToggleAsync()
    {
        if (!IsSupported)
            return;

        var target = CurrentState == MicrophoneState.On ? MicrophoneState.Off : MicrophoneState.On;
        await microphoneFeature.SetStateAsync(target).ConfigureAwait(false);
        await RefreshStateOnlyAsync().ConfigureAwait(false);
    }

    public async Task RefreshAsync() => await RefreshEndpointsAndStateAsync().ConfigureAwait(false);

    private async Task RefreshEndpointsAndStateAsync()
    {
        IsSupported = await microphoneFeature.IsSupportedAsync().ConfigureAwait(false);

        RehookEndpoints();

        if (IsSupported)
            await RefreshStateOnlyAsync().ConfigureAwait(false);
    }

    private async Task RefreshStateOnlyAsync()
    {
        if (!IsSupported)
            return;

        try
        {
            var next = await microphoneFeature.GetStateAsync().ConfigureAwait(false);
            var changed = false;
            lock (_sync)
            {
                if (CurrentState != next)
                {
                    CurrentState = next;
                    changed = true;
                }
            }

            if (changed)
                StateChanged?.Invoke(next);
        }
        catch (Exception ex)
        {
            if (Log.Instance.IsTraceEnabled)
                Log.Instance.Trace($"Failed to read microphone state.", ex);
        }
    }

    private void RehookEndpoints()
    {
        lock (_sync)
        {
            UnhookEndpointsUnsafe();

            if (_disposed)
                return;

            try
            {
                foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                {
                    try
                    {
                        var vol = device.AudioEndpointVolume;
                        vol.OnVolumeNotification += OnAudioVolumeNotification;
                        _trackedEndpoints.Add((device, vol));
                    }
                    catch
                    {
                        device.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                if (Log.Instance.IsTraceEnabled)
                    Log.Instance.Trace($"Failed to enumerate capture endpoints.", ex);
            }
        }
    }

    private void UnhookEndpointsUnsafe()
    {
        foreach (var (device, vol) in _trackedEndpoints)
        {
            try
            {
                vol.OnVolumeNotification -= OnAudioVolumeNotification;
            }
            catch { /* Ignored */ }

            try
            {
                device.Dispose();
            }
            catch { /* Ignored */ }
        }

        _trackedEndpoints.Clear();
    }

    private void OnAudioVolumeNotification(AudioVolumeNotificationData data)
    {
        _ = Task.Run(RefreshStateOnlyAsync);
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => _ = Task.Run(RefreshEndpointsAndStateAsync);
    public void OnDeviceAdded(string pwstrDeviceId) => _ = Task.Run(RefreshEndpointsAndStateAsync);
    public void OnDeviceRemoved(string deviceId) => _ = Task.Run(RefreshEndpointsAndStateAsync);
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Capture)
            _ = Task.Run(RefreshEndpointsAndStateAsync);
    }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            UnhookEndpointsUnsafe();
        }

        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch { /* Ignored */ }

        _enumerator.Dispose();
    }
}

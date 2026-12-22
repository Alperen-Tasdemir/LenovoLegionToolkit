using System;
using Avalonia.Threading;
using LenovoLegionToolkit.Avalonia.Views;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Messaging;
using LenovoLegionToolkit.Lib.Messaging.Messages;
using LenovoLegionToolkit.Lib.Settings;

namespace LenovoLegionToolkit.Avalonia.Services;

public sealed class OsdNotificationService(ApplicationSettings settings)
{
    private OsdWindow? _osdWindow;
    private bool _started;

    public bool IsEnabled
    {
        get => !settings.Store.DontShowNotifications;
        set
        {
            settings.Store.DontShowNotifications = !value;
            settings.SynchronizeStore();
        }
    }

    public void Start()
    {
        if (_started)
            return;

        _started = true;
        MessagingCenter.Subscribe<NotificationMessage>(this, OnNotificationReceived);
    }

    private void OnNotificationReceived(NotificationMessage message)
    {
        if (!IsEnabled)
            return;

        var mapped = MapNotification(message);
        if (mapped is null)
            return;

        var (title, subtitle, accentHex) = mapped.Value;

        Dispatcher.UIThread.Post(() =>
        {
            _osdWindow ??= new OsdWindow();
            _osdWindow.ShowNotification(title, subtitle, accentHex);
        });
    }

    private static (string Title, string Subtitle, string AccentHex)? MapNotification(NotificationMessage msg)
    {
        var arg = msg.Args.Length > 0 ? msg.Args[0]?.ToString() ?? string.Empty : string.Empty;

        return msg.Type switch
        {
            NotificationType.PowerModeQuiet => ("Güç Modu", "Sessiz", "#38BDF8"),
            NotificationType.PowerModeBalance => ("Güç Modu", "Dengeli", "#3B82F6"),
            NotificationType.PowerModePerformance => ("Güç Modu", "Performans", "#EF4444"),
            NotificationType.PowerModeGodMode => ("Güç Modu", "Özel (Custom)", "#A855F7"),

            NotificationType.MicrophoneOn => ("Mikrofon", "Açık", "#22C55E"),
            NotificationType.MicrophoneOff => ("Mikrofon", "Kapalı (Sessiz)", "#EF4444"),

            NotificationType.CameraOn => ("Kamera", "Açık", "#22C55E"),
            NotificationType.CameraOff => ("Kamera", "Kilitli (Shutter)", "#EF4444"),

            NotificationType.TouchpadOn => ("Touchpad", "Açık", "#22C55E"),
            NotificationType.TouchpadOff => ("Touchpad", "Kilitli", "#F59E0B"),

            NotificationType.WhiteKeyboardBacklightOff => ("Klavye Işığı", "Kapalı", "#94A3B8"),
            NotificationType.WhiteKeyboardBacklightChanged => ("Klavye Işığı", string.IsNullOrEmpty(arg) ? "Açık" : arg, "#3B82F6"),

            NotificationType.RGBKeyboardBacklightOff => ("Klavye RGB", "Kapalı", "#94A3B8"),
            NotificationType.RGBKeyboardBacklightChanged => ("Klavye RGB", string.IsNullOrEmpty(arg) ? "Güncellendi" : arg, "#3B82F6"),

            NotificationType.SpectrumBacklightOff => ("Klavye Işığı", "Kapalı", "#94A3B8"),
            NotificationType.SpectrumBacklightChanged => ("Klavye Parlaklığı", string.IsNullOrEmpty(arg) ? "Güncellendi" : arg, "#3B82F6"),

            NotificationType.FnLockOn => ("Fn Kilidi", "Açık", "#3B82F6"),
            NotificationType.FnLockOff => ("Fn Kilidi", "Kapalı", "#94A3B8"),

            NotificationType.RefreshRate => ("Yenileme Hızı", arg, "#3B82F6"),
            _ => null
        };
    }
}

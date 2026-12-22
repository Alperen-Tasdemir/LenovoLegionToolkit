using Autofac;
using LenovoLegionToolkit.Avalonia.Services;
using LenovoLegionToolkit.Avalonia.ViewModels;
using LenovoLegionToolkit.Lib.Extensions;

namespace LenovoLegionToolkit.Avalonia;

public sealed class IoCModule : Module
{
    protected override void Load(ContainerBuilder builder)
    {
        builder.Register<AvaloniaMainThreadDispatcher>();
        builder.Register<NoOpSpectrumScreenCapture>();

        builder.Register<CameraMonitorService>();
        builder.Register<MicrophoneMonitorService>();
        builder.Register<HardwareStateService>();
        builder.Register<OsdNotificationService>();

        builder.Register<FlyoutViewModel>();
        builder.Register<MainWindowViewModel>();
    }
}

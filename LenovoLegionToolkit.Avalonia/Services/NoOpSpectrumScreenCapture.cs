using System.Threading;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;

namespace LenovoLegionToolkit.Avalonia.Services;

public sealed class NoOpSpectrumScreenCapture : SpectrumKeyboardBacklightController.IScreenCapture
{
    public void CaptureScreen(ref RGBColor[,] buffer, int width, int height, CancellationToken token)
    {
        // Spectrum Aurora screen-capture effect is not used in the tray-first MVP.
    }
}

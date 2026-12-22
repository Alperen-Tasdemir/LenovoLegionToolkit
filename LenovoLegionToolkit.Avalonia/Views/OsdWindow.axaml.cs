using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace LenovoLegionToolkit.Avalonia.Views;

public partial class OsdWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const nint WS_EX_TRANSPARENT = 0x00000020;
    private const nint WS_EX_TOOLWINDOW = 0x00000080;
    private const nint WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

    private readonly DispatcherTimer _hideTimer;

    public OsdWindow()
    {
        InitializeComponent();

        _hideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1800)
        };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyClickThroughFlags();
        PositionBottomCenter();
    }

    public void ShowNotification(string title, string subtitle, string accentHex)
    {
        TitleBlock.Text = title;
        SubtitleBlock.Text = subtitle;

        if (Color.TryParse(accentHex, out var color))
            AccentDot.Background = new SolidColorBrush(color);

        _hideTimer.Stop();

        if (!IsVisible)
            Show();

        PositionBottomCenter();
        _hideTimer.Start();
    }

    private void ApplyClickThroughFlags()
    {
        try
        {
            var handle = TryGetPlatformHandle()?.Handle ?? nint.Zero;
            if (handle == nint.Zero)
                return;

            var style = GetWindowLongPtr(handle, GWL_EXSTYLE);
            SetWindowLongPtr(handle, GWL_EXSTYLE, style | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }
        catch
        {
            // Non-fatal if OS rejects style update.
        }
    }

    private void PositionBottomCenter()
    {
        var screen = Screens.Primary;
        if (screen is null)
            return;

        var working = screen.WorkingArea;
        var scale = screen.Scaling;
        var widthPx = (int)(Width * scale);
        var heightPx = (int)((Bounds.Height > 0 ? Bounds.Height : 78) * scale);

        var x = working.X + (working.Width - widthPx) / 2;
        var y = working.Bottom - heightPx - (int)(36 * scale);
        Position = new PixelPoint(x, y);
    }
}

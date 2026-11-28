using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace Ambient.Desktop;

internal sealed class RegionPicker : Window
{
    private readonly Canvas layer = new();
    private readonly Rectangle selection = new()
    {
        Stroke = new SolidColorBrush(Color.FromRgb(211, 231, 230)),
        StrokeThickness = 2,
        Fill = new SolidColorBrush(Color.FromArgb(43, 185, 223, 222)),
        Visibility = Visibility.Hidden
    };
    private Position? origin;
    public ScreenRegion? SelectedRegion { get; private set; }

    public RegionPicker()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(106, 9, 12, 16));
        Topmost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        Content = layer;
        layer.Children.Add(selection);
        var hint = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(31, 38, 46)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(69, 78, 88)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 12, 18, 12),
            CornerRadius = new CornerRadius(6),
            Child = new TextBlock
            {
                Text = "Drag to select a screen region. Press Esc to cancel.",
                Foreground = Brushes.WhiteSmoke,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14
            },
            IsHitTestVisible = false
        };
        Canvas.SetTop(hint, 26);
        Canvas.SetLeft(hint, 32);
        layer.Children.Add(hint);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var display = Forms.SystemInformation.VirtualScreen;
        if (!SetWindowPos(new WindowInteropHelper(this).Handle, new nint(-1),
            display.X, display.Y, display.Width, display.Height, 0x0040))
            Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (GetCursorPos(out Position current))
        {
            origin = current;
            CaptureMouse();
            selection.Visibility = Visibility.Visible;
            Draw(current, current);
        }
        base.OnMouseLeftButtonDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (origin is Position start && GetCursorPos(out Position current))
            Draw(start, current);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (origin is Position start && GetCursorPos(out Position end))
        {
            origin = null;
            ReleaseMouseCapture();
            var region = new ScreenRegion(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Abs(start.X - end.X), Math.Abs(start.Y - end.Y));
            if (region.Valid)
            {
                SelectedRegion = region;
                DialogResult = true;
            }
            else
                selection.Visibility = Visibility.Hidden;
        }
        base.OnMouseLeftButtonUp(e);
    }

    private void Draw(Position start, Position end)
    {
        Point a = layer.PointFromScreen(new Point(start.X, start.Y));
        Point b = layer.PointFromScreen(new Point(end.X, end.Y));
        Canvas.SetLeft(selection, Math.Min(a.X, b.X));
        Canvas.SetTop(selection, Math.Min(a.Y, b.Y));
        selection.Width = Math.Abs(a.X - b.X);
        selection.Height = Math.Abs(a.Y - b.Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position { public int X; public int Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Position position);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}

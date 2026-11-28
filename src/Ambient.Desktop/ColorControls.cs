using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ambient.Desktop;

internal static class UiColor
{
    public static Color FromRgb(Rgb rgb) => Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue);

    public static Rgb FromHsv(double hue, double saturation, double value)
    {
        double chroma = saturation * value;
        double intermediate = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        double offset = value - chroma;
        var (r, g, b) = ((int)(hue / 60) % 6) switch
        {
            0 => (chroma, intermediate, 0d),
            1 => (intermediate, chroma, 0d),
            2 => (0d, chroma, intermediate),
            3 => (0d, intermediate, chroma),
            4 => (intermediate, 0d, chroma),
            _ => (chroma, 0d, intermediate)
        };
        return new Rgb((byte)Math.Round((r + offset) * 255), (byte)Math.Round((g + offset) * 255),
            (byte)Math.Round((b + offset) * 255));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(Rgb rgb)
    {
        int r = rgb.Red, g = rgb.Green, b = rgb.Blue;
        int maximum = Math.Max(r, Math.Max(g, b)), minimum = Math.Min(r, Math.Min(g, b));
        double range = maximum - minimum;
        double hue = range == 0 ? 0 : maximum == r ? (g - b) / range :
            maximum == g ? 2 + (b - r) / range : 4 + (r - g) / range;
        return ((hue * 60 + 360) % 360, maximum == 0 ? 0 : range / maximum, maximum / 255d);
    }
}

internal sealed class PickerSurface : FrameworkElement
{
    private double hue;
    private double saturation;
    private double value;
    public event Action? ColorChanged;
    public Rgb Color => UiColor.FromHsv(hue, saturation, value);

    public void SetColor(Rgb color)
    {
        (hue, saturation, value) = UiColor.ToHsv(color);
        InvalidateVisual();
    }

    public void SetHue(double value)
    {
        hue = value;
        Change();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var area = new Rect(RenderSize);
        var hueBrush = new LinearGradientBrush(Colors.White, UiColor.FromRgb(UiColor.FromHsv(hue, 1, 1)), 0);
        var valueBrush = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90);
        drawing.DrawRectangle(hueBrush, null, area);
        drawing.DrawRectangle(valueBrush, null, area);
        var thumb = new Point(Math.Clamp(saturation * ActualWidth, 6, Math.Max(6, ActualWidth - 6)),
            Math.Clamp((1 - value) * ActualHeight, 6, Math.Max(6, ActualHeight - 6)));
        drawing.DrawEllipse(null, new Pen(Brushes.Black, 4), thumb, 5, 5);
        drawing.DrawEllipse(null, new Pen(Brushes.White, 2), thumb, 5, 5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        CaptureMouse();
        Select(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
            Select(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Select(Point point)
    {
        saturation = Math.Clamp(point.X / ActualWidth, 0, 1);
        value = 1 - Math.Clamp(point.Y / ActualHeight, 0, 1);
        Change();
    }

    private void Change()
    {
        InvalidateVisual();
        ColorChanged?.Invoke();
    }
}

internal sealed class ColorPickerWindow : Window
{
    private readonly PickerSurface surface = new() { Height = 168, Cursor = Cursors.Cross };
    public Rgb Selected => surface.Color;

    public ColorPickerWindow(Window owner, Rgb initial)
    {
        Owner = owner;
        Title = "Choose a color";
        Width = 350;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("Surface");
        Foreground = (Brush)FindResource("Ink");
        surface.SetColor(initial);
        var content = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(surface);
        var hue = new Slider { Minimum = 0, Maximum = 359.99, Value = UiColor.ToHsv(initial).Hue, Margin = new Thickness(0, 14, 0, 6) };
        hue.ValueChanged += (_, args) => surface.SetHue(args.NewValue);
        content.Children.Add(hue);
        var hex = new TextBlock { Text = initial.ToString(), FontFamily = new FontFamily("Consolas"), FontSize = 15, Margin = new Thickness(0, 4, 0, 12) };
        surface.ColorChanged += () => hex.Text = Selected.ToString();
        content.Children.Add(hex);
        var button = new Button { Content = "Use color", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right };
        button.Click += (_, _) => DialogResult = true;
        content.Children.Add(button);
        Content = content;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            DialogResult = false;
        base.OnKeyDown(e);
    }
}

public sealed class KeyboardPreview : FrameworkElement
{
    private static readonly Typeface Typeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    private static readonly string[][] Rows =
    [
        ["Esc","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","Del"],
        ["~","1","2","3","4","5","6","7","8","9","0","−","=","⌫"],
        ["Tab","Q","W","E","R","T","Y","U","I","O","P","[","]","\\"],
        ["Caps","A","S","D","F","G","H","J","K","L",";","'","Enter"],
        ["Shift","Z","X","C","V","B","N","M",",",".","/","Shift"],
        ["Ctrl","Fn","⊞","Alt"," ","Alt","Ctrl","←","↑","↓","→"]
    ];
    private static readonly string[][] NumberPad =
    [
        ["Num","/","*","−"], ["7","8","9","+"], ["4","5","6","+"], ["1","2","3","↵"], ["0","0",".","↵"]
    ];

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color),
        typeof(KeyboardPreview), new FrameworkPropertyMetadata(Colors.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));
    public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        double scale = Math.Min(ActualWidth / 368, ActualHeight / 134);
        if (scale <= 0)
            return;

        drawing.PushTransform(new TranslateTransform((ActualWidth - 368 * scale) / 2, (ActualHeight - 134 * scale) / 2));
        drawing.PushTransform(new ScaleTransform(scale, scale));
        drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 19, 24)),
            new Pen(new SolidColorBrush(Color.FromRgb(61, 69, 81)), 1), new Rect(.5, .5, 367, 133), 9, 9);

        var fill = new SolidColorBrush(Color.FromRgb((byte)(22 + Color.R * .15), (byte)(25 + Color.G * .15), (byte)(32 + Color.B * .15)));
        var rim = new Pen(new SolidColorBrush(Color.FromArgb(135, Color.R, Color.G, Color.B)), .8);
        var legend = new SolidColorBrush(Color.FromRgb((byte)(112 + Color.R * .48), (byte)(115 + Color.G * .48), (byte)(122 + Color.B * .48)));
        for (int row = 0; row < Rows.Length; row++)
        {
            string[] labels = Rows[row];
            double x = 10, top = row == 0 ? 9 : 13 + row * 18;
            double[] weights = labels.Select(key => key == " " ? 5d : key.Length > 2 && row > 0 ? 1.52 : 1).ToArray();
            double unit = (270 - (labels.Length - 1) * 2.3) / weights.Sum();
            for (int i = 0; i < labels.Length; i++)
            {
                double width = weights[i] * unit;
                Key(labels[i], new Rect(x, top, width, row == 0 ? 13 : 15.5));
                x += width + 2.3;
            }
        }

        for (int row = 0; row < NumberPad.Length; row++)
        for (int i = 0; i < NumberPad[row].Length; i++)
            Key(NumberPad[row][i], new Rect(291 + i * 17.1, 31 + row * 18, 15.2, 15.5));
        drawing.Pop();
        drawing.Pop();

        void Key(string text, Rect bounds)
        {
            drawing.DrawRoundedRectangle(fill, rim, bounds, 2.4, 2.4);
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface, text.Length <= 2 ? 6.6 : 5.5, legend, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(label, new Point(bounds.X + (bounds.Width - label.Width) / 2,
                bounds.Y + (bounds.Height - label.Height) / 2));
        }
    }
}

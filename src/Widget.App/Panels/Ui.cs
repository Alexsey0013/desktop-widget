using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Widget.App.Panels;

/// Общий вид карточки, поля записи и сообщений.
static class Ui
{
    public static readonly Brush Ink = Solid(226, 235, 247), Soft = Solid(150, 170, 195), Back = Solid(11, 18, 30), Warn = Solid(255, 196, 92);

    public static SolidColorBrush Solid(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    public static void Dress(Window w, string title, double width)
    {
        w.Title = title; w.WindowStyle = WindowStyle.None; w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false; w.AllowsTransparency = true;
        w.Background = Brushes.Transparent; w.Width = width; w.SizeToContent = SizeToContent.Height; w.FontFamily = new("Bahnschrift, Segoe UI"); w.FontSize = 14;
    }

    public static TextBox Field(Brush line, bool many) => new()
    {
        AcceptsReturn = many, TextWrapping = TextWrapping.Wrap, Foreground = Ink, CaretBrush = Ink, Background = Solid(20, 30, 47), BorderBrush = line, BorderThickness = new(1), Padding = new(7, 6, 7, 6),
        SelectionBrush = Brushes.SteelBlue, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 20000,
    };

    public static Button Button(string text, Brush line, string tip)
    {
        var frame = new FrameworkElementFactory(typeof(Border)); frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(9)); frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        frame.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent }); frame.SetValue(Border.PaddingProperty, new Thickness(11, 5, 11, 6)); frame.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var look = new ControlTemplate(typeof(Button)) { VisualTree = frame };
        var b = new Button { Content = text, Foreground = Ink, Background = Back, BorderBrush = line, Template = look, ToolTip = tip, Margin = new(0, 0, 8, 0), Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = Solid(30, 45, 68); b.MouseLeave += (_, _) => b.Background = Back;
        return b;
    }
}

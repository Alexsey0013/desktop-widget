using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Widget.Core.Model;
using static Widget.App.Panels.Ui;

namespace Widget.App.Panels;

/// Каталог значков: девять в ряд, выбранный подсвечен.
sealed class IconGrid : WrapPanel
{
    readonly Dictionary<string, Button> _all = [];
    string _value = "";
    public Action<string>? Picked;

    public IconGrid()
    {
        Width = 9 * 37;
        foreach (var icon in TopicIcons.All)
        {
            var id = icon.Id; var b = Ui.Button("", Brushes.Transparent, icon.Title); b.Margin = new(1); b.Width = b.Height = 35; b.Focusable = false;
            System.Windows.Automation.AutomationProperties.SetName(b, "Значок: " + icon.Title);
            b.Content = new Path { Data = Geometry.Parse(icon.Path), Stroke = Soft, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 24, Height = 24, Margin = new(-6, 0, -6, 0) };
            b.Click += (_, _) => { Value = id; Picked?.Invoke(id); };
            _all[id] = b; Children.Add(b);
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            if (_all.TryGetValue(_value, out var was)) Mark(was, false);
            _value = value; if (_all.TryGetValue(value, out var now)) Mark(now, true);
        }
    }

    static void Mark(Button b, bool on) { b.BorderBrush = on ? Solid(90, 190, 240) : Brushes.Transparent; ((Path)b.Content).Stroke = on ? Solid(130, 215, 255) : Soft; }
}

/// Окошко «Значок темы» по правому щелчку на теме. Нажал значок – готово.
sealed class IconWindow : Window
{
    readonly IconGrid _grid = new();
    readonly TextBlock _title = new() { Foreground = Ink, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(3, 0, 0, 8) };
    Action<string>? _done;

    public IconWindow()
    {
        Dress(this, "Виджет ДНК: значок", 361);
        var body = new StackPanel { Margin = new(12, 12, 12, 10) }; body.Children.Add(_title); body.Children.Add(_grid);
        body.Children.Add(new TextBlock { Text = "Нажми значок. Esc – оставить как есть.", Foreground = Soft, FontSize = 12, Margin = new(3, 7, 0, 0) });
        Content = new Border { Background = Back, BorderBrush = Solid(80, 140, 200), BorderThickness = new(1.4), CornerRadius = new(14), Child = body };
        Topmost = true;
        _grid.Picked = id => { var d = _done; Hide(); d?.Invoke(id); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Hide(); } };
        Deactivated += (_, _) => Hide();
        Closing += (_, e) => { if (IsVisible) { e.Cancel = true; Hide(); } };
    }

    public void Ask(string topic, string icon, Action<string> done) { _title.Text = $"Значок темы «{topic}»"; _grid.Value = icon; _done = done; Show(); Activate(); }
}

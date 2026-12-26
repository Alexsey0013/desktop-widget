using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Widget.App.Looks;
using Widget.Core.Model;
using Widget.Core.State;
using static Widget.App.Panels.Ui;

namespace Widget.App.Panels;

/// Те же записи обычным списком: разделы сверху, темы – заголовками. Нажатие на запись открывает её карточку.
sealed class ListWindow : Window
{
    static readonly Brush Line = Solid(80, 140, 200);
    readonly WrapPanel _tabs = new() { Margin = new(18, 10, 10, 2) };
    readonly StackPanel _body = new() { Margin = new(18, 4, 12, 16) };
    readonly ScrollViewer _scroll;
    Board _board = Board.Empty; string _section = "plans";
    public Action<Navigation>? Pick;

    public ListWindow()
    {
        Dress(this, "Виджет ДНК: список", 460);
        var title = new DockPanel { Margin = new(18, 14, 14, 0), Background = Brushes.Transparent };
        var close = Ui.Button("✕", Line, "Закрыть (Esc)"); close.Margin = new(0); close.Click += (_, _) => Hide(); DockPanel.SetDock(close, Dock.Right); title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = "Списком", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center });
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        var all = new DockPanel(); foreach (var x in new UIElement[] { title, _tabs }) { DockPanel.SetDock(x, Dock.Top); all.Children.Add(x); }
        all.Children.Add(_scroll = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = new Border { Background = Back, BorderBrush = Line, BorderThickness = new(1.4), CornerRadius = new(14), Child = all };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Hide(); } };
        Closing += (_, e) => { if (IsVisible) { e.Cancel = true; Hide(); } };
    }

    public void Open(Board board, string? section) { _section = section ?? _section; Fill(board); Show(); Activate(); }

    static Brush Of(System.Numerics.Vector3 c) => Solid((byte)(c.X * 255), (byte)(c.Y * 255), (byte)(c.Z * 255));

    /// Записи поменялись – список обновляется, место прокрутки остаётся.
    public void Fill(Board board)
    {
        _board = board; _tabs.Children.Clear(); _body.Children.Clear();
        for (int i = 0; i < board.Sections.Count; i++)
        {
            var s = board.Sections[i]; bool on = s.Id == _section; var b = Ui.Button($"{s.Name}  {s.Count}", on ? Of(Palette.Section(i)) : Solid(45, 62, 86), s.Name); b.ToolTip = null;
            b.Foreground = on ? Ink : Soft; b.Margin = new(0, 0, 6, 6); b.Click += (_, _) => { _section = s.Id; Fill(_board); _scroll.ScrollToTop(); }; _tabs.Children.Add(b);
        }
        if (board.Sections.FirstOrDefault(s => s.Id == _section) is not { } open) return;
        if (open.Error != null || open.Count == 0) _body.Children.Add(new TextBlock { Text = open.Error ?? "Пока пусто", Foreground = open.Error is null ? Soft : Warn, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) });
        foreach (var t in open.Topics)
        {
            _body.Children.Add(new TextBlock { Text = $"{t.Name}  {t.Items.Count}", Foreground = Of(Palette.Topic(t.Color)), FontWeight = FontWeights.SemiBold, Margin = new(0, 12, 0, 4) });
            foreach (var item in t.Items)
            {
                var b = Ui.Button("", Brushes.Transparent, "Открыть карточку"); b.Margin = new(-8, 0, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Stretch;
                System.Windows.Automation.AutomationProperties.SetName(b, item.Title);
                b.Content = new TextBlock { Text = item.Title, TextWrapping = TextWrapping.Wrap, Foreground = Ink };
                b.Click += (_, _) => Pick?.Invoke(new(open.Id, t.Name, item.Id)); _body.Children.Add(b);
            }
        }
    }
}

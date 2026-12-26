using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Widget.App.Hearing;
using Widget.Core.Hearing;
using static Widget.App.Panels.Ui;

namespace Widget.App.Panels;

/// Поле быстрой мысли. Набранное не пропадает: спрятанное поле откроется с тем же текстом.
sealed class CaptureWindow : Window
{
    readonly Dictation _hearing;
    readonly Button _mic = Ui.Button("🎤", Solid(80, 140, 200), "Наговорить. Речь распознаётся на этом компьютере, без интернета");
    readonly Rectangle[] _bars = new Rectangle[48];
    readonly float[] _loud = new float[48];
    readonly StackPanel _wave = new() { Orientation = Orientation.Horizontal, Height = 28, Margin = new(2, 6, 0, 0), Visibility = Visibility.Collapsed };
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(50) };
    DateTime _since; int _at, _run;

    readonly TextBox _text = Field(Solid(70, 110, 160), true);
    readonly TextBlock _hint = new() { Foreground = Soft, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(2, 7, 0, 0) };
    readonly TextBlock _where = new() { Foreground = Ink, FontWeight = FontWeights.SemiBold, Margin = new(2, 0, 0, 8), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBox _name = Field(Solid(70, 110, 160), false);
    readonly StackPanel _named = new() { Margin = new(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    readonly DockPanel _row = new();
    readonly IconGrid _icons = new(); bool _picked;
    /// Какой значок подходит к названию, пока его не выбрали вручную.
    public Func<string, string>? Suggest;
    /// Значок новой темы. Chosen – его выбрали рукой.
    public string Sign => _icons.Value;
    public bool Chosen => _picked;
    string _usual = "";
    /// Enter – туда, что написано над полем. Leave – Esc.
    public Action? Send, Leave;

    public string Voice { set => _hearing.Model = value; }

    public CaptureWindow(string? sample)
    {
        _hearing = new(sample) { Level = x => { _loud[_at] = x; _at = (_at + 1) % _loud.Length; } }; _tick.Tick += (_, _) => Beat();
        for (int i = 0; i < _bars.Length; i++) _wave.Children.Add(_bars[i] = new() { Width = 4, Height = 3, RadiusX = 2, RadiusY = 2, Margin = new(0, 0, 2.6, 0), VerticalAlignment = VerticalAlignment.Center, Fill = Solid(90, 190, 240) });
        // Поле спрятали посреди речи: микрофон выключаем, а сказанное кладём в поле.
        IsVisibleChanged += (_, _) => { if (!IsVisible && _hearing.Now == Dictation.Phase.Listening) Dictate(); };
        Application.Current.Exit += (_, _) => _hearing.Cancel();
        Dress(this, "Виджет ДНК: мысль", 360);
        _text.MinHeight = 56; _text.MaxHeight = 220; _text.BorderThickness = new(0); _text.FontSize = 15;
        var body = new StackPanel { Margin = new(12, 12, 12, 10) }; 
        _mic.Focusable = false; _mic.Margin = new(8, 0, 0, 0); _mic.VerticalAlignment = VerticalAlignment.Top; _mic.Click += (_, _) => Dictate();
        DockPanel.SetDock(_mic, Dock.Right); _row.Children.Add(_mic); _row.Children.Add(_text);
        _name.MaxLength = 40; _name.FontSize = 15; _name.TextChanged += (_, _) => { Say(null); if (Naming && !_picked) _icons.Value = Suggest?.Invoke(NewTopic) ?? ""; };
        _icons.Picked = _ => _picked = true;
        _named.Children.Add(new TextBlock { Text = "Название темы", Foreground = Soft, FontSize = 12, Margin = new(2, 0, 0, 3) }); _named.Children.Add(_name);
        _named.Children.Add(new TextBlock { Text = "Значок: подберу сам, или нажми другой", Foreground = Soft, FontSize = 12, Margin = new(2, 8, 0, 3) }); _named.Children.Add(_icons);
        body.Children.Add(_where); body.Children.Add(_named); body.Children.Add(_row); body.Children.Add(_wave); body.Children.Add(_hint);
        Content = new Border { Background = Back, BorderBrush = Solid(80, 140, 200), BorderThickness = new(1.4), CornerRadius = new(14), Child = body };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; if (_hearing.Now != Dictation.Phase.Idle) Hush(); else Leave?.Invoke(); }
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Enter(); }
        };
        _text.TextChanged += (_, _) => { if (_hearing.Now == Dictation.Phase.Idle) Say(null); };
        Closing += (_, e) => { if (IsVisible) { e.Cancel = true; Leave?.Invoke(); } };
    }

    void Enter()
    {
        if (Busy || _hearing.Now == Dictation.Phase.Thinking) return;
        if (_hearing.Now == Dictation.Phase.Listening) { Dictate(); return; }
        if (Naming && NewTopic == "") { Say("Сначала впиши название темы."); _name.Focus(); }
        // Пустых тем виджет не хранит: тема появляется вместе с первой записью.
        else if (!OnlyName && Thought == "") { if (Naming) Say("Теперь первая запись в эту тему."); _text.Focus(); }
        else Send?.Invoke();
    }

    /// Первое нажатие включает микрофон, второе выключает, и текст встаёт туда, где стоял курсор.
    async void Dictate()
    {
        if (Busy || _hearing.Now == Dictation.Phase.Thinking) return;
        Activate(); _text.Focus();
        if (_hearing.Now == Dictation.Phase.Idle)
        {
            try { _hearing.Start(); } catch (IOException e) { Say("Диктовка: " + e.Message + "."); return; }
            Array.Clear(_loud); _since = DateTime.Now; _tick.Start(); Reflect(); return;
        }
        _tick.Stop(); int run = ++_run; string? problem = null;
        var wait = _hearing.Finish(); Reflect();
        Slow(run);
        try { var heard = await wait; if (run != _run) return; if (heard == "") problem = "Ничего не услышал. Проверь микрофон и скажи ещё раз."; else Insert(heard); }
        catch (Exception e) { if (run != _run) return; problem = "Диктовка: " + e.Message + "."; }
        Reflect(); if (problem != null) Say(problem);
    }

    async void Slow(int run)
    {
        await Task.Delay(7000);
        if (run == _run && _hearing.Now == Dictation.Phase.Thinking) _hint.Text = "Видеокарта готовится, такое бывает в первый раз после установки. До полминуты. Esc – отменить.";
    }

    void Insert(string heard)
    {
        int at = _text.SelectionStart; var before = _text.Text[..at];
        if (before != "" && !char.IsWhiteSpace(before[^1])) heard = " " + heard;
        int end = at + _text.SelectionLength; if (end < _text.Text.Length && !char.IsWhiteSpace(_text.Text[end])) heard += " ";
        _text.SelectedText = heard; _text.Select(at + heard.Length, 0);
    }

    void Hush() { _run++; _tick.Stop(); _hearing.Cancel(); Reflect(); Say("Диктовка отменена."); }

    /// Кнопка, полоски громкости и подсказка по состоянию диктовки. Всё внутри этой же рамки.
    void Reflect()
    {
        var now = _hearing.Now; _mic.IsEnabled = now != Dictation.Phase.Thinking;
        _mic.Content = now switch { Dictation.Phase.Listening => "■", Dictation.Phase.Thinking => "…", _ => "🎤" };
        _wave.Visibility = now == Dictation.Phase.Listening ? Visibility.Visible : Visibility.Collapsed;
        _hint.Foreground = Soft;
        if (now == Dictation.Phase.Idle) Say(null);
        else if (now == Dictation.Phase.Thinking) _hint.Text = "Распознаю на твоём компьютере… Esc – отменить.";
        else Beat();
    }

    void Beat()
    {
        var t = DateTime.Now - _since;
        for (int i = 0; i < _bars.Length; i++) _bars[i].Height = 3 + 23 * Math.Min(1, Math.Sqrt(_loud[(_at + i) % _loud.Length]) * 2.2);
        _hint.Text = $"Слушаю {(int)t.TotalMinutes}:{t.Seconds:00}. ■ или Enter – закончить, Esc – отменить.";
        if (t.TotalSeconds >= Speech.MaxSeconds) Dictate();
    }

    public string Thought { get => _text.Text.Trim(); set => _text.Text = value; }
    /// Пока мысль пишется в файл, второй раз её не отправить.
    public bool Busy { get => !_text.IsEnabled; set { _text.IsEnabled = !value; if (!value) _text.Focus(); } }

    /// Спрашиваем название новой темы. OnlyName – запись уже есть, её перетащили на «плюс».
    public bool Naming { get; private set; }
    public bool OnlyName { get; private set; }
    public string NewTopic => _name.Text.Trim();
    /// Мысль, которую можно положить нажатием на фигуру.
    public bool Ready => IsVisible && !OnlyName && Thought != "" && _hearing.Now == Dictation.Phase.Idle;

    public void Open(bool copies, bool naming = false, bool onlyName = false)
    {
        Naming = naming; OnlyName = onlyName; _picked = false; _name.Text = ""; _icons.Value = naming ? Suggest?.Invoke("") ?? "" : "";
        _named.Visibility = naming ? Visibility.Visible : Visibility.Collapsed; _row.Visibility = onlyName ? Visibility.Collapsed : Visibility.Visible;
        _usual = onlyName ? "Enter – создать тему и перенести запись. Esc – оставить как было." : naming ? "Enter – создать тему с этой записью. Esc – закрыть." : "Enter – сохранить. Нажми раздел – ляжет в его общий список, нажми тему – в неё. Shift+Enter – новая строка." + (copies ? " Пробный режим: пишу в копии, не в базу." : "");
        Reflect(); Show(); Activate(); if (naming) _name.Focus(); else _text.Focus(); _text.CaretIndex = _text.Text.Length;
    }

    /// Куда ляжет запись по Enter.
    public void Aim(string where) => _where.Text = where;

    public void Say(string? problem) { _hint.Text = problem ?? _usual; _hint.Foreground = problem is null ? Soft : Warn; }
}

/// Сообщение с «Отменить». Через 10 секунд уходит само, даже под мышью, а по «Готово» – сразу. Ввод у других программ не забирает.
sealed class ToastWindow : Window
{
    readonly TextBlock _text = new() { Foreground = Ink, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) };
    readonly Button _undo = Ui.Button("Отменить", Solid(80, 140, 200), "Вернуть как было");
    readonly Button _ok = Ui.Button("Готово", Solid(80, 140, 200), "Убрать сообщение");
    readonly System.Windows.Threading.DispatcherTimer _timer = new();
    Action? _act;

    public ToastWindow()
    {
        Dress(this, "Виджет ДНК: сообщение", 430);
        ShowActivated = false; Topmost = true; Focusable = false;
        var row = new DockPanel { Margin = new(14, 11, 8, 11) }; 
        foreach (var b in new[] { _ok, _undo }) { DockPanel.SetDock(b, Dock.Right); b.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(b); }
        _ok.Margin = new(6, 0, 0, 0); _ok.Click += (_, _) => Leave();
        row.Children.Add(_text);
        Content = new Border { Background = Back, BorderBrush = Solid(80, 140, 200), BorderThickness = new(1.4), CornerRadius = new(14), Child = row };
        _undo.Click += (_, _) => { var a = _act; Leave(); a?.Invoke(); };
        _timer.Tick += (_, _) => Leave();
    }

    void Leave() { _timer.Stop(); _act = null; Hide(); }

    public void Say(string text, Action? undo)
    {
        _text.Text = text; _act = undo; _undo.Visibility = undo is null ? Visibility.Collapsed : Visibility.Visible;
        _timer.Stop(); _timer.Interval = TimeSpan.FromSeconds(undo is null ? 7 : 10); _timer.Start();
        Show();
    }
}

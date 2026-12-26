using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Widget.App.Desktop;
using Widget.Core.Model;
using static Widget.App.Panels.Ui;
using Visibility = System.Windows.Visibility;

namespace Widget.App.Panels;

/// Карточка записи или скилла. Правку сама не пишет, а просит об этом программу.
sealed class CardWindow : Window
{
    readonly StackPanel _body = new() { Margin = new(20, 18, 16, 18) };
    readonly Border _frame;
    /// true – нажат Esc или «Назад», false – карточку закрыло что-то другое.
    public Action? Back_, Settled;
    public Action<Entry, IReadOnlyList<string>, string>? Save;
    public Action<Entry>? Delete, Done;
    Entry? _entry; Action? _again; List<TextBox> _fields = []; TextBlock? _note; TextBox? _topic; string _was = ""; IReadOnlyList<string> _known = []; bool _warned;
    public bool Editing => _fields.Count > 0;
    bool Dirty => Editing && (Topic != _was || !_fields.Select(f => f.Text.ReplaceLineEndings("\n")).SequenceEqual(_entry!.Fields!));
    string Topic => _topic!.Text.Trim() is { Length: > 0 } t ? t : Entry.NoTopic;
    void Send() => Save?.Invoke(_entry!, [.. _fields.Select(f => f.Text)], Topic);

    public CardWindow()
    {
        Dress(this, "Виджет ДНК: карточка", 440);
        Content = _frame = new Border { Background = Back, CornerRadius = new(14), BorderThickness = new(1.4), Child = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Leave(); }
            if (e.Key == Key.Enter && Editing && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Send(); }
        };
        Closing += (_, e) => { if (IsVisible) { e.Cancel = true; Leave(); } };
    }

    /// Из правки – к карточке, из карточки – назад. Несохранённое выбрасывается только со второго раза.
    void Leave()
    {
        if (!Editing) { Back_?.Invoke(); return; }
        if (Dirty && !_warned) { _warned = true; Say("Правка не сохранена. Ещё раз Esc – выбросить её"); return; }
        _fields = []; _again!(); Settled?.Invoke();
    }

    /// Можно ли закрыть карточку, ничего не потеряв. Если нельзя, говорит почему.
    public bool Free()
    {
        if (!Dirty) { _fields = []; return true; }
        Say("Сначала сохрани или отмени правку"); return false;
    }

    public void Saved() => _fields = [];
    public void Say(string text) { if (_note is null) return; _note.Text = text; _note.Visibility = Visibility.Visible; }

    void Edit(Brush line)
    {
        var e = _entry!; _body.Children.Clear(); _warned = false; _fields = [];
        string[] names = e.Fields!.Count == 3 ? ["Название", "Для чего", "Ссылка"] : ["Текст, как он записан в файле"];
        for (int i = 0; i < names.Length; i++)
        {
            _body.Children.Add(new TextBlock { Text = names[i], Foreground = Soft, FontSize = 12, Margin = new(0, 4, 0, 3) });
            var f = Field(line, names.Length == 1); f.Text = e.Fields[i]; f.TextChanged += (_, _) => _warned = false; f.MaxHeight = 320;
            _fields.Add(f); _body.Children.Add(f);
        }
        // Тему хранит виджет, в файл она не пишется. Новая появится на фигуре сама.
        _body.Children.Add(new TextBlock { Text = "Тема на фигуре: выбери или впиши новую", Foreground = Soft, FontSize = 12, Margin = new(0, 8, 0, 3) });
        _topic = Field(line, false); _topic.MaxLength = 40; _topic.Text = _was == Entry.NoTopic ? "" : _was; _topic.TextChanged += (_, _) => _warned = false; _body.Children.Add(_topic);
        var chips = new WrapPanel { Margin = new(0, 7, 0, 0) };
        foreach (var name in _known) { var chip = Button(name, Soft, "Поставить эту тему"); chip.FontSize = 12; chip.Margin = new(0, 0, 6, 6); chip.Click += (_, _) => _topic.Text = name; chips.Children.Add(chip); }
        _body.Children.Add(chips);
        _body.Children.Add(_note = new TextBlock { Foreground = Warn, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0), Visibility = Visibility.Collapsed });
        var row = new WrapPanel { Margin = new(0, 12, 0, 0) };
        var save = Button("Сохранить", line, "Ctrl+Enter"); save.Click += (_, _) => Send(); row.Children.Add(save);
        var no = Button("Отмена", line, "Esc"); no.Click += (_, _) => { _fields = []; _again!(); Settled?.Invoke(); }; row.Children.Add(no);
        _body.Children.Add(row);
        _fields[0].Focus(); _fields[0].CaretIndex = _fields[0].Text.Length;
    }

    public void Fill(Entry e, Color accent, string topic, DateOnly today, DateOnly? seen, IReadOnlyList<string>? topics)
    {
        _was = topic; _known = topics ?? []; bool canWrite = topics != null; _entry = e; _fields = []; _again = () => Fill(e, accent, topic, today, seen, topics);
        var line = new SolidColorBrush(accent); _frame.BorderBrush = line; _body.Children.Clear();
        var head = new DockPanel();
        var back = Button("←", line, "Назад (Esc)"); back.Click += (_, _) => Back_?.Invoke(); DockPanel.SetDock(back, Dock.Right); back.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(back);
        head.Children.Add(new TextBlock { Text = Short(e.Title), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Ink, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 12, 0) });
        _body.Children.Add(head);
        _body.Children.Add(new TextBlock { Text = e.Skill is null ? $"{topic} · {When(e.Date, seen, today)}" : $"{topic} · {Path.GetFileName(Path.GetDirectoryName(e.File))}", Foreground = line, FontSize = 13, Margin = new(0, 4, 0, 10) });
        if (e.Skill is { } s)
        {
            Part("Зачем", s.Purpose); Part("Когда включается", s.When);
            Part("Разделы инструкции", string.Join('\n', s.Steps.Select(x => "• " + x))); Part("Файлы", string.Join('\n', s.Files));
        }
        else if (e.Text.Length > 0 && (e.Text != e.Title || Short(e.Title) != e.Title)) _body.Children.Add(Words(e.Text));
        var row = new WrapPanel { Margin = new(0, 14, 0, 0) };
        var open = Button("Открыть файл", line, e.File); open.Click += (_, _) => Opener.File(e.File, Say); row.Children.Add(open);
        if (e.Link != "") { var link = Button("Открыть ссылку", line, e.Link); link.Click += (_, _) => Opener.Link(e.Link, Say); row.Children.Add(link); }
        if (canWrite && e.Fields != null)
        {
            if (e.Section == "plans") { var done = Button("Готово ✓", line, "Поставить галочку в файле и убрать с фигуры"); done.Click += (_, _) => Done?.Invoke(e); row.Children.Insert(0, done); }
            var edit = Button("Изменить", line, "Поправить текст в файле"); edit.Click += (_, _) => Edit(line); row.Children.Add(edit);
            var drop = Button("Удалить", line, "Убрать запись из файла. Можно отменить"); drop.Click += (_, _) => Delete?.Invoke(e); row.Children.Add(drop);
        }
        foreach (FrameworkElement b in row.Children) b.Margin = new(0, 0, 8, 8);
        _body.Children.Add(row);
        _body.Children.Add(_note = new TextBlock { Foreground = Warn, FontSize = 13, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed });
    }

    static string When(DateOnly? date, DateOnly? seen, DateOnly today)
    {
        var day = date ?? seen ?? today; int n = today.DayNumber - day.DayNumber;
        var ago = n <= 0 ? "сегодня" : n == 1 ? "вчера" : $"{day:dd.MM.yyyy}, {n} дн. назад";
        return date is null ? "замечено: " + ago : ago;
    }

    /// Заголовок бывает во весь файл, если в нём нет ни точки, ни перевода строки.
    static string Short(string s) => s.Length <= 300 ? s : s[..(char.IsHighSurrogate(s[299]) ? 299 : 300)] + "…";

    void Part(string title, string text)
    {
        if (text == "") return;
        _body.Children.Add(new TextBlock { Text = title, Foreground = Soft, FontSize = 12, Margin = new(0, 6, 0, 2) });
        _body.Children.Add(Words(text));
    }

    // Поле только для чтения: текст можно выделить и скопировать.
    static TextBox Words(string text) => new()
    {
        Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Foreground = Ink, Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), Margin = new(-2, 0, 0, 4),
        SelectionBrush = Brushes.SteelBlue, IsTabStop = false,
    };
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Widget.App.Looks;
using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.Sources;
using Widget.Core.State;
using static Widget.App.Panels.Ui;

namespace Widget.App.Panels;

/// Окно настроек. Вид и поведение меняются сразу, папки – по кнопке: от них зависят пробные копии.
sealed class SettingsWindow : Window
{
    static readonly Brush Line = Solid(80, 140, 200), On = Solid(90, 190, 240);
    readonly StackPanel _body = new() { Margin = new(20, 14, 16, 18) };
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Settings _s;
    readonly TextBlock _keyNote = Note(), _folderNote = Note();
    Button _key = null!;
    bool _catching;

    /// Настройку поменяли: применить и сохранить.
    public Action? Changed;
    /// Пока ловим новое сочетание, старое не должно срабатывать.
    public Action<bool>? Catching;
    /// Ставит сочетание. Возвращает, почему не вышло, или null.
    public Func<KeyCombo, string?>? SetKeys;
    public Func<string>? KeysNow;
    /// Папки: планы, хочу, входящие, заметки, потом заголовок таблицы и скиллы.
    public Action<string[], string, List<SkillPlace>>? Folders;

    /// Куда записывать. Сменить режим может не выйти, если открыта недописанная правка.
    public Action<WriteMode>? Mode;
    /// Поменяли то, что нужно при записи: перечитать файлы.
    public Action? Reopen;
    public Action<string>? Voice, Link;
    const string Models = "https://huggingface.co/ggerganov/whisper.cpp/tree/main";

    public SettingsWindow(Settings s)
    {
        _s = s; Dress(this, "Виджет ДНК: настройки", 580);
        var title = new DockPanel { Margin = new(20, 14, 14, 0), Background = Brushes.Transparent };
        var close = Ui.Button("✕", Line, "Закрыть (Esc)"); close.Margin = new(0); close.Click += (_, _) => Leave(); DockPanel.SetDock(close, Dock.Right); title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = "Настройки", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center });
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        var all = new DockPanel(); DockPanel.SetDock(title, Dock.Top); all.Children.Add(title);
        // Обычная полоса прокрутки белая и широкая, на тёмном окне режет глаз.
        var bar = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar)); foreach (var (what, value) in new (DependencyProperty, object)[] { (WidthProperty, 8.0), (MinWidthProperty, 8.0), (OpacityProperty, .3) }) bar.Setters.Add(new Setter(what, value));
        _scroll.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), bar); _scroll.Content = _body; all.Children.Add(_scroll);
        Content = new Border { Background = Back, BorderBrush = Line, BorderThickness = new(1.4), CornerRadius = new(14), Child = all };
        PreviewKeyDown += Pressed;
        Deactivated += (_, _) => Stop();
        Closing += (_, e) => { if (IsVisible) { e.Cancel = true; Leave(); } };
    }

    void Leave() { Stop(); Hide(); }

    /// files – сразу показать, где указать свои файлы.
    public void Open(bool files = false) { Build(); Show(); Activate(); if (files) { UpdateLayout(); _scroll.ScrollToEnd(); } }

    void Build()
    {
        _body.Children.Clear(); _keyNote.Visibility = _folderNote.Visibility = Visibility.Collapsed;
        Head("Как выглядит");
        if (LookRegistry.All.Length > 1) Choice("Облик", [.. LookRegistry.All.Select(l => (l.Name, l.Kind))], () => LookRegistry.Find(_s.Look).Kind, v => { _s.Look = v; Dispatcher.BeginInvoke(Build); });
        var look = LookRegistry.Find(_s.Look);
        Choice(look.Kind == LookKind.Dna ? "Из чего сложена" : "Расцветка", look.Skins, () => LookRegistry.Skin(look, _s), v => _s.SetSkin(look.Kind, v));
        Choice("Над фигурой", [("Солнце", StarKind.Sun), ("Чёрная дыра", StarKind.BlackHole)], () => _s.Star, v => _s.Star = v);
        Choice("Размер", [.. new[] { 70, 85, 100, 115, 130, 150 }.Select(p => (p + "%", p))], () => _s.Size, v => _s.Size = v);
        Head("Как ведёт себя");
        Choice("Спокойный режим", [("Выключен", false), ("Включён", true)], () => _s.Calm, v => _s.Calm = v, "Фигура не вращается, оживает только от нажатий");
        Choice("Когда компьютер занят", [("Замедляться", true), ("Не замедляться", false)], () => _s.SlowDown, v => _s.SlowDown = v, "Под монтажом виджет сам движется реже или замирает");
        _key = Ui.Button(KeysNow?.Invoke() ?? "", Line, "Нажми и набери новое сочетание"); _key.Click += (_, _) => { if (_catching) Stop(); else Start(); };
        Row("Записать мысль", _key, "Сочетание поднимает виджет с полем для мысли из любой программы"); _body.Children.Add(_keyNote);
        Names();
        Head("Куда и как записывать");
        Choice("Записывать", [("В мои файлы", WriteMode.Real), ("В пробные копии", WriteMode.Trial), ("Только смотреть", WriteMode.ReadOnly)], () => _s.Mode, v => Mode?.Invoke(v), "Пробные копии лежат в папке виджета, твои файлы при этом не меняются");
        Sign();
        Hear();
        Paths();
    }

    void Head(string text) => _body.Children.Add(new TextBlock { Text = text, Foreground = On, FontSize = 13, Margin = new(0, 14, 0, 4) });
    static TextBlock Note() => new() { Foreground = Warn, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 4), Visibility = Visibility.Collapsed };
    static void Tell(TextBlock t, string? text) { t.Text = text ?? ""; t.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible; }

    void Row(string name, FrameworkElement what, string? tip = null)
    {
        var g = new DockPanel { Margin = new(0, 4, 0, 4), ToolTip = tip, Background = Brushes.Transparent };
        var t = new TextBlock { Text = name, Foreground = Ink, Width = 168, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(t, Dock.Left); g.Children.Add(t); what.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(what); _body.Children.Add(g);
    }

    void Choice<T>(string name, (string Text, T Value)[] options, Func<T> now, Action<T> set, string? tip = null) where T : notnull
    {
        var row = new WrapPanel(); var all = new List<(Button B, T V)>();
        void Mark() { foreach (var (b, v) in all) { bool on = v.Equals(now()); b.BorderBrush = on ? On : Solid(45, 62, 86); b.Foreground = on ? Ink : Soft; } }
        foreach (var (text, value) in options)
        {
            var b = Ui.Button(text, Line, tip ?? ""); if (tip is null) b.ToolTip = null; b.Margin = new(0, 2, 6, 2);
            b.Click += (_, _) => { if (value.Equals(now())) return; set(value); Mark(); Changed?.Invoke(); };
            all.Add((b, value)); row.Children.Add(b);
        }
        Mark(); Row(name, row, tip);
    }

    void Start() { _catching = true; Catching?.Invoke(true); _key.Content = "Нажми новое сочетание…"; Tell(_keyNote, "Esc – оставить прежнее"); }
    void Stop(string? say = null) { if (!_catching) return; _catching = false; Catching?.Invoke(false); _key.Content = KeysNow?.Invoke() ?? ""; Tell(_keyNote, say); }

    void Pressed(object _, KeyEventArgs e)
    {
        if (!_catching) { if (e.Key == Key.Escape) { e.Handled = true; Leave(); } return; }
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key == Key.Escape) { Stop(); return; }
        var m = Keyboard.Modifiers;
        var combo = new KeyCombo((m.HasFlag(ModifierKeys.Alt) ? 1u : 0) | (m.HasFlag(ModifierKeys.Control) ? 2u : 0) | (m.HasFlag(ModifierKeys.Shift) ? 4u : 0), (uint)KeyInterop.VirtualKeyFromKey(key));
        if (combo.Problem is { } bad) { Tell(_keyNote, bad); return; }
        // Не вышло – ловим дальше: можно сразу нажать другое.
        if (SetKeys?.Invoke(combo) is { } why) { Tell(_keyNote, why); return; }
        Stop();
    }

    /// Свои названия разделов. Применяются, когда ушли из поля или нажали Enter: на каждую букву перерисовывать незачем.
    void Names()
    {
        Head("Как называются разделы");
        foreach (var (id, usual) in Board.Names)
        {
            var box = Text(Board.NameOf(id, _s.Names), Board.MaxName, 220);
            void Take() { var was = Board.NameOf(id, _s.Names); _s.Rename(id, box.Text); box.Text = Board.NameOf(id, _s.Names); if (box.Text != was) Changed?.Invoke(); }
            box.LostKeyboardFocus += (_, _) => Take(); box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Take(); } };
            Row(usual, box, "Меняется только надпись в виджете, файлы и папки остаются прежними. Пустое поле вернёт обычное название");
        }
    }

    void Sign()
    {
        var box = Text(_s.Author, 30, 220);
        void Take() { var was = _s.Author; _s.Author = box.Text; box.Text = _s.Author; if (_s.Author != was) Reopen?.Invoke(); }
        box.LostKeyboardFocus += (_, _) => Take(); box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Take(); } };
        Row("Подпись к плану", box, "Рядом с датой: «(Маша, 2026-12-26)». Пусто – только дата");
    }

    /// Голосовой ввод: нужна модель речи, её скачивают отдельно.
    void Hear()
    {
        Head("Голос");
        var row = new DockPanel(); var pick = Ui.Button("Выбрать…", Line, "Указать скачанный файл модели"); var get = Ui.Button("Где взять", Line, "Откроется страница с моделями Whisper. Подойдёт ggml-large-v3-turbo-q5_0.bin, 574 МБ");
        pick.Margin = get.Margin = new(6, 0, 0, 0); DockPanel.SetDock(pick, Dock.Right); DockPanel.SetDock(get, Dock.Right); row.Children.Add(pick); row.Children.Add(get);
        var path = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; row.Children.Add(path);
        void Draw() { var p = Environment.ExpandEnvironmentVariables(_s.Voice); bool ok = p == "" || File.Exists(p); path.Text = p == "" ? "не указана" : ok ? p : "не найдена: " + p; path.Foreground = ok ? Soft : Warn; path.ToolTip = p; }
        get.Click += (_, _) => Link?.Invoke(Models);
        pick.Click += (_, _) => { var d = new OpenFileDialog { Title = "Модель речи", Filter = "Модель Whisper (*.bin)|*.bin" }; if (d.ShowDialog(this) == true) { Voice?.Invoke(d.FileName); Draw(); } };
        Draw(); Row("Модель речи", row); row.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    static TextBox Text(string text, int most, double width) { var box = Field(Solid(45, 62, 86), false); (box.Text, box.MaxLength, box.Width, box.TextWrapping) = (text, most, width, TextWrapping.NoWrap); box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; return box; }

    void Paths()
    {
        Head("Откуда брать записи");
        string[] now = [_s.Plans, _s.Want, _s.Inbox, _s.Notes]; var skills = _s.Skills.ToList(); Button apply = null!;
        void Touched() { apply.Visibility = Visibility.Visible; if (_s.Mode == WriteMode.Trial && !now.SequenceEqual([_s.Plans, _s.Want, _s.Inbox, _s.Notes])) Tell(_folderNote, "Пробные копии снимутся заново. Твои пробные записи не удалятся, а отложатся в папку рядом."); }
        void Line_(string name, Func<string> get, Action<string> set, bool file, Action? drop = null)
        {
            var row = new DockPanel(); var pick = Ui.Button("Выбрать…", Line, file ? "Указать файл" : "Указать папку"); DockPanel.SetDock(pick, Dock.Right); pick.Margin = new(6, 0, 0, 0);
            if (drop != null) { var no = Ui.Button("Убрать", Line, "Не показывать эту папку. Сама папка останется"); no.Margin = new(6, 0, 0, 0); DockPanel.SetDock(no, Dock.Right); no.Click += (_, _) => drop(); row.Children.Add(no); }
            row.Children.Add(pick);
            var path = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; row.Children.Add(path);
            void Draw()
            {
                var p = Environment.ExpandEnvironmentVariables(get()); bool ok = file ? File.Exists(p) : Directory.Exists(p);
                path.Text = p == "" ? "не указано" : ok ? p : "не найдено: " + p; path.Foreground = ok || p == "" ? Soft : Warn; path.ToolTip = p;
            }
            pick.Click += (_, _) =>
            {
                var p = Environment.ExpandEnvironmentVariables(get()); var near = file ? Path.GetDirectoryName(p) : p; string? got = null;
                if (file) { var d = new OpenFileDialog { Title = name, Filter = "Заметки (*.md)|*.md", InitialDirectory = Directory.Exists(near) ? near : "" }; if (d.ShowDialog(this) == true) got = d.FileName; }
                else { var d = new OpenFolderDialog { Title = name, InitialDirectory = Directory.Exists(near) ? near : "" }; if (d.ShowDialog(this) == true) got = d.FolderName; }
                if (got is null || got == p) return;
                set(got); Draw(); Touched();
            };
            Draw(); Row(name, row); row.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        string[] ids = ["plans", "want", "inbox", "notes"]; var heading = Text(_s.WantHeading, 100, 220);
        for (int i = 0; i < 4; i++)
        {
            int at = i; Line_(Board.Names.First(n => n.Id == ids[at]).Name, () => now[at], v => now[at] = v, i < 2);
            if (ids[i] == "want") Row("Заголовок таблицы", heading, "Под каким заголовком в этом файле лежит таблица из трёх колонок");
        }
        heading.TextChanged += (_, _) => Touched();
        Head("Откуда брать скиллы");
        int start = _body.Children.Count; int count = 0;
        void Skills()
        {
            // Строки скиллов живут между заголовком и кнопками: при правке списка перерисовываем только их.
            _body.Children.RemoveRange(start, count); var tail = _body.Children.Cast<UIElement>().Skip(start).ToList(); _body.Children.RemoveRange(start, tail.Count);
            for (int i = 0; i < skills.Count; i++) { int at = i; Line_(skills[i].Name, () => skills[at].Path, v => skills[at] = skills[at] with { Path = v }, false, () => { skills.RemoveAt(at); Skills(); Touched(); }); }
            count = _body.Children.Count - start; foreach (var t in tail) _body.Children.Add(t);
        }
        Skills();
        var row2 = new WrapPanel { Margin = new(0, 8, 0, 0) };
        var add = Ui.Button("Добавить папку скиллов…", Line, "Например, папка .claude\\skills другого проекта");
        add.Click += (_, _) =>
        {
            var d = new OpenFolderDialog { Title = "Папка со скиллами" }; if (d.ShowDialog(this) != true || skills.Any(s => s.Path.Equals(d.FolderName, StringComparison.OrdinalIgnoreCase))) return;
            skills.Add(new(PlaceName(d.FolderName, skills), d.FolderName)); Skills(); Touched();
        };
        apply = Ui.Button("Применить папки", On, "Перечитать записи из выбранных мест"); apply.Visibility = Visibility.Collapsed;
        apply.Click += (_, _) => { apply.Visibility = Visibility.Collapsed; Tell(_folderNote, null); Folders?.Invoke(now, heading.Text, skills); };
        row2.Children.Add(add); row2.Children.Add(apply); _body.Children.Add(_folderNote); _body.Children.Add(row2);
    }

    /// Имя места – папка проекта: для «…\Видео\.claude\skills» это «Видео».
    static string PlaceName(string path, List<SkillPlace> known)
    {
        var name = path.Split('\\', '/').LastOrDefault(p => p != "" && !p.StartsWith('.') && !p.Equals("skills", StringComparison.OrdinalIgnoreCase)) ?? "Скиллы";
        var free = name; for (int i = 2; known.Any(k => k.Name == free); i++) free = $"{name} {i}";
        return free;
    }
}

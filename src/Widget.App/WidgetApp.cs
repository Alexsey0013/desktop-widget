using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Widget.App.Desktop;
using Widget.App.Graphics;
using Widget.App.Looks;
using Widget.App.Panels;
using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.Sources;
using Widget.Core.State;
using Widget.Core.Writing;

namespace Widget.App;

/// Связывает файлы, фигуру и окна. Пишет только через NoteWriter, а куда – решает режим.
sealed class WidgetApp
{
    const double Nap = .32;             // во сколько раз спящая фигура меньше
    readonly Application _app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
    readonly WidgetWindow _window;
    readonly CardWindow _card = new();
    readonly CaptureWindow _capture;
    readonly ToastWindow _toast = new();
    readonly IconWindow _icon = new();
    readonly SettingsWindow _options;
    readonly ListWindow _list = new();
    readonly TrayIcon _tray = new();
    readonly Settings _settings;
    /// Всё, что касается файлов, делает один поток: чтение и запись не перебивают друг друга.
    readonly System.Collections.Concurrent.BlockingCollection<Action> _jobs = [];
    IReadOnlyList<ISource> _sources = [];
    SourceWatcher? _watcher;
    NoteWriter? _writer;
    volatile NotePaths? _paths;
    bool _writing;
    readonly TopicStore _store;
    readonly LoadGovernor _governor = new();
    readonly Rest _rest;
    readonly SystemLoad _load = new();
    readonly ProbeLog? _log;
    readonly TextFactory _text = new();
    /// Облик и его расстановка меняются только вместе: поток рисования берёт их одной ссылкой.
    sealed record Shape(LookInfo Info, ILook Layout);
    volatile Shape _shape;
    ILook _layout => _shape.Layout;
    LookSize Sizes => _shape.Layout.Size;
    readonly string _data;
    readonly bool _software;
    readonly double _loseAt; readonly double? _size;
    readonly bool _slowdown;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly AutoResetEvent _wake = new(false);
    readonly Lock _gate = new();
    readonly System.Collections.Concurrent.ConcurrentQueue<(float Steps, bool Entries)> _wheel = [];
    (int W, int H, float Scale) _wanted;
    LookInput _input = new(Board.Empty, Navigation.Closed, null, new(800, 800, 660));
    Dictionary<string, Entry> _entries = [];
    volatile IReadOnlyList<Hit> _hits = [];
    volatile bool _stop, _reborn, _covered, _locked, _dirty = true;
    double _scale = 1;
    float _cardAt;
    string _region = "", _shown = "";
    string? _keys, _openAt;
    readonly string? _test;
    readonly DailySnapshot _daily;
    nint _before;

    public WidgetApp(string[] args, string data, Func<string, string?> arg)
    {
        _data = data;
        if (args.Contains("--probe")) _log = new(Path.Combine(data, "probe.csv"));
        _software = args.Contains("--software");
        _slowdown = !args.Contains("--no-slowdown");
        _loseAt = double.Parse(arg("lose-at") ?? "-1");
        _rest = new(double.TryParse(arg("rest"), out var quiet) ? quiet : _slowdown ? Rest.Usual : double.PositiveInfinity);   // rest – через сколько секунд покой, для проверок
        _size = double.TryParse(arg("size"), out var z) ? z / 100 : null;
        _store = TopicStore.Load(data);
        _settings = JsonStore.Load<Settings>(Path.Combine(data, "settings.json"));
        _settings.Guard(_test = arg("data") is null ? null : data);
        _daily = new(_settings.Snapshot, _settings.SnapshotHour, Path.Combine(data, "snapshot.json"));
        _shape = NewShape(); Palette.Use(LookRegistry.Skin(_shape.Info, _settings)); _governor.Enabled = _slowdown && _settings.SlowDown;
        _input = _input with { Star = _settings.Star, Asleep = _settings.Asleep, Board = _input.Board.Named(_settings.Names) };
        _options = new(_settings) { Changed = Restyle, KeysNow = () => _keys ?? "все заняты", SetKeys = NewKeys, Folders = NewFolders, Mode = m => { if (_settings.Mode != m && _card.Free()) SetMode(m); }, Reopen = () => { Keep(); _jobs.Add(OpenFiles); }, Voice = v => { _settings.Voice = v; _capture!.Voice = v; Keep(); }, Link = x => Opener.Link(x, t => Tell(t)), Catching = on => { if (on) Native.UnregisterHotKey(_window!.Handle, 1); else Keys(); } };
        _capture = new(arg("say")) { Voice = Environment.ExpandEnvironmentVariables(_settings.Voice) };   // say – звук из файла, для проверок
        _window = new(Fit(Placement.Load(PlaceFile)), arg("owner") is { } fake ? nint.Parse(fake) : Native.DesktopHost());
        _window.Loose = _settings.Asleep;
        _openAt = arg("open");      // для проверок: раздел|направление|номер записи
        if (args.Contains("--raised")) _window.Raise();
        if (double.TryParse(arg("seconds"), out var s)) After(s, _app.Shutdown);
        if (int.TryParse(arg("switch"), out var times)) Flip(times);   // для проверок: столько раз сменить облик
    }

    /// Меняет облик по кругу так же, как окно настроек.
    void Flip(int left)
    {
        if (left <= 0) return;
        After(.35, () => { var all = LookRegistry.All; _settings.Look = all[(Array.IndexOf(all, _shape.Info) + 1) % all.Length].Kind; Restyle(); Flip(left - 1); });
    }

    static void After(double seconds, Action act)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += (_, _) => { t.Stop(); act(); };
        t.Start();
    }

    /// Спит ли фигура сейчас. В настройках – чего хотел человек: на время записи мысли она просыпается сама.
    bool _asleep => _settings.Asleep && !_visit;
    bool _visit;
    string SleepFile => Path.Combine(_data, "place-asleep.json");
    /// Спящую фигуру можно поставить отдельно, например в угол. Пока не двигали, она спит там же, где стояла.
    string PlaceFile => _asleep && File.Exists(SleepFile) ? SleepFile : Path.Combine(_data, "place.json");

    /// Снимок настроек делаем сразу: пока его пишет поток файлов, их могут снова поменять.
    void Keep()
    {
        var text = JsonStore.Pack(_settings);
        _jobs.Add(() =>
        {
            try { JsonStore.Put(Path.Combine(_data, "settings.json"), text); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_data, "settings.json", e.Message); _app.Dispatcher.BeginInvoke(() => Tell("Настройки не сохранились: " + (e is UnauthorizedAccessException ? "файл занят или закрыт для записи" : e.Message))); }
        });
    }

    string DraftFile => Path.Combine(_data, "draft.txt");
    string _drafted = "";
    /// Недописанная мысль сохраняется на ходу, а не только при выходе: сбой или отключение света её не унесут.
    void KeepDraft()
    {
        var text = _capture.Thought; if (text == _drafted) return;
        _drafted = text; _jobs.Add(() => PutDraft(text));
    }

    void PutDraft(string text)
    {
        try { if (text != "") File.WriteAllText(DraftFile, text); else File.Delete(DraftFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_data, "черновик", e.Message); }
    }

    int _faults; long _faultAt;
    /// Ошибка в одном нажатии не должна закрывать весь виджет. Если они сыплются подряд, всё-таки выходим.
    void Fault(Exception e)
    {
        ErrorLog.Write(_data, "окно", e.ToString());
        if (Environment.TickCount64 - _faultAt > 60000) (_faults, _faultAt) = (0, Environment.TickCount64);
        if (++_faults > 20) _app.Shutdown();
    }

    void Sleep(bool on)
    {
        if (on && !_card.Free()) return;
        _visit = false; _settings.Asleep = on; Keep(); Settle();
    }

    /// Окно по размеру спящей или живой фигуры.
    void Settle()
    {
        if (_asleep) { _capture.Hide(); _icon.Hide(); Change(i => i with { Nav = Navigation.Closed, Hover = null }); ShowCard(); }
        _window.Loose = _asleep; Replace(); Near(_toast);
    }

    /// Выводит виджет наверх, спящий – будит.
    void ShowUp() { if (_asleep) Sleep(false); _before = 0; _window.Raise(); _window.Focus(); }

    /// Настройку вида или поведения поменяли в окне.
    Shape NewShape() { var info = LookRegistry.Find(_settings.Look); return new(info, info.Layout(_text.Measure)); }

    void Restyle()
    {
        if (LookRegistry.Find(_settings.Look) != _shape.Info) { _shape = NewShape(); _hits = []; }
        Palette.Use(LookRegistry.Skin(_shape.Info, _settings)); _governor.Enabled = _slowdown && _settings.SlowDown;
        Change(i => i with { Star = _settings.Star, Board = i.Board.Named(_settings.Names) }); Replace(); Near(_capture); Keep(); Refill();
        if (_list.IsVisible) _list.Fill(_input.Board);
    }

    /// Окно шире фигуры: подписи выходят в стороны, а прозрачное пропускает клики.
    Native.Rect Fit(Placement p)
    {
        var (f, scale, work) = p.Resolve(Sizes.FigureWidth, Sizes.MinHeight + Sizes.NoteHeight, Sizes.MaxHeight + Sizes.NoteHeight, (_size ?? _settings.Size / 100.0) * (_asleep ? Nap : 1));
        double middle = (f.Left + f.Right) / 2.0;
        int half = (int)((_asleep ? Sizes.FigureWidth / 2 : Sizes.HalfWidth) * scale), left = (int)middle - half;
        _scale = scale;
        lock (_gate)
        {
            _wanted = (half * 2, f.Height, (float)scale);
            _input = _input with { Asleep = _asleep, Space = new((float)((middle - work.Left) / scale), (float)((work.Right - middle) / scale), (float)(f.Height / scale) - Sizes.NoteHeight) };
        }
        _dirty = true; _wake.Set();
        return new() { Left = left, Top = f.Top, Right = left + half * 2, Bottom = f.Bottom };
    }

    Native.Rect Figure()
    {
        var b = _window.Bounds; int half = (int)(Sizes.FigureWidth * _scale / 2), mid = (b.Left + b.Right) / 2;
        return new() { Left = mid - half, Top = b.Top, Right = mid + half, Bottom = b.Bottom };
    }

    void Replace() { _window.Place(Fit(Placement.Load(PlaceFile))); _region = ""; _cut = null; PlaceCard(); }

    /// Виджетом пользуются. Из покоя выходим сразу, не дожидаясь следующего редкого кадра.
    void Touched()
    {
        double now = _clock.Elapsed.TotalSeconds; bool was = _rest.Now(now);
        _rest.Touch(now); if (was) _wake.Set();
    }

    void Change(Func<LookInput, LookInput> f)
    {
        lock (_gate) _input = f(_input);
        _wake.Set();
    }

    void Go(Navigation n)
    {
        if (n == _input.Nav || !_card.Free()) return;
        Change(i => i with { Nav = n });
        Aim(); ShowCard();
    }

    void Back()
    {
        if (_input.Nav != Navigation.Closed) Go(_input.Nav.Back(_input.Board));
        else if (_window.Raised) Down();
    }

    void Down()
    {
        _capture.Hide(); Near(_toast); _window.Lower(); _card.Topmost = false; if (_before != 0) Native.SetForegroundWindow(_before); _before = 0;
        // Просыпалась только ради записи.
        if (_visit) { if (_card.Free()) { _visit = false; Settle(); } else Sleep(false); }
    }

    Navigation _navWas = Navigation.Closed; long _clickedAt;

    /// Первое из двух нажатий успело что-то открыть. После переноса виджета возвращаем, как было.
    void Moved()
    {
        Placement.From(Figure()).Save(_asleep ? SleepFile : PlaceFile); Replace(); Near(_capture);
        if (_asleep) return;
        if (Environment.TickCount64 - _clickedAt < 60000 && _card.Free()) { Change(i => i with { Nav = _navWas.Fit(i.Board) }); Aim(); ShowCard(); }
    }

    void Click(int x, int y)
    {
        if (_asleep) { Sleep(false); return; }
        _navWas = _input.Nav; _clickedAt = Environment.TickCount64;
        var h = _layout.HitAt(_hits, (float)(x / _scale), (float)(y / _scale)); var n = _input.Nav;
        if (h?.Kind == HitKind.Topic && _capture.Ready) { Send(h.Section!, h.Topic!); return; }
        // С набранной мыслью кольцо кладёт её в общий список раздела, а не раскрывается. В тему – нажатием на саму тему.
        if (h?.Kind == HitKind.Section && _capture.Ready) { Send(h.Section!, null); return; }
        switch (h?.Kind)
        {
            // Чем поле открыли, тем же вторым нажатием и закрываем. Набранное остаётся в черновике.
            case HitKind.Gear: Options(); break;
            case HitKind.List: AsList(); break;
            case HitKind.Sun: if (_capture.IsVisible && _naming is null) Down(); else Capture(); break;
            case HitKind.NewTopic: if (_capture.IsVisible && _naming is { Carried: null } now && now.Section == h.Section) Down(); else Capture((h.Section!, null)); break;
            case HitKind.Section:
                bool same = n.Section == h.Section && n.Topic is null && Empty(h.Section);
                Go(n.ToSection(_input.Board, h.Section!));
                // В пустом разделе смотреть нечего – сразу предлагаем записать первое.
                if (CanWrite && _input.Nav.Section == h.Section && Empty(h.Section)) Capture();
                else if (same && _capture.IsVisible) Down();
                break;
            case HitKind.Topic:
                Go(n.ToTopic(h.Section!, h.Topic!));
                // Пустая тема – как пустой раздел: сразу предлагаем первую запись.
                if (h.Section != "skills" && _input.Board.Sections.First(s => s.Id == h.Section).Topics.Any(t => t.Name == h.Topic && t.Items.Count == 0))
                    if (_input.Nav.Topic == h.Topic) { if (CanWrite && n.Topic != h.Topic) Capture(); } else if (_capture.IsVisible) Down();
                break;
            case HitKind.Entry: Go(n.Entry == h.Entry ? n.Back(_input.Board) : n.ToEntry(h.Entry!)); break;
            // Окно нажатий чуть шире подписей: щелчок по самому краю ничего не закрывает.
            case HitKind.Body when n != Navigation.Closed: Back(); break;
        }
    }

    (float X, float Y) Point(int x, int y) => ((float)(x / _scale), (float)(y / _scale));
    Entry? _carried;

    /// Тащить можно запись, которую разрешено менять. У скилла тема – это его папка, её виджет не трогает.
    bool Take(int x, int y)
    {
        var (fx, fy) = Point(x, y); _carried = null;
        if (CanWrite && !_card.Editing && _layout.HitAt(_hits, fx, fy) is { Kind: HitKind.Entry, Section: not "skills" } h) _carried = _entries.GetValueOrDefault(h.Entry!);
        return _carried != null;
    }

    /// Где мышь с записью, что было открыто до переноса и сколько она стоит над чужим кольцом.
    (float X, float Y) _hand; Navigation _home = Navigation.Closed; (string? Section, long Since) _wait;
    const int OpenAfter = 600;

    void Dragged(int x, int y)
    {
        if (_carried is null) return;
        if (_input.Drag is null) { _home = _input.Nav; _wait = default; }
        _hand = Point(x, y); Carry();
    }

    /// Ведёт запись за мышью. Вызывается и без движения мыши: кольцо под ней раскрывается, и фигура едет.
    void Carry()
    {
        if (_carried is not { } e) return;
        var over = Over(e);
        var strange = over is { Kind: HitKind.Section } && over.Section != _input.Nav.Section ? over.Section : null;
        if (strange != _wait.Section) _wait = (strange, Environment.TickCount64);
        else if (strange != null && Environment.TickCount64 - _wait.Since > OpenAfter) { _wait = default; Change(i => i with { Nav = new(strange) }); ShowCard(); }
        var color = _input.Board.Sections.First(s => s.Id == e.Section).Topics.FirstOrDefault(t => t.Items.Any(i => i.Id == e.Id))?.Color ?? 2;
        if (_input.Drag is { } d && d.X == _hand.X && d.Y == _hand.Y && Same(_input.Hover, over)) return;
        Change(i => i with { Hover = over, Drag = new(e.Id, e.Title, color, _hand.X, _hand.Y) });
    }

    static bool Same(Hit? a, Hit? b) => a?.Kind == b?.Kind && a?.Section == b?.Section && a?.Topic == b?.Topic && a?.Entry == b?.Entry;

    /// Куда упадёт запись: тема открытого раздела или любое кольцо, кроме скиллов.
    Hit? Over(Entry e) => _layout.DropPlace(_hits, _hand.X, _hand.Y, _input.Nav.Section ?? e.Section) is { Section: not "skills" } h ? h : null;

    void Dropped((int X, int Y)? at)
    {
        var e = _carried; bool led = _input.Drag != null;
        if (at is { } p) _hand = Point(p.X, p.Y);
        var over = e is null || at is null ? null : Over(e);
        _carried = null; Change(i => i with { Hover = null, Drag = null });
        if (e is null) return;
        if (over is null)
        {
            // Передумали – открыто снова то, что было.
            if (led && _input.Nav != _home) Go(_home);
            if (at != null) Tell("Запись осталась на месте: под мышью не было темы или раздела");
            return;
        }
        if (over.Kind == HitKind.NewTopic) { Capture((over.Section!, e)); return; }
        Shift(e, over.Section!, over.Topic);
    }

    /// Кладёт запись в тему этого или другого раздела. Без темы – в общий список, а в чужом разделе сначала ищем тему с тем же именем.
    void Shift(Entry e, string section, string? topic)
    {
        if (section == e.Section) { MoveTopic(e, topic ?? Entry.NoTopic); return; }
        var was = _store.TopicOf(e);
        topic ??= _input.Board.Sections.First(s => s.Id == section).Topics.Any(t => t.Name == was) ? was : Entry.NoTopic;
        Write(w => w.Move(e, section, DateTime.Now), topic, (s, _) =>
        {
            if (_input.Nav.Section != section) Go(new(section));
            Tell($"Перенесено: {NameOf(section)}{(topic == Entry.NoTopic ? "" : " → " + topic)}{Copies}", () => Undo(s));
        }, why => Tell($"Не перенесено: {why}"));
    }

    void MoveTopic(Entry e, string topic)
    {
        var was = _store.TopicOf(e);
        if (topic == was) { Tell($"Запись уже в теме «{topic}»"); return; }
        SetTopic(e, topic, () => Tell($"Перенесено в тему «{topic}»", () => SetTopic(e, was, () => Tell("Тема возвращена"))));
    }

    bool CanWrite => _paths is { CanWrite: true };
    string Copies => _paths is { Copied: not null } ? ", в копию" : "";

    /// Enter кладёт в открытый раздел и направление, а если всё закрыто или открыты скиллы – во «Входящие».
    (string Section, string? Topic) Target => _input.Nav.Section is { } s && s != "skills" ? (s, _input.Nav.Topic) : ("inbox", null);
    /// Где создаётся тема и какую запись на неё бросили.
    (string Section, Entry? Carried)? _naming;

    void Aim()
    {
        if (_naming is { } n) { _capture.Aim(n.Carried is { } e ? $"Новая тема для «{e.Title}»" : $"Новая тема: {NameOf(n.Section)}"); return; }
        var (s, t) = Target; _capture.Aim("Запись в: " + NameOf(s) + (t is null ? "" : " → " + t));
    }

    void Enter()
    {
        if (_naming is not { } n) { var (s, t) = Target; Send(s, t); return; }
        // Такая тема уже есть, только буквы другого размера, – вторую не заводим.
        var name = _capture.NewTopic;
        name = _input.Board.Sections.OrderBy(s => s.Id != n.Section).Where(s => s.Id != "skills").SelectMany(s => s.Topics)
            .FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? name;
        // У готовой темы значок меняем, только если его выбрали рукой.
        var icon = _capture.Sign; if (_capture.Chosen || _store.IconOf(name) is null) _jobs.Add(() => _store.SetIcon(name, icon));
        if (n.Carried is { } e) { Down(); Shift(e, n.Section, name); } else if (_capture.Thought != "") Send(n.Section, name); else NewEmpty(n.Section, name);
    }

    void NewEmpty(string section, string name)
    {
        if (_input.Board.Sections.First(s => s.Id == section).Topics.Any(t => t.Name == name)) { _capture.Say($"Тема «{name}» здесь уже есть."); return; }
        Down(); Rework(() => _store.AddEmpty(section, name), () => Tell($"Создана тема «{name}»", () => DropEmpty(section, name)));
    }

    void DropEmpty(string section, string name) => Rework(() => _store.DropEmpty(section, name), () => Tell($"Пустая тема «{name}» убрана"));

    /// Меняет темы в потоке файлов и собирает фигуру заново.
    void Rework(Action act, Action done) => _jobs.Add(() => { act(); _watcher!.Touch(); _app.Dispatcher.BeginInvoke(done); });
    bool Empty(string? section) => section != "skills" && _input.Board.Sections.FirstOrDefault(s => s.Id == section) is { Topics.Count: 0, Error: null };

    /// Поднимает виджет с полем для мысли. В режиме просмотра – просто поднимает.
    void Capture((string Section, Entry? Carried)? naming = null)
    {
        if (!_window.Raised) { _before = Native.GetForegroundWindow(); _window.Raise(); if (_card.IsVisible) _card.Topmost = true; }
        if (_asleep) { _visit = true; Settle(); }
        if (!CanWrite) { _window.Focus(); return; }
        _naming = naming; Aim();
        if (naming is { } n) { var used = _input.Board.Sections.First(s => s.Id == n.Section).Topics.Select(t => t.Icon).ToHashSet(); _capture.Suggest = x => _store.IconOf(x) ?? TopicIcons.Pick(x, used); }
        _capture.Topmost = true; _capture.Open(_paths!.Copied != null, naming != null, naming?.Carried != null); Near(_capture); Near(_toast);
    }

    /// Ставит окошко под фигурой, а если там нет места – над ней. Сообщение не прячется за полем для мысли.
    void Near(Window w)
    {
        if (!w.IsVisible) return;
        w.UpdateLayout();
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle; var f = Figure(); var work = Placement.WorkOf(f);
        Native.GetWindowRect(h, out var r);
        if (w == _toast && _capture.IsVisible)
        {
            Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(_capture).Handle, out var c);
            // Под полем, а если оно стоит у самого низа – над фигурой и полем.
            f.Bottom = Math.Max(f.Bottom, c.Bottom); f.Top = Math.Min(f.Top, c.Top);
        }
        int left = Math.Clamp((f.Left + f.Right - r.Width) / 2, work.Left, Math.Max(work.Left, work.Right - r.Width));
        int top = f.Bottom + 6 + r.Height <= work.Bottom ? f.Bottom + 6 : f.Top - 6 - r.Height >= work.Top ? f.Top - 6 - r.Height : work.Bottom - r.Height;
        Native.SetWindowPos(h, 0, left, top, 0, 0, Native.SwpNoSize | Native.SwpNoActivate | 4);
    }

    void Tell(string text, Action? undo = null) { _toast.Say(text, undo); Near(_toast); }

    string NameOf(string section) => Board.NameOf(section, _settings.Names);

    /// Пишет в потоке файлов. topic – тема новой или поправленной записи, done получает и её номер.
    void Write(Func<NoteWriter, Saved> act, string? topic, Action<Saved, string?> done, Action<string> fail, bool rise = false)
    {
        if (_writing) return;
        _writing = true;
        void Back(Action a) => _app.Dispatcher.BeginInvoke(() => { _writing = false; a(); });
        _jobs.Add(() =>
        {
            try
            {
                var s = act(_writer ?? throw new WriteRefused("сейчас режим просмотра"));
                var mine = s.Raw == "" ? null : _sources.First(x => x.Id == s.Section).Read().Entries.LastOrDefault(e => e.Raw == s.Raw && e.File == s.File);
                if (mine != null && topic != null && s.Note is null) { _store.SetTopic(mine, topic); if (rise) _store.Rise(s.Section, topic); }
                Back(() => done(s, mine?.Id));
            }
            catch (WriteRefused e) { Back(() => fail(e.Message)); }
            catch (Exception e) { ErrorLog.Write(_data, "запись", e.GetType().Name); Back(() => fail("неожиданная ошибка, смотри errors.log")); }
        });
    }

    void Send(string section, string? topic)
    {
        var thought = _capture.Thought;
        if (_writing || thought == "") return;
        if (section == "skills") { _capture.Say($"«{NameOf(section)}» виджет только показывает. Нажми другой раздел или Enter."); return; }
        _capture.Busy = true;
        Write(w => w.Add(thought, section, DateTime.Now), topic, (s, _) =>
        {
            _capture.Thought = ""; _capture.Busy = false;
            Down();
            Tell(s.Note is null ? $"Записано: {NameOf(s.Section)}{(topic is null ? "" : " → " + topic)}{Copies}" : $"Записано в «{NameOf("inbox")}»{Copies}. В «{NameOf(section)}» не вышло: {s.Note}", () => Undo(s, thought));
        }, why => { _capture.Busy = false; _capture.Say($"Не записано: {why}. Текст остался здесь."); }, rise: true);
    }

    void Undo(Saved s, string? thought = null, (string Now, string Was)? card = null) => Write(w => { w.Undo(s); return s with { Raw = "" }; }, null, (_, _) =>
    {
        if (card is { } c && _input.Nav.Entry == c.Now && !_card.Editing) Change(i => i with { Nav = i.Nav with { Entry = c.Was } });
        // Отменённая мысль возвращается в поле: вдруг её просто записали не туда.
        if (thought != null && _capture.Thought == "") { _capture.Thought = thought; Tell("Отменено. Текст остался в поле для мысли"); }
        else Tell("Отменено, всё как было");
    }, why => Tell($"Отменить не вышло: {why}"));

    void SetTopic(Entry e, string topic, Action done) => Rework(() => _store.SetTopic(e, topic), done);

    void SaveEdit(Entry e, IReadOnlyList<string> fields, string topic)
    {
        if (_writing) return;
        if (fields.Select(f => f.ReplaceLineEndings("\n")).SequenceEqual(e.Fields!))
        {
            // Текст прежний: файл не трогаем, меняется только место на фигуре.
            _card.Saved();
            if (topic == _store.TopicOf(e)) Refill(); else MoveTopic(e, topic);
            return;
        }
        Write(w => w.Edit(e, fields), topic, (s, id) =>
        {
            _card.Saved();
            if (id != null) Change(i => i with { Nav = i.Nav with { Entry = id } });
            Tell($"Исправлено{Copies}", () => Undo(s, card: id is null ? null : (id, e.Id)));
        }, why => _card.Say($"Не сохранено: {why}"));
    }

    void Remove(Func<NoteWriter, Saved> act, string said) =>
        Write(act, null, (s, _) => Tell(said + Copies, () => Undo(s)), why => _card.Say($"Не вышло: {why}"));

    void Refill() { _shown = ""; ShowCard(); }

    void ShowCard()
    {
        if (_card.IsVisible && _card.Editing) return;
        if (_input.Nav.Entry is not { } id || !_entries.TryGetValue(id, out var e))
        {
            _shown = "";
            if (_card.IsVisible) { _card.Hide(); _window.Focus(); }
            return;
        }
        if (_shown == id && _card.IsVisible) return;
        _shown = id;
        // Нажали в тот миг, когда тема пропала: показывать нечего.
        if (_input.Board.Sections.FirstOrDefault(s => s.Id == _input.Nav.Section)?.Topics.FirstOrDefault(t => t.Name == _input.Nav.Topic) is not { } topic) { _shown = ""; return; }
        var c = Palette.Topic(topic.Color);
        _card.Fill(e, Color.FromRgb((byte)(c.X * 255), (byte)(c.Y * 255), (byte)(c.Z * 255)), topic.Name, DateOnly.FromDateTime(DateTime.Now), _store.FirstSeen(e), CanWrite ? [.. _input.Board.Sections.Where(s => s.Id != "skills").SelectMany(s => s.Topics).Select(t => t.Name).Distinct().Where(t => t != Entry.NoTopic)] : null);
        _card.Topmost = _window.Raised;
        _card.Show(); PlaceCard(); _card.Activate();
    }

    /// Карточка встаёт на место нитки записей и не вылезает за экран.
    void PlaceCard()
    {
        if (!_card.IsVisible) return;
        var h = new System.Windows.Interop.WindowInteropHelper(_card).Handle;
        var (x, side) = _layout.CardPlace; _cardAt = x; var b = _window.Bounds; var work = Placement.WorkOf(Figure());
        _card.MaxHeight = work.Height / (Native.GetDpiForWindow(h) / 96.0) - 24;
        _card.UpdateLayout();
        Native.GetWindowRect(h, out var r);
        int left = b.Left + (int)(x * _scale) - (side < 0 ? r.Width : 0), top = b.Top + Math.Max(0, (b.Height - r.Height) / 2);
        left = Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - r.Width)); top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - r.Height));
        Native.SetWindowPos(h, 0, left, top, 0, 0, Native.SwpNoSize | Native.SwpNoActivate | 4);
    }

    public void Run()
    {
        _app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Fault(e.Exception); };
        _window.Failed = Fault; _window.Clicked = Click; _window.Take = Take; _window.Dragged = Dragged; _window.Dropped = Dropped;
        _window.Escape = Back; _card.Back_ = Back; _card.Settled = Refill;
        _card.Save = SaveEdit; _card.Delete = e => Remove(w => w.Delete(e), "Удалено"); _card.Done = e => Remove(w => w.Done(e), "Готово, пункт закрыт");
        _card.SizeChanged += (_, _) => PlaceCard();
        _capture.IsVisibleChanged += (_, _) => Change(i => i with { Writing = _capture.IsVisible }); _capture.Send = Enter; _capture.Leave = Down; _capture.SizeChanged += (_, _) => { Near(_capture); Near(_toast); };
        try { if (File.Exists(DraftFile)) { _capture.Thought = File.ReadAllText(DraftFile); _drafted = _capture.Thought; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_data, "черновик", e.Message); }
        _window.HotKey = () =>
        {
            if (_window.Raised && (_capture.IsVisible || !CanWrite)) Down(); else Capture();
        };
        _window.Menu = Menu; _tray.Show = ShowUp; _tray.Menu = TrayMenu;
        _list.Pick = n => { if (_asleep) Sleep(false); if (_input.Nav.Entry == n.Entry) Refill(); else Go(n); };
        _window.Wheel = delta =>
        {
            var c = _window.Cursor(); if (c is null) return;
            var h = _layout.HitAt(_hits, (float)(c.Value.X / _scale), (float)(c.Value.Y / _scale));
            _wheel.Enqueue((-delta / 120f * (h?.Kind == HitKind.Entry ? 2 : 1), h?.Kind == HitKind.Entry)); _wake.Set();
        };
        _window.Moved = Moved;
        _window.DisplayChanged = () => _app.Dispatcher.BeginInvoke(Replace);
        Keys();
        SystemEvents.SessionSwitch += OnSession;

        var tick = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
        tick.Tick += (_, _) => tick.Interval = TimeSpan.FromMilliseconds(Track() ? 25 : 100);
        tick.Start();
        var second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        second.Tick += (_, _) => Second();
        second.Start();

        if (_settings.Blank) After(1, Welcome);
        var threads = new[] { Start("Рисование", DrawLoop), Start("Файлы", ReadLoop), Start("Замеры", MeasureLoop, ThreadPriority.BelowNormal) };
        _app.Run();
        _stop = true; _wake.Set(); _jobs.Add(() => { });
        // Начатую запись доводим до конца, недописанную мысль сохраняем до следующего запуска.
        threads[1].Join(5000);
        if (_capture.Thought != _drafted) PutDraft(_capture.Thought);
        threads[0].Join(3000);
        SystemEvents.SessionSwitch -= OnSession;
        Native.UnregisterHotKey(_window.Handle, 1);
        _tray.Dispose(); _window.Dispose(); _load.Dispose();
    }

    // Рисование – с обычным приоритетом: иначе под монтажом виджет не откликается на нажатия.
    Thread Start(string name, Action body, ThreadPriority priority = ThreadPriority.Normal)
    {
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception e) { ErrorLog.Write(_data, name, e.ToString()); _app.Dispatcher.BeginInvoke(_app.Shutdown); }
        }) { IsBackground = true, Name = name, Priority = priority };
        t.Start();
        return t;
    }

    void OnSession(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) _locked = true;
        if (e.Reason == SessionSwitchReason.SessionUnlock) { _locked = false; _wake.Set(); }
    }

    /// Мышь над фигурой и форма окна нажатий. true – мышь рядом, проверять чаще.
    bool Track()
    {
        if (_locked) return false;
        Region();
        // Фигура ещё едет – карточка едет вместе с ней.
        if (_card.IsVisible && Math.Abs(_layout.CardPlace.X - _cardAt) > 1) PlaceCard();
        if (_covered) return false;
        if (_input.Drag != null) { Carry(); return true; }
        var c = _window.Cursor();
        var h = c is { } p ? _layout.HitAt(_hits, (float)(p.X / _scale), (float)(p.Y / _scale)) : null;
        if (h?.Kind == HitKind.Body) h = null;
        var was = _input.Hover;
        if (h?.Kind != was?.Kind || h?.Section != was?.Section || h?.Topic != was?.Topic || h?.Entry != was?.Entry) Change(i => i with { Hover = h });
        if (c != null || h != null) Touched();
        return c != null || h != null;
    }

    IReadOnlyList<Hit>? _cut; double _cutScale;   // по чему уже вырезана форма окна
    void Region()
    {
        var hits = _hits; if (hits.Count == 0 || ReferenceEquals(hits, _cut) && _scale == _cutScale) return;
        (_cut, _cutScale) = (hits, _scale);
        static int Q(float v) => (int)MathF.Round(v / 4) * 4;
        var key = string.Join('|', hits.Select(h => $"{h.Kind}{h.Round}{Q(h.Box.X)},{Q(h.Box.Y)},{Q(h.Box.W)},{Q(h.Box.H)}"));
        if (key == _region) return;
        _region = key;
        var parts = hits.Select(h =>
        {
            int l = (int)(h.Box.X * _scale), t = (int)(h.Box.Y * _scale), r = (int)(h.Box.Right * _scale), b = (int)(h.Box.Bottom * _scale);
            return h.Round ? Native.CreateEllipticRgn(l, t, r, b) : Native.CreateRectRgn(l, t, r, b);
        }).ToArray();
        // Складываем попарно: приклеивать сотни кругов по одному к общей форме в несколько раз дольше.
        for (int step = 1; step < parts.Length; step *= 2)
            for (int i = 0; i + step < parts.Length; i += 2 * step) { Native.CombineRgn(parts[i], parts[i], parts[i + step], 2); Native.DeleteObject(parts[i + step]); }
        nint region = parts[0];
        _window.SetTouchRegion(region);
    }

    void Second()
    {
        KeepDraft();
        if (!_window.Alive)
        {
            // Проводник перезапустился, прежнего рабочего стола нет. Ждём новый и создаём окна снова.
            var desk = Native.DesktopHost();
            if (desk == 0) return;
            _window.Create(desk);
            _reborn = true;
            Keys(); Replace();
        }
        if (_window.Raised)
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            if (pid != Environment.ProcessId && pid != 0) { _before = 0; Down(); }
        }
        // Видно ли то, что нарисовано: закрытую фигуру или всё, на что можно нажать.
        var hits = _hits; var o = _window.Bounds; var seen = Figure();
        if (hits.Count > 0)
            seen = new()
            {
                Left = o.Left + (int)(hits.Min(h => h.Box.X) * _scale), Top = o.Top,
                Right = o.Left + (int)(hits.Max(h => h.Box.Right) * _scale), Bottom = o.Bottom,
            };
        var covered = Desktop.Visibility.IsCovered(_window.Handle, Placement.Clip(seen));
        if (_covered && !covered) { _covered = false; _wake.Set(); }
        _covered = covered;
    }

    void Keys()
    {
        // Своё сочетание, а пока его нет – первое свободное из обычных.
        var own = KeyCombo.Parse(_settings.Keys);
        _keys = (own is null ? KeyCombo.Usual : KeyCombo.Usual.Prepend(own)).FirstOrDefault(Grab)?.ToString();
        if (own != null && _keys != own.ToString()) _app.Dispatcher.BeginInvoke(() => Tell($"Сочетание {own} занято другой программой. {(_keys is null ? "Выбери другое в настройках" : "Пока работает " + _keys)}"));
    }

    bool Grab(KeyCombo k) => Native.RegisterHotKey(_window.Handle, 1, k.Mod | 0x4000, k.Key);

    /// Новое сочетание из настроек. Сохраняется, только если Windows его отдала.
    string? NewKeys(KeyCombo k)
    {
        Native.UnregisterHotKey(_window.Handle, 1);
        if (!Grab(k)) return $"{k} занято другой программой. Нажми другое";
        Native.UnregisterHotKey(_window.Handle, 1);
        _settings.Keys = k.ToString(); Keep(); return null;
    }

    void NewFolders(string[] notes, string heading, List<SkillPlace> skills)
    {
        if (!_card.Free()) return;
        bool moved = !notes.SequenceEqual([_settings.Plans, _settings.Want, _settings.Inbox, _settings.Notes]);
        _jobs.Add(() =>
        {
            try
            {
                if (moved) Sandbox.PutAside(Settings.SandboxDir(_data), DateTime.Now);
                (_settings.Plans, _settings.Want, _settings.Inbox, _settings.Notes) = (notes[0], notes[1], notes[2], notes[3]); _settings.Skills = skills; _settings.WantHeading = heading;
                JsonStore.Save(Path.Combine(_data, "settings.json"), _settings); OpenFiles();
                _app.Dispatcher.BeginInvoke(() => Tell("Папки применены"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _app.Dispatcher.BeginInvoke(() => Tell("Папки не поменялись: копии сейчас заняты другой программой")); }
        });
    }

    void Options() => Options(false);
    void Options(bool files) { _options.Topmost = _window.Raised; _options.MaxHeight = Room(); _options.Open(files); Beside(_options); }
    void Welcome()
    {
        var where = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Виджет, пример базы");
        if (_test != null) where = Path.Combine(_test, "Пример базы");     // проверки пишут только в свою папку
        var w = new WelcomeWindow(where) { Own = () => Options(true), Example = () => _jobs.Add(() => MakeExample(where)) };
        w.Show(); Beside(w); w.Activate();
    }

    void MakeExample(string where)
    {
        try
        {
            var at = Example.Create(where, DateOnly.FromDateTime(DateTime.Now)); Example.Use(_settings, at);
            JsonStore.Save(Path.Combine(_data, "settings.json"), _settings); OpenFiles();
            foreach (var s in _sources) Example.Sort(s.Read().Entries, _store);
            _app.Dispatcher.BeginInvoke(() => Tell("Пример создан: " + at));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Write(_data, "пример", e.Message); _app.Dispatcher.BeginInvoke(() => Tell("Пример создать не вышло: " + e.Message)); }
    }

    void AsList() { _list.Topmost = _window.Raised; _list.MaxHeight = Room(); _list.Open(_input.Board, _input.Nav.Section); Beside(_list); }

    double Room() { var f = Figure(); return Placement.WorkOf(f).Height / Placement.ScaleOf(f) - 40; }

    /// Большое окно встаёт рядом с фигурой, где есть место, и целиком на экране.
    void Beside(Window w)
    {
        w.UpdateLayout(); var h = new System.Windows.Interop.WindowInteropHelper(w).Handle; var f = Figure(); var work = Placement.WorkOf(f);
        Native.GetWindowRect(h, out var r);
        int left = f.Left - work.Left > work.Right - f.Right ? f.Left - r.Width - 10 : f.Right + 10, top = (f.Top + f.Bottom - r.Height) / 2;
        Native.SetWindowPos(h, 0, Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - r.Width)), Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - r.Height)), 0, 0, Native.SwpNoSize | Native.SwpNoActivate | 4);
    }

    static MenuItem Item(string text, Action act) { var i = new MenuItem { Header = text }; i.Click += (_, _) => act(); return i; }

    /// Меню значка у часов.
    void TrayMenu()
    {
        Native.SetForegroundWindow(_tray.Handle);       // иначе меню не закроется нажатием мимо
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        menu.Items.Add(Item("Показать", ShowUp));
        menu.Items.Add(_asleep ? Item("Разбудить", () => Sleep(false)) : Item("Усыпить", () => Sleep(true)));
        menu.Items.Add(Item("Настройки…", Options));
        menu.Items.Add(new Separator()); menu.Items.Add(Item("Выход", _app.Shutdown));
        menu.IsOpen = true;
    }

    void Menu()
    {
        var hint = _keys is null ? "" : $"   {_keys}";
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        if (CanWrite) menu.Items.Add(Item("Записать мысль" + hint, () => Capture()));
        menu.Items.Add(_window.Raised ? Item("Опустить под окна", Down) : Item("Поднять наверх" + (CanWrite ? "" : hint), () => { _before = 0; _window.Raise(); _window.Focus(); }));
        menu.Items.Add(_asleep ? Item("Разбудить", () => Sleep(false)) : Item("Усыпить", () => Sleep(true)));
        menu.Items.Add(Item("Списком", AsList));
        menu.Items.Add(Item("Настройки…", Options));
        menu.Items.Add(new Separator());
        var where = new MenuItem { Header = "Куда записывать" };
        foreach (var (text, mode) in new[] { ("В базу", WriteMode.Real), ("В пробные копии", WriteMode.Trial), ("Никуда, только смотреть", WriteMode.ReadOnly) })
        {
            var i = Item(text, () => { if (_settings.Mode != mode && _card.Free()) SetMode(mode); }); i.IsChecked = _settings.Mode == mode; where.Items.Add(i);
        }
        menu.Items.Add(where);
        if (_paths is { Copied: not null }) menu.Items.Add(Item("Обновить копии из базы", () => { if (_card.Free()) _jobs.Add(Renew); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Выключить виджет", _app.Shutdown));
        // Щёлкнули по теме – сначала то, что можно сделать с ней.
        if (_window.Cursor() is { } at && _layout.HitAt(_hits, (float)(at.X / _scale), (float)(at.Y / _scale)) is { Kind: HitKind.Topic, Topic: { } pointed } hit && pointed != Entry.NoTopic
            && _input.Board.Sections.First(s => s.Id == hit.Section).Topics.FirstOrDefault(t => t.Name == pointed) is { } topic)
        {
            Native.GetCursorPos(out var spot);
            menu.Items.Insert(0, Item($"Значок темы «{pointed.Replace("_", "__")}»…", () => ChangeIcon(topic, spot.X, spot.Y))); menu.Items.Insert(1, new Separator());
            if (topic.Items.Count == 0) menu.Items.Insert(1, Item("Убрать пустую тему", () => DropEmpty(hit.Section!, pointed)));
        }
        menu.IsOpen = true;
    }

    void ChangeIcon(Topic topic, int x, int y)
    {
        void Set(string icon) => _jobs.Add(() => { _store.SetIcon(topic.Name, icon); _watcher!.Touch(); });
        _icon.Ask(topic.Name, topic.Icon, icon => { if (icon != topic.Icon) Set(icon); });
        _icon.UpdateLayout();
        var h = new System.Windows.Interop.WindowInteropHelper(_icon).Handle; var work = Placement.WorkOf(new() { Left = x, Top = y, Right = x + 1, Bottom = y + 1 });
        Native.GetWindowRect(h, out var r);
        Native.SetWindowPos(h, 0, Math.Clamp(x + 8, work.Left, Math.Max(work.Left, work.Right - r.Width)), Math.Clamp(y + 8, work.Top, Math.Max(work.Top, work.Bottom - r.Height)), 0, 0, Native.SwpNoSize | Native.SwpNoActivate | 4);
    }

    void ReadLoop()
    {
        Safe("открытие папок", OpenFiles);
        while (!_stop) Safe("файлы", () =>
        {
            if (!_locked && _watcher?.Check(DateOnly.FromDateTime(DateTime.Now)) is { } fresh)
                _app.Dispatcher.BeginInvoke(() =>
                {
                    var board = fresh.Board.Named(_settings.Names); _entries = fresh.Entries; _shown = "";
                    Change(i => i with { Board = board, Nav = i.Nav.Fit(board) });
                    if (_card.IsVisible) ShowCard();
                    if (_list.IsVisible) _list.Fill(board);
                    if (_openAt?.Split('|') is not { } at) return;
                    _openAt = null;
                    if (at.Length > 1 && at[1] == "+") { Go(new(at[0])); After(1, () => Capture((at[0], null))); return; }   // как нажатие на «Новая тема»
                    var topic = fresh.Board.Sections.First(s => s.Id == at[0]).Topics.FirstOrDefault(t => at.Length > 1 && t.Name == at[1]);
                    Go(new(at[0], topic?.Name, at.Length > 2 ? topic?.Items[int.Parse(at[2])].Id : null));
                });
            // Всё накопившееся, потом сразу сверка: своя запись видна без ожидания.
            if (_jobs.TryTake(out var job, 4000)) do Safe("файлы", job); while (_jobs.TryTake(out job));
            var (snap, why) = _daily.Tick(DateTime.Now);
            if (snap == DailySnapshot.Result.Failed) ErrorLog.Write(_data, "снимок базы", why);
        });
    }

    string _lastFault = "";
    /// Неожиданная ошибка в одном деле не останавливает остальные. Одинаковые подряд в журнал не пишем.
    void Safe(string what, Action act)
    {
        try { act(); }
        catch (Exception e)
        {
            var text = e.ToString(); if (text != _lastFault) ErrorLog.Write(_data, what, _lastFault = text);
            Thread.Sleep(200);
        }
    }

    void SetMode(WriteMode mode)
    {
        _capture.Hide();
        _settings.Mode = mode;
        Keep(); _jobs.Add(OpenFiles);
    }

    void Renew()
    {
        try { Sandbox.PutAside(Settings.SandboxDir(_data), DateTime.Now); OpenFiles(); _app.Dispatcher.BeginInvoke(() => Tell("Копии обновлены. Прежние отложены рядом, в папке виджета")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _app.Dispatcher.BeginInvoke(() => Tell("Копии не обновлены: папка занята")); }
    }

    /// Открывает файлы по режиму. Не вышло снять копии – остаётся просмотр.
    void OpenFiles()
    {
        NotePaths p;
        _settings.Guard(_test);
        try { p = _settings.Paths(_data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(_data, "копии", e.Message);
            _settings.Mode = WriteMode.ReadOnly; p = _settings.Paths(_data);
            _app.Dispatcher.BeginInvoke(() => Tell("Копии заметок снять не вышло, пока только просмотр"));
        }
        _sources = _settings.Sources(p, JsonStore.Load<Dictionary<string, string>>(Path.Combine(_data, "skill-names.json")));
        _watcher = new(_sources, _store, _data);
        _writer = p.CanWrite ? new(p.Plans, p.Want, p.Inbox, p.Notes, new(Path.Combine(_data, "backups")), _settings.WantHeading, _settings.Author) : null;
        _writer?.Recover();
        _paths = p;
        _app.Dispatcher.BeginInvoke(() => Change(i => i with { CanWrite = p.CanWrite, Note = p.Copied is { } at ? $"Пробный режим · копии от {at:dd.MM HH:mm}" : null }));
    }

    void MeasureLoop()
    {
        var last = _clock.Elapsed;
        while (!_stop)
        {
            Thread.Sleep(1000);
            _load.Read();
            _governor.Report(Math.Max(_load.OtherCpu, _load.OtherGpu), _clock.Elapsed - last);
            last = _clock.Elapsed;
            _log?.Second(_load, _locked ? "блокировка" : _covered ? "закрыт" : _rest.Now(_clock.Elapsed.TotalSeconds) ? "покой" : _governor.Pace.ToString());
        }
    }

    const int Hopeless = 6, AskAgain = 300;
    void DrawLoop()
    {
        GpuSurface? surface = null; IPainter? look = null; Shape? shown = null; LookInput? drawn = null;
        double last = 0; bool lost = false, moving = true; int fails = 0; double soft = 0;
        using var timer = new FrameTimer();
        void Drop() { look?.Dispose(); surface?.Dispose(); look = null; surface = null; }
        while (!_stop)
        {
            (int W, int H, float Scale) want; LookInput input;
            lock (_gate) { want = _wanted; input = _input; }
            try
            {
                if (_reborn) { _reborn = false; Drop(); }
                // Рисуем процессором, потому что видеокарта пропадала: раз в пять минут проверяем, не вернулась ли она.
                if (surface is { Software: true } && !_software && _clock.Elapsed.TotalSeconds - soft > AskAgain) { Drop(); fails = Hopeless - 1; last = 0; }
                bool dirty = _dirty || surface is null; _dirty = false;
                var shape = _shape; if (shape != shown) { look?.Dispose(); look = null; shown = shape; dirty = moving = true; }
                var pace = _governor.Pace;
                // Закрытый виджет не рисуем совсем. Замерший рисуем, только если что-то нажали или открыли.
                bool hidden = _covered || _locked, still = pace == Pace.Still || _settings.Calm || input.Asleep || surface is { Software: true };
                if (!dirty && (hidden || still && !moving && ReferenceEquals(input, drawn) && _wheel.IsEmpty))
                {
                    if (last > 0) { surface!.Trim(); GC.Collect(); last = 0; }
                    _wake.WaitOne(250);
                    continue;
                }
                double now = _clock.Elapsed.TotalMilliseconds;
                while (_wheel.TryDequeue(out var w)) shape.Layout.Scroll(w.Steps, w.Entries);
                moving = shape.Layout.Advance(input, last > 0 ? (float)Math.Min(.1, (now - last) / 1000) : 1 / 30f);
                if (dirty || moving || input.Writing || !ReferenceEquals(input, drawn)) _rest.Touch(now / 1000);
                drawn = input;
                _hits = input.Asleep ? [shape.Layout.WakePlace] : shape.Layout.Hits;
                if (surface is null) surface = new(_window.Handle, want.W, want.H, want.Scale, _software || fails >= Hopeless);
                else if (dirty) { look?.Dispose(); look = null; surface.Resize(want.W, want.H, want.Scale); }
                if (dirty && surface.Software) soft = _clock.Elapsed.TotalSeconds;
                look ??= shape.Info.Painter(surface, shape.Layout, _text);
                if (!lost && _loseAt >= 0 && now > _loseAt * 1000) { lost = true; throw new InvalidOperationException("Проверка потери видеоустройства"); }
                look.Prepare();
                if (!surface.Draw(_ => look.Draw())) throw new InvalidOperationException("Видеоустройство потеряно");
                if (last > 0) _log?.Frame(now - last, _clock.Elapsed.TotalMilliseconds - now);
                last = now; fails = 0;
                if (_rest.Now(now / 1000)) _wake.WaitOne((int)Math.Max(1, 1000 / Rest.Frames - (_clock.Elapsed.TotalMilliseconds - now)));
                else timer.Wait(pace == Pace.Full || moving ? 1000.0 / 30 : 1000.0 / 15);
            }
            catch (Exception e)
            {
                // Не вышло много раз подряд – пробуем рисовать процессором, а ждём всё дольше.
                if (++fails <= 3 || fails % 100 == 0) ErrorLog.Write(_data, "видеокарта", e is InvalidOperationException or SharpGen.Runtime.SharpGenException ? e.Message : e.ToString());
                try { Drop(); } catch (Exception) { look = null; surface = null; }
                last = 0; moving = true;
                Thread.Sleep(Math.Min(5000, 500 * fails));
            }
        }
        Drop();
    }
}

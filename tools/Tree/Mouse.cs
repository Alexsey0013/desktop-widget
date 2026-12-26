using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Widget.App.Graphics;
using Widget.Core.Layout;
using Widget.Core.Model;
using Widget.Core.State;

/// Проверка древа настоящей мышью. Под пробным виджетом стоит подставное окно: оно ловит промахи,
/// поэтому на стол и в чужие программы не попадает ни один щелчок.
static class MouseCheck
{
    const int Need = 20;
    static string _exe = "", _shots = "", _data = ""; static int _bad, _stub; static uint _pid; static nint _stubWindow; static P _last;
    static Window _window = null!; static TextBlock _text = null!; static TextFactory _font = null!; static Navigation _nav = Navigation.Closed;
    sealed class Stop(string why) : Exception(why);

    public static int Run(string exe, string source, string shots)
    {
        SetProcessDpiAwarenessContext(-4);
        (_exe, _shots) = (Path.GetFullPath(exe), Path.GetFullPath(shots)); Directory.CreateDirectory(_shots); int code = 1;
        var ui = new Thread(() =>
        {
            _font = new(); _text = new() { Foreground = Brushes.White, FontSize = 26, TextAlignment = TextAlignment.Center, Margin = new(0, 30, 0, 0) };
            _window = new() { Title = "Проверка древа", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = new SolidColorBrush(Color.FromRgb(38, 42, 52)), Content = _text, Width = 100, Height = 100 };
            _window.MouseDown += (_, _) => _stub++; _window.Show(); _stubWindow = new WindowInteropHelper(_window).Handle;
            SetWindowLongPtrW(_stubWindow, -20, GetWindowLongPtrW(_stubWindow, -20) | 0x08000000);
            var work = new Thread(() => { try { code = Work(Path.GetFullPath(source)); } catch (Exception e) { Console.WriteLine("ОСТАНОВЛЕНО: " + (e is Stop ? e.Message : e.ToString())); } finally { _window.Dispatcher.InvokeShutdown(); } });
            work.Start(); System.Windows.Threading.Dispatcher.Run();
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start(); ui.Join(); return code;
    }

    static void Check(bool ok, string what) { if (!ok) _bad++; Console.WriteLine((ok ? "да   " : "НЕТ  ") + what); }

    static int Work(string source)
    {
        // Прогон без мыши: сходится ли расчёт мест с тем, что на самом деле показывает программа.
        if (Environment.GetEnvironmentVariable("MOUSE_DRY") != null)
        {
            SetWindowPos(_stubWindow, 0, -3000, 0, 100, 100, 0x14);
            With(source, "dry", s => { }, () => { Check(Shows(Navigation.Closed), "закрытое"); Check(!Shows(new("want", "Видео")), "открытой темы ещё нет"); });
            With(source, "dry", s => { }, () => { Check(Shows(new("want", "Видео")), "открытая тема"); Check(Has("карточка"), "карточка"); Check(Where("Титры") == "want/Видео", "чтение: " + Where("Титры")); Shot("dry"); }, more: "--open=want|Видео|1");
            return _bad;
        }
        // Подставное окно закрывает рабочую область монитора, где стоит виджет.
        Cover(0, 0);
        for (int i = 10; i > 0; i--) { Say($"Проверка древа настоящей мышью\nначнётся через {i}. Отпусти, пожалуйста, мышь и клавиатуру.\nЭто займёт около минуты."); Thread.Sleep(1000); }
        Say("Идёт проверка. Сдвинешь мышь – она остановится."); GetCursorPos(out _last);

        With(source, "main", s => { }, Middle);
        Cover(1920, 0);
        With(source, "edge", s => { s["Asleep"] = true; }, Edge, """{"Device":"\\\\.\\DISPLAY1","X":1,"Y":0.5}""");
        Say("Последнее: Win+D дважды."); Thread.Sleep(700);
        _window.Dispatcher.Invoke(_window.Hide);
        With(source, "desk", s => { }, Desk, owner: false);
        Console.WriteLine(_bad == 0 ? "ИТОГ: всё сошлось" : $"ИТОГ: не сошлось {_bad}"); return _bad;
    }

    static void With(string source, string name, Action<System.Text.Json.Nodes.JsonObject> change, Action act, string? place = null, bool owner = true, string? more = null)
    {
        _data = Path.Combine(Path.GetDirectoryName(source)!, "mouse-" + name); if (Directory.Exists(_data)) Directory.Delete(_data, true);
        Copy(source, _data); if (Directory.Exists(Path.Combine(_data, "sandbox"))) Directory.Delete(Path.Combine(_data, "sandbox"), true);
        var file = Path.Combine(_data, "settings.json"); var set = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject(); change(set); File.WriteAllText(file, set.ToJsonString());
        if (place != null) File.WriteAllText(Path.Combine(_data, "place.json"), place);
        _nav = Navigation.Closed; Console.WriteLine("== " + name);
        var info = new ProcessStartInfo(_exe) { UseShellExecute = false }; info.ArgumentList.Add("--data=" + _data); info.ArgumentList.Add("--seconds=80"); info.ArgumentList.Add("--no-slowdown"); if (more != null) info.ArgumentList.Add(more); if (owner) info.ArgumentList.Add("--owner=" + _stubWindow);
        using var p = Process.Start(info)!; _pid = (uint)p.Id;
        try { Thread.Sleep(3500); if (p.HasExited) throw new Stop($"виджет вышел с кодом {p.ExitCode}"); if (!List().Contains("нажатия")) throw new Stop("окна виджета: " + List()); act(); } finally { if (!p.HasExited) { p.Kill(); p.WaitForExit(); } }
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
        foreach (var f in Directory.GetFiles(from)) try { File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true); } catch (IOException) { }
    }

    // ── Что сейчас на фигуре: та же расстановка по тем же файлам ──
    static Board Read()
    {
        // Чтение идёт с копии: хранилище тем само пишет свои файлы.
        var copy = _data + "-copy"; if (Directory.Exists(copy)) Directory.Delete(copy, true); Copy(_data, copy);
        var set = JsonStore.Load<Settings>(Path.Combine(copy, "settings.json"));
        return Board.Build([.. set.Sources(set.Paths(copy), new Dictionary<string, string>()).Select(s => s.Read())], TopicStore.Load(copy), DateOnly.FromDateTime(DateTime.Now));
    }

    static TreeLayout Now()
    {
        var b = Read(); var r = Rect(Main); var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() }; GetMonitorInfoW(MonitorFromWindow(Main, 2), ref info); float mid = (r.L + r.Ri) / 2f;
        var l = new TreeLayout(_font.Measure); var input = new LookInput(b, _nav, null, new(mid - info.Work.L, info.Work.Ri - mid, r.B - r.T - TreeLayout.NoteHeight), CanWrite: true);
        for (int i = 0; i < 200 && (l.Advance(input, .1f) || i < 3); i++) { }
        return l;
    }

    /// Раздел и тема записи. «Планы» не смотрим: в пробной базе там те же названия.
    static string? Where(string title) => Read().Sections.Where(s => s.Id != "plans").SelectMany(s => s.Topics.Select(t => (s, t))).Where(x => x.t.Items.Any(i => i.Title.StartsWith(title))).Select(x => x.s.Id + "/" + x.t.Name).FirstOrDefault();
    static P At(Box b) { var r = Rect(Main); return new() { X = r.L + (int)(b.X + b.W / 2), Y = r.T + (int)(b.Y + b.H / 2) }; }
    static P Section(string id) { var l = Now(); return At(l.Plates.First(p => l.Board.Sections[p.Section].Id == id).Box); }
    static P Theme(string name) { var l = Now(); return At(l.Topics.First(t => l.Board.Sections[t.Section].Topics[t.Topic].Name == name).Box); }
    static P Note(string title) { var l = Now(); return At(l.Entries.First(e => e.Text.StartsWith(title)).Box); }
    static P Spot(HitKind kind) => At(Now().Hits.First(h => h.Kind == kind).Box);

    /// Форма окна нажатий на самом деле совпадает с тем, что должно быть открыто.
    static bool Shows(Navigation nav)
    {
        _nav = nav; var l = Now(); nint rgn = CreateRectRgn(0, 0, 0, 0); GetWindowRgn(Touch, rgn);
        try { return l.Entries.All(e => PtInRegion(rgn, (int)(e.Box.X + e.Box.W / 2), (int)(e.Box.Y + e.Box.H / 2))) && (l.Entries.Count > 0 || !PtInRegion(rgn, (int)(l.CenterX + l.Side * (l.Inner + 60)), 200)); }
        finally { DeleteObject(rgn); }
    }

    // ── Проверки ──
    static void Middle()
    {
        var l = Now(); var r = Rect(Main); var rnd = new Random(7); int tries = 0;
        for (int n = 0; n < Need && ++tries < 5000;)
        {
            float x = rnd.Next(380, 1100), y = rnd.Next(8, 650);
            if (new[] { (0, 0), (7, 0), (-7, 0), (0, 7), (0, -7) }.Any(d => l.HitAt(l.Hits, x + d.Item1, y + d.Item2) != null)) continue;
            n++; Click(new() { X = r.L + (int)x, Y = r.T + (int)y }, 60);
        }
        Check(_stub == Need, $"щелчки мимо дерева дошли до окна под ним: {_stub} из {Need}"); Check(Shows(Navigation.Closed), "после промахов дерево закрыто");

        Click(Section("want")); _nav = new("want"); Shot("section"); Click(Theme("Видео")); Check(Shows(new("want", "Видео")), "раздел и тема открылись"); Shot("topic");
        Click(Note("Титры")); Check(Has("карточка"), "карточка записи открылась"); Shot("card");
        Key(0x1B); Thread.Sleep(500); Check(!Has("карточка"), "Esc закрыл карточку"); Check(Shows(new("want", "Видео")), "тема осталась открытой");

        Drag(Note("Титры"), Theme("Дом")); Check(Where("Титры") == "want/Дом", "перенос в другую тему: " + Where("Титры"));
        Drag(Note("Заставка"), Away()); Check(Where("Заставка") == "want/Видео", "бросок мимо оставил запись на месте: " + Where("Заставка"));
        Drag(Note("Заставка"), Section("skills")); Check(Where("Заставка") == "want/Видео", "бросок на «Скиллы» ничего не меняет: " + Where("Заставка"));
        Drag(Note("Обложка"), Section("notes")); Check(Where("Обложка")?.StartsWith("notes/") == true, "перенос в раздел «Заметки»: " + Where("Обложка")); Shot("moved");
        // Перенос в другой раздел открывает его.
        _nav = new("notes"); Click(Section("want")); _nav = new("want"); Click(Theme("Видео")); Check(Shows(new("want", "Видео")), "вернулись в тему");
        Drag(Note("Заставка"), Spot(HitKind.NewTopic)); Check(Has("мысль"), "росток спросил название темы"); Shot("sprout"); Type("Проба ростка"); Check(Where("Заставка") == "want/Проба ростка", "новая тема с записью: " + Where("Заставка"));

        Arrange(); Click(Spot(HitKind.Sun)); Check(Has("мысль"), "солнце открыло поле для мысли"); Type("Мысль от мыши"); Check(Where("Мысль от мыши")?.StartsWith("want/") == true, "мысль записана в открытый раздел: " + Where("Мысль от мыши"));
        foreach (var (kind, name) in new[] { (HitKind.Gear, "настройки"), (HitKind.List, "список") })
        {
            Click(Spot(kind)); Check(Has(name), name + " открылись"); Shot(name == "список" ? "list" : "gear");
            foreach (var w in Others().Where(w => Title(w).Contains("настрой", StringComparison.OrdinalIgnoreCase) || Title(w).Contains("спис", StringComparison.OrdinalIgnoreCase))) PostMessageW(w, 0x10, 0, 0); Thread.Sleep(300);
        }
    }

    static P Away() { var l = Now(); var r = Rect(Main); return new() { X = r.L + (int)(l.CenterX - l.Side * 1.5f * l.S), Y = r.T + (int)(l.Ground - .3f * l.S) }; }

    static void Edge()
    {
        var r = Rect(Main); Shot("asleep"); Click(new() { X = (r.L + r.Ri) / 2, Y = (r.T + r.B) / 2 }); Thread.Sleep(900);
        Check(!JsonStore.Load<Settings>(Path.Combine(_data, "settings.json")).Asleep, "спящее дерево проснулось от щелчка");
        Click(Section("plans")); _nav = new("plans"); Click(Theme("Видео")); Check(Shows(new("plans", "Видео")), "у правого края второго монитора тема открылась"); Shot("edge");
        var l = Now(); r = Rect(Main); Check(l.Side < 0 && l.Entries.All(e => r.L + e.Box.X >= 1920 && r.L + e.Box.Right <= 3200) && l.Topics.Concat(l.Plates).All(t => r.L + t.Box.Right <= 3200), "список слева, всё на экране");
        Click(Note("Титры")); var card = Others().Where(h => Title(h).EndsWith("карточка")).Select(Rect).FirstOrDefault(); Check(card.L >= 1920 && card.Ri <= 3200, $"карточка целиком на экране: {card.L}–{card.Ri}"); Shot("edge-card");
    }

    static void Desk()
    {
        for (int i = 1; i <= 2; i++)
        {
            Press(0x5B, 0); Press(0x44, 0); Press(0x44, 2); Press(0x5B, 2); Thread.Sleep(1500);
            GetWindowPlacementShow(Main, out var iconic); DwmGetWindowAttribute(Main, 14, out var cloaked, 4);
            Check(IsWindowVisible(Main) && !iconic && cloaked == 0, $"Win+D, раз {i}: виджет не спрятан");
            if (i == 1) { var r = Rect(Main); Check(Owner(new() { X = (r.L + r.Ri) / 2, Y = r.T + 400 }) is var who && who == _pid, "на пустом столе дерево ловит мышь, под точкой " + Process.GetProcessById((int)who).ProcessName); }
        }
    }

    // ── Мышь и клавиши ──
    static void Guard(P p)
    {
        GetCursorPos(out var now); if (Math.Abs(now.X - _last.X) + Math.Abs(now.Y - _last.Y) > 4) throw new Stop("мышь сдвинули");
        Arrange(); if (Owner(p) is var who && who != _pid && who != Environment.ProcessId) throw new Stop("под курсором чужое окно");
    }
    static void Go(P p) { SetCursorPos(p.X, p.Y); mouse_event(1, 0, 0, 0, 0); _last = p; }
    static void Click(P p, int wait = 750) { Guard(p); Go(p); Thread.Sleep(50); mouse_event(2, 0, 0, 0, 0); Thread.Sleep(40); mouse_event(4, 0, 0, 0, 0); Thread.Sleep(wait); }

    static void Drag(P a, P b)
    {
        Guard(b); Guard(a); Go(a); Thread.Sleep(600); mouse_event(2, 0, 0, 0, 0);
        try { for (int i = 1; i <= 14; i++) { Thread.Sleep(25); Go(new() { X = a.X + (b.X - a.X) * i / 14, Y = a.Y + (b.Y - a.Y) * i / 14 }); } Thread.Sleep(250); }
        finally { mouse_event(4, 0, 0, 0, 0); }
        Thread.Sleep(1300);
    }

    static void Press(byte key, uint up) => keybd_event(key, 0, up, 0);
    static void Focused() { GetWindowThreadProcessId(GetForegroundWindow(), out var who); if (who != _pid) throw new Stop("клавиатура не у виджета"); }
    static void Key(byte key) { Focused(); Press(key, 0); Press(key, 2); }
    static void Type(string text)
    {
        Focused();
        foreach (var c in text) { var i = new[] { new Input { Type = 1, Scan = c, Flags = 4 }, new Input { Type = 1, Scan = c, Flags = 6 } }; SendInput(2, i, Marshal.SizeOf<Input>()); Thread.Sleep(12); }
        Thread.Sleep(250); Key(0x0D); Thread.Sleep(1400);
    }

    // ── Окна ──
    static List<nint> Windows() { var all = new List<nint>(); EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var p); if (p == _pid && IsWindowVisible(h)) all.Add(h); return true; }, 0); return all; }
    static string Title(nint h) { var s = new System.Text.StringBuilder(200); GetWindowTextW(h, s, 200); return s.ToString(); }
    static string List() => string.Join("; ", Windows().Select(h => Title(h)));
    static nint Main => Windows().First(h => Title(h) == "Виджет ДНК");
    static nint Touch => Windows().First(h => Title(h) == "Виджет ДНК: нажатия");
    static List<nint> Others() => [.. Windows().Where(h => Title(h) is not ("Виджет ДНК" or "Виджет ДНК: нажатия") && Rect(h) is var r && r.Ri - r.L > 60 && r.B - r.T > 60)];
    static bool Has(string end) => Others().Any(h => Title(h).EndsWith(end));
    static R Rect(nint h) { GetWindowRect(h, out var r); return r; }
    static uint Owner(P p) { GetWindowThreadProcessId(WindowFromPoint(p), out var who); return who; }

    static void Arrange()
    {
        if (!IsWindowVisible(_stubWindow)) return;
        const uint keep = 0x213; SetWindowPos(_stubWindow, -1, 0, 0, 0, 0, keep); var top = Windows();
        foreach (var h in new[] { Main, Touch }.Concat(top.Where(h => h != Main && h != Touch).Reverse())) SetWindowPos(h, -1, 0, 0, 0, 0, keep);
    }

    static void Cover(int x, int y)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() }; GetMonitorInfoW(MonitorFromPoint(new() { X = x + 10, Y = y + 10 }, 2), ref info);
        SetWindowPos(_stubWindow, -1, info.Work.L, info.Work.T, info.Work.Ri - info.Work.L, info.Work.B - info.Work.T, 0x10); Thread.Sleep(200);
    }
    static void Say(string t) => _window.Dispatcher.Invoke(() => _text.Text = t);

    static void Shot(string name)
    {
        foreach (var (h, i) in Others().Prepend(Main).Select((h, i) => (h, i)))
        {
            var r = Rect(h); int w = r.Ri - r.L, q = r.B - r.T; nint screen = GetDC(0), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, q), old = SelectObject(dc, bmp);
            PrintWindow(h, dc, 2); SelectObject(dc, old);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())));
            using (var f = File.Create(Path.Combine(_shots, $"{name}{(i == 0 ? "" : "-" + i)}.png"))) png.Save(f);
            DeleteObject(bmp); DeleteDC(dc); ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Ri, B; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public R Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public ushort Vk; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags; }
    delegate bool Each(nint h, nint l);
    static void GetWindowPlacementShow(nint h, out bool iconic) => iconic = IsIconic(h);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int a, out int v, int size);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(nint c);
    [DllImport("user32")] static extern bool EnumWindows(Each e, nint l);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out uint p);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, System.Text.StringBuilder s, int n);
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out R r);
    [DllImport("user32")] static extern int GetWindowRgn(nint h, nint rgn);
    [DllImport("user32")] static extern nint WindowFromPoint(P p);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool GetCursorPos(out P p);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] static extern void mouse_event(uint f, int x, int y, uint d, nuint e);
    [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, nuint e);
    [DllImport("user32")] static extern uint SendInput(uint n, Input[] i, int size);
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int q, uint f);
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport("user32")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] static extern bool PrintWindow(nint h, nint dc, uint f);
    [DllImport("user32")] static extern nint MonitorFromWindow(nint h, uint f);
    [DllImport("user32")] static extern nint MonitorFromPoint(P p, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint m, ref MonitorInfo i);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] static extern nint CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] static extern bool PtInRegion(nint rgn, int x, int y);
}

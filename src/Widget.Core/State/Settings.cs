using Widget.Core.Layout;
using Widget.Core.Sources;

namespace Widget.Core.State;

/// Где лежат заметки и скиллы, куда можно писать, как виджет выглядит и ведёт себя.
/// Пустое значение в файле (null) – то же, что не заполнено: из-за него виджет не запускался.
public sealed class Settings
{
    public string Plans { get; set => field = value ?? ""; } = "";
    public string Want { get; set => field = value ?? ""; } = "";
    public string Inbox { get; set => field = value ?? ""; } = "";
    /// Папка заметок. Пустая – раздел работает только в пробном режиме.
    public string Notes { get; set => field = value ?? ""; } = "";
    /// Файл модели речи для диктовки. Пусто – кнопка микрофона объяснит, чего не хватает.
    public string Voice { get; set => field = value ?? ""; } = "";
    public List<SkillPlace> Skills { get; set => field = value?.Where(s => s is { Name: not null, Path: not null }).ToList() ?? []; } = [];

    /// Свои названия разделов. Пустое или обычное не хранится.
    public Dictionary<string, string> Names
    {
        get;
        set { field = []; foreach (var (id, name) in value ?? []) Rename(id, name); }
    } = [];

    public void Rename(string id, string? name)
    {
        if (Model.Board.Names.All(n => n.Id != id)) return;
        name = OneLine(name);
        if (name.Length > Model.Board.MaxName) name = name[..(char.IsHighSurrogate(name[Model.Board.MaxName - 1]) ? Model.Board.MaxName - 1 : Model.Board.MaxName)].TrimEnd();
        if (name == "" || name == Model.Board.Names.First(n => n.Id == id).Name) Names.Remove(id); else Names[id] = name;
    }

    /// Заголовок в файле, под которым лежит таблица «хочу попробовать»: в чужой базе он другой.
    public string WantHeading { get; set => field = OneLine(value) is { Length: > 0 } h ? h : WantFormat.Usual; } = WantFormat.Usual;

    /// Чем подписывать новые планы: «(имя, дата)». Пусто – только дата.
    public string Author { get; set => field = OneLine(string.Concat((value ?? "").Where(c => c is not ('(' or ')' or '[' or ']' or ',')))) is var a && a.Length > 30 ? a[..30].Trim() : a; } = "";

    /// Ничего ещё не указано – первый запуск.
    [System.Text.Json.Serialization.JsonIgnore] public bool Blank => Plans == "" && Want == "" && Inbox == "" && Notes == "" && Skills.Count == 0;

    static string OneLine(string? s) => string.Join(' ', string.Concat((s ?? "").Select(c => char.IsControl(c) ? ' ' : c)).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public StarKind Star { get; set; } = StarKind.Sun;
    public LookKind Look { get; set; } = LookKind.Dna;
    /// Расцветка ДНК. У остальных обликов расцветки в Skins: у каждого своя, при смене облика не теряется.
    public SkinKind Skin { get; set; } = SkinKind.Crystal;
    public Dictionary<LookKind, SkinKind> Skins { get; set => field = value ?? []; } = [];
    public SkinKind? SkinOf(LookKind look) => look == LookKind.Dna ? Skin : Skins.TryGetValue(look, out var s) ? s : null;
    public void SetSkin(LookKind look, SkinKind skin) { if (look == LookKind.Dna) Skin = skin; else Skins[look] = skin; }
    public const int MinSize = 60, MaxSize = 150;
    int _size = 100;
    /// Размер фигуры в процентах.
    public int Size { get => _size; set => _size = Math.Clamp(value, MinSize, MaxSize); }
    /// Сочетание клавиш. Пусто – первое свободное из обычных.
    public string Keys { get; set => field = value ?? ""; } = "";
    /// Спокойный режим: фигура стоит и движется, только когда её открывают.
    public bool Calm { get; set; }
    /// Замедляться, когда компьютер занят.
    public bool SlowDown { get; set; } = true;
    public bool Asleep { get; set; }
    /// Папка со своей историей git, которую виджет сохраняет в конце дня. Пусто – не сохраняет.
    public string Snapshot { get; set => field = value ?? ""; } = "";
    int _snapshotHour = 22;
    public int SnapshotHour { get => _snapshotHour; set => _snapshotHour = Math.Clamp(value, 0, 23); }

    public WriteMode Mode { get; set; } = WriteMode.ReadOnly;

    /// Запуск со своей папкой данных – это проверка:
    /// в сами файлы она пишет, только если все они лежат внутри этой папки.
    public void Guard(string? testDir)
    {
        if (testDir is null) return;
        var root = Path.GetFullPath(testDir).TrimEnd('\\') + "\\";
        bool Outside(string p) => p != "" && !Path.GetFullPath(Full(p)).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        if (Outside(Snapshot)) Snapshot = "";
        if (Mode == WriteMode.Real && new[] { Plans, Want, Inbox, Notes }.Any(Outside)) Mode = WriteMode.Trial;
    }

    public NotePaths Paths(string dataDir)
    {
        string p = Full(Plans), w = Full(Want), i = Full(Inbox), n = Full(Notes);
        if (Mode == WriteMode.ReadOnly) return new(p, w, i, n, false, null);
        return Mode == WriteMode.Real ? new(p, w, i, n, true, null) : Sandbox.Open(SandboxDir(dataDir), p, w, i, n);
    }

    public static string SandboxDir(string dataDir) => Path.Combine(dataDir, "sandbox");

    static string Full(string path) => Environment.ExpandEnvironmentVariables(path);

    public IReadOnlyList<ISource> Sources(NotePaths at, IReadOnlyDictionary<string, string> skillNames) =>
    [
        Plans == "" ? new Missing("plans") : new PlansSource(at.Plans),
        Want == "" ? new Missing("want") : new WantSource(at.Want, WantHeading),
        at.Notes == "" ? new Missing("notes") : new InboxSource(at.Notes, "notes"),
        Inbox == "" ? new Missing("inbox") : new InboxSource(at.Inbox),
        Skills.Count == 0 ? new Missing("skills") : new SkillsSource([.. Skills.Select(s => s with { Path = Full(s.Path) })], skillNames),
    ];

    sealed class Missing(string id) : ISource
    {
        public string Id => id;
        public string Stamp() => "";
        public Model.SectionData Read() => new(id, [], "Папка не указана");
    }
}

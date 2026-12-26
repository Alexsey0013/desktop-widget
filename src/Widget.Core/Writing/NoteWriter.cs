using System.Text;
using Widget.Core.Model;
using Widget.Core.Sources;

namespace Widget.Core.Writing;

/// Сделанная запись, правка или удаление – всё, что нужно для «Отменить».
/// From – что при переносе убрано со старого места.
/// Section – куда легло на самом деле, Note – почему не туда, куда просили.
public sealed record Saved(string Section, string File, string? Note, Change? Change = null, byte[]? Created = null, byte[]? Removed = null, string Raw = "", Saved? From = null);

/// Записывает, правит и удаляет мысли. Пути получает готовыми: копии это или база, решает режим.
public sealed class NoteWriter(string plans, string want, string inbox, string notes, SafeFileWriter files, string heading = WantFormat.Usual, string author = "")
{
    static readonly UTF8Encoding Utf8 = new(false);

    /// Приводит в порядок то, что осталось от прерванной записи.
    public void Recover() { foreach (var f in new[] { plans, want }) if (f != "") files.Recover(f); foreach (var d in new[] { inbox, notes }) if (d != "") files.RecoverFolder(d); }

    public Saved Add(string thought, string section, DateTime now)
    {
        thought = Plain(thought);
        if (thought.Length == 0) throw new WriteRefused("пустая мысль");
        if (section == "skills") throw new WriteRefused("этот раздел виджет только показывает, мысль туда не записать");
        if (section == "inbox") return ToFolder("inbox", thought, now, null);
        try
        {
            if (section == "notes") return ToFolder("notes", thought, now, null);
            var row = "";
            var change = section == "plans"
                ? files.Apply(plans, t => InPlans(t, row = $"- [ ] {One(thought)} {Sign(DateOnly.FromDateTime(now))}"))
                : files.Apply(want, t => InTable(t, row = WantFormat.Row(Cells(thought))));
            return new(section, change.File, null, change, Raw: row);
        }
        catch (WriteRefused e) { return ToFolder("inbox", thought, now, e.Message); }
    }

    /// Меняет только текст записи. Нетронутые строки пункта и ячейки остаются как были.
    public Saved Edit(Entry e, IReadOnlyList<string> fields)
    {
        if (e.Fields is null) throw new WriteRefused("эту запись виджет править не умеет");
        if (fields[0].Trim().Length == 0) throw new WriteRefused("пустую запись не сохранить, её можно удалить");
        // Половинка эмодзи в UTF-8 не пишется.
        fields = [.. fields.Select(f => Utf8.GetString(Utf8.GetBytes(f)))];
        if (IsFile(e))
        {
            var c = files.Apply(e.File, t => Whole(t, e, fields[0]));
            return new(e.Section, e.File, null, c, Raw: c.Result.TrimStart('\uFEFF'));
        }
        var raw = "";
        var change = files.Apply(e.File, t =>
        {
            var b = Find(t, e); var eol = t[(b.Start + b.Raw.Length)..b.End];
            raw = e.Section == "plans" ? Item(b.Raw, fields[0], Eol(t)) : WantFormat.Row(fields.Select(One));
            return new(b.Start, b.End - b.Start, raw + eol);
        });
        return new(e.Section, e.File, null, change, Raw: raw);
    }

    /// План сделан: «[ ]» становится «[x]». Пункт остаётся в файле, но с фигуры уходит.
    public Saved Done(Entry e)
    {
        if (e.Section != "plans") throw new WriteRefused("отметить сделанным можно только план");
        return new("plans", e.File, null, files.Apply(e.File, t =>
        {
            var b = Find(t, e); int box = b.Raw.IndexOf("[ ]", StringComparison.Ordinal);
            return new(b.Start, b.End - b.Start, $"{b.Raw[..box]}[x]{b.Raw[(box + 3)..]}{t[(b.Start + b.Raw.Length)..b.End]}");
        }));
    }

    public Saved Delete(Entry e)
    {
        if (e.Section == "skills") throw new WriteRefused("скиллы виджет не удаляет");
        if (!IsFile(e)) return new(e.Section, e.File, null, files.Apply(e.File, t => { var b = Find(t, e); return new(b.Start, b.End - b.Start, ""); }));
        if (e.Fields is null) throw new WriteRefused("удалить можно только текстовую заметку");
        return Guard(() =>
        {
            var was = SafeFileWriter.Bytes(e.File);
            if (SafeFileWriter.Decode(was).TrimStart('\uFEFF') != e.Raw) throw new WriteRefused("файл с тех пор изменили");
            files.Backup(e.File, was);
            File.Delete(e.File);
            return new Saved(e.Section, e.File, null, Removed: was);
        });
    }

    /// Переносит запись в другой раздел. Сначала пишем на новое место и только потом убираем со старого: при сбое запись не пропадёт.
    public Saved Move(Entry e, string section, DateTime now)
    {
        if (section == e.Section) throw new WriteRefused("запись уже в этом разделе");
        if (section == "skills" || e.Section == "skills") throw new WriteRefused("скиллы виджет только показывает");
        if (e.Fields is null) throw new WriteRefused("перенести можно только текстовую запись");
        var added = Copy(e, section, now);
        try { return added with { From = Delete(e) }; }
        catch (WriteRefused why)
        {
            try { Undo(added); }
            catch (WriteRefused) { throw new WriteRefused($"{why.Message}. Запись осталась и на старом месте, и на новом"); }
            throw;
        }
    }

    Saved Copy(Entry e, string section, DateTime now)
    {
        // Из папки в папку файл переходит как есть, с тем же именем.
        if (IsFile(e) && section is ("inbox" or "notes"))
            return Guard(() => ToFile(section, Path.GetFileNameWithoutExtension(e.File), Path.GetExtension(e.File), SafeFileWriter.Bytes(e.File), null, e.Raw));
        var text = Plain(string.Join('\n', e.Fields!.Where(f => f.Trim().Length > 0)));
        if (section is "inbox" or "notes") return ToFolder(section, text, e.Date?.ToDateTime(TimeOnly.FromDateTime(now)) ?? now, null);
        // Заголовок заметки «# …» в списке и таблице не нужен.
        text = text.TrimStart('#', ' ');
        if (text.Length == 0) throw new WriteRefused("запись пустая");
        var row = "";
        var change = section == "want"
            ? files.Apply(want, t => InTable(t, row = WantFormat.Row(Cells(text))))
            : files.Apply(plans, t => InPlans(t, row = Item("- [ ] ", Dated(text, e.Date ?? DateOnly.FromDateTime(now)), Eol(t))));
        return new(section, change.File, null, change, Raw: row);
    }

    /// Дата нужна, чтобы план старел вместе с мыслью, а не с переносом.
    string Sign(DateOnly day) => author == "" ? $"({day:yyyy-MM-dd})" : $"({author}, {day:yyyy-MM-dd})";

    string Dated(string text, DateOnly day)
    {
        if (Text.Date(text) != null) return text;
        var lines = text.Split('\n', 2);
        return $"{lines[0]} {Sign(day)}" + (lines.Length > 1 ? "\n" + lines[1] : "");
    }

    /// Во «Входящих» и «Заметках» запись – это целый файл.
    static bool IsFile(Entry e) => e.Section is "inbox" or "notes";

    public void Undo(Saved s)
    {
        if (s.From is { } from)
        {
            // Сначала возвращаем на старое место, потом убираем с нового.
            Undo(from);
            try { Undo(s with { From = null }); }
            catch (WriteRefused e) { throw new WriteRefused($"запись вернулась на место, но осталась и на новом: {e.Message}"); }
            return;
        }
        if (s.Change is { } c) { files.Undo(c); return; }
        Guard(() =>
        {
            if (s.Removed is { } old) Create(s.File, old);
            else if (!File.Exists(s.File)) throw new WriteRefused("файла уже нет");
            else if (!SafeFileWriter.Bytes(s.File).AsSpan().SequenceEqual(s.Created)) throw new WriteRefused("файл с тех пор изменили");
            else File.Delete(s.File);
            return s;
        });
    }

    static Saved Guard(Func<Saved> act)
    {
        try { return act(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new WriteRefused(Text.Why(e)); }
    }

    Saved ToFolder(string section, string thought, DateTime now, string? note) => Guard(() =>
    {
        var name = $"{now:yyyy-MM-dd_HH-mm-ss}_{Start(thought)}".TrimEnd('_', ' ', '.');
        return ToFile(section, name, ".md", Utf8.GetBytes(thought + "\n"), note, thought + "\n");
    });

    Saved ToFile(string section, string name, string ext, byte[] bytes, string? note, string raw)
    {
        var folder = section == "notes" ? notes : inbox;
        // Папку не создаём: если её нет, путь указан неверно, и мысль потерялась бы из виду.
        if (!Directory.Exists(folder)) throw new WriteRefused($"папка {(section == "notes" ? "заметок" : "входящих")} не найдена" + (note is null ? "" : $", а в файл не вышло: {note}"));
        for (int n = 1; ; n++)
        {
            var file = Path.Combine(folder, n == 1 ? name + ext : $"{name}_{n}{ext}");
            if (File.Exists(file)) continue;
            Create(file, bytes);
            return new(section, file, note, Created: bytes, Raw: raw);
        }
    }

    static void Create(string file, byte[] bytes)
    {
        using var s = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
        try { s.Write(bytes); s.Flush(true); }
        catch { s.Dispose(); File.Delete(file); throw; }
    }

    static string Start(string thought)
    {
        var s = One(string.Concat(thought.Select(c => c == '\n' ? ' ' : c).Where(c => !Path.GetInvalidFileNameChars().Contains(c))));
        if (s.Length <= 40) return s;
        return s[..(char.IsHighSurrogate(s[39]) ? 39 : 40)].Trim();
    }

    /// Без управляющих знаков и половинок эмодзи: они испортили бы файл.
    static string Plain(string s)
    {
        s = Utf8.GetString(Utf8.GetBytes(s.ReplaceLineEndings("\n")));
        return string.Concat(s.Select(c => c != '\n' && char.IsControl(c) ? ' ' : c == '\uFEFF' ? ' ' : c)).Trim();
    }

    static string One(string s) => string.Join(' ', Plain(s).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    static string Eol(string t) => t.Contains("\r\n") ? "\r\n" : "\n";

    static List<string> Cells(string thought)
    {
        var lines = thought.Split('\n', 2); var link = Text.Link(thought);
        string name = One(lines[0]), about = lines.Length > 1 ? One(lines[1]) : "";
        // Ссылка уходит в свою колонку. Если кроме неё ничего нет, она же и название.
        if (link != "")
        {
            if (about.Contains(link)) about = One(about.Replace(link, ""));
            else if (One(name.Replace(link, "")) is { Length: > 0 } rest) name = rest;
        }
        return [name, about, link];
    }

    static Cut InPlans(string t, string row)
    {
        var items = PlansFormat.Read(t);
        if (items.Count == 0) throw new WriteRefused("в файле нет списка дел");
        return After(t, items[^1].Block.End, row);
    }

    Cut InTable(string t, string row)
    {
        if (WantFormat.Read(t, heading) is not { } found) throw new WriteRefused($"нет раздела «{heading}»");
        if (found.Sections != 1 || found.Tables.Count != 1) throw new WriteRefused($"в разделе «{heading}» не одна таблица");
        if (found.Tables[0].Columns != 3) throw new WriteRefused("в таблице не три колонки");
        return After(t, found.Tables[0].End, row);
    }

    static Cut After(string t, int at, string row) => t[at - 1] is '\n' or '\r' ? new(at, 0, row + Eol(t)) : new(at, 0, Eol(t) + row);

    Block Find(string t, Entry e)
    {
        var all = e.Section == "plans" ? PlansFormat.Read(t).Where(b => b.Open).Select(b => b.Block) : WantFormat.Read(t, heading)?.Tables.SelectMany(x => x.Rows) ?? [];
        var same = all.Where(b => b.Raw == e.Raw).ToList();
        return same.Count == 1 ? same[0] : throw new WriteRefused(same.Count == 0 ? "запись с тех пор изменили в файле" : "в файле две одинаковые записи, непонятно, какая нужна");
    }

    static string Item(string raw, string text, string eol)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => string.Concat(l.Select(c => char.IsControl(c) && c != '\t' ? ' ' : c)).TrimEnd()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) throw new WriteRefused("пустую запись не сохранить, её можно удалить");
        return PlansFormat.Mark(raw) + string.Join(eol, lines.Select((l, i) => i == 0 ? l.TrimStart() : char.IsWhiteSpace(l[0]) ? l : "  " + l));
    }

    static Cut Whole(string t, Entry e, string text)
    {
        int from = t.StartsWith('\uFEFF') ? 1 : 0;
        if (t[from..] != e.Raw) throw new WriteRefused("файл с тех пор изменили");
        var body = text.ReplaceLineEndings("\n").TrimEnd('\n').Replace("\n", Eol(t));
        return new(from, t.Length - from, body + t[(t.TrimEnd('\r', '\n').Length < from ? from : t.TrimEnd('\r', '\n').Length)..]);
    }
}

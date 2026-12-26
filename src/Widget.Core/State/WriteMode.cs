using System.Text.Json.Serialization;
using Widget.Core.Sources;

namespace Widget.Core.State;

/// Куда виджету можно писать. Пока не выбрано – только просмотр.
[JsonConverter(typeof(JsonStringEnumConverter<WriteMode>))]
public enum WriteMode { ReadOnly, Trial, Real }

/// Файлы, с которыми виджет работает сейчас. Copied – когда сняты копии; null – это сама база.
public sealed record NotePaths(string Plans, string Want, string Inbox, string Notes, bool CanWrite, DateTime? Copied);

/// Копии заметок для пробного режима. В настоящие файлы отсюда ничего не пишется.
public static class Sandbox
{
    const long MaxFile = 20_000_000;

    public static NotePaths Open(string dir, string plans, string want, string inbox, string notes)
    {
        Directory.CreateDirectory(dir);
        string p = Take(plans, "Планы"), w = Take(want, "Хочу попробовать"), box = Folder(inbox, "Входящие"), own = Folder(notes, "Заметки");
        // Своей папки для заметок в базе ещё нет, а попробовать раздел уже можно.
        Directory.CreateDirectory(own);
        return new(p, w, box, own, true, Directory.GetCreationTime(dir));

        string Folder(string from, string name)
        {
            var to = Path.Combine(dir, name);
            if (Directory.Exists(to) || !Directory.Exists(from)) return to;
            var part = to + ".new";
            if (Directory.Exists(part)) Directory.Delete(part, true);
            Directory.CreateDirectory(part);
            foreach (var f in InboxSource.Files(from).Where(f => f.Length <= MaxFile)) File.Copy(f.FullName, Path.Combine(part, f.Name));
            Directory.Move(part, to);
            return to;
        }

        string Take(string from, string folder)
        {
            if (from == "") return "";
            // Имя файла прежнее, а папки разные: у планов и таблицы имена могли бы совпасть.
            var to = Path.Combine(dir, folder, Path.GetFileName(from));
            if (File.Exists(to) || !File.Exists(from)) return to;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllBytes(to + ".new", Writing.SafeFileWriter.Bytes(from));
            File.Move(to + ".new", to);
            return to;
        }
    }

    /// Прежние копии не удаляются, а откладываются: в них могли остаться мысли.
    public static void PutAside(string dir, DateTime now)
    {
        if (Directory.Exists(dir)) Directory.Move(dir, $"{dir}-{now:yyyy-MM-dd_HH-mm-ss}");
    }
}

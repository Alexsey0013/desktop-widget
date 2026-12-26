using System.Text;
using Widget.Core.Model;
using Widget.Core.Sources;

namespace Widget.Core.State;

/// Пример базы для первого запуска: выдуманные записи, на которых видно, как всё устроено.
public static class Example
{
    /// Темы записей из примера: начало названия → тема.
    static readonly (string Start, string Topic)[] Topics =
    [
        ("Разобрать фото", "Дом"), ("Повесить полку", "Дом"), ("Выучить", "Учёба"), ("Дочитать", "Учёба"), ("Маршрут", "Путешествия"),
        ("Krita", "Творчество"), ("Blender", "Творчество"), ("Audacity", "Творчество"), ("Obsidian", "Программы"),
        ("Суп", "Рецепты"), ("Мысли после", "Книги"),
    ];

    /// Создаёт пример в новой папке рядом с dir, если такая уже занята. Существующее не трогает.
    public static string Create(string dir, DateOnly today)
    {
        var at = dir; for (int i = 2; Directory.Exists(at) || File.Exists(at); i++) at = $"{dir} {i}";
        string Day(int ago) => today.AddDays(-ago).ToString("yyyy-MM-dd");
        void Put(string name, string text)
        {
            var f = Path.Combine(at, name); Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(false));
        }
        Put("Планы.md", $"""
            # Планы

            Невыполненные пункты видны на фигуре. Готовый пункт отмечается как [x] и с фигуры уходит.

            - [ ] Разобрать фото с отпуска ({Day(0)})
            - [ ] Повесить полку в коридоре ({Day(6)})
              Дрель взять у соседа, дюбели уже есть
            - [ ] Выучить двадцать новых слов ({Day(2)})
            - [ ] Дочитать книгу про космос ({Day(25)})
            - [ ] Маршрут на майские: горы или море ({Day(12)})
            - [x] Купить лампу ({Day(30)})
            """);
        Put("Хочу попробовать.md", $"""
            # Программы и сервисы

            Виджет показывает таблицу под этим заголовком. Другой заголовок можно указать в настройках.

            ## {WantFormat.Usual}

            | Что | Зачем | Ссылка |
            |---|---|---|
            | Krita | Рисовать на планшете | https://krita.org |
            | Blender | Собрать модель своей комнаты | https://www.blender.org |
            | Audacity | Почистить запись голоса | https://www.audacityteam.org |
            | Obsidian | Удобно читать эти же файлы | https://obsidian.md |
            """);
        Put($"Заметки/{Day(3)}_Суп.md", "Суп из тыквы\n\nТыкву запечь 40 минут, потом взбить со сливками и щепоткой мускатного ореха.");
        Put($"Заметки/{Day(9)}_Книга.md", "Мысли после книги о привычках\n\nНачинать с двух минут в день: так труднее бросить.");
        Put($"Входящие/{Day(0)}_Мысль.md", "Сюда падают мысли, которые ещё не разобраны");
        Put("Скиллы/pogoda/SKILL.md", """
            ---
            name: pogoda
            description: Пример скилла – короткая сводка погоды на день. Используй, когда спрашивают «что с погодой», «брать ли зонт».
            ---
            ## Как собрать сводку
            ## Что советовать
            """);
        Put("Скиллы/recept/SKILL.md", """
            ---
            name: recept
            description: Пример скилла – рецепт из того, что есть дома. Используй, когда спрашивают «что приготовить».
            ---
            ## Что спросить
            ## Как записать рецепт
            """);
        return at;
    }

    public static void Use(Settings s, string at)
    {
        (s.Plans, s.Want, s.Inbox, s.Notes) = (Path.Combine(at, "Планы.md"), Path.Combine(at, "Хочу попробовать.md"), Path.Combine(at, "Входящие"), Path.Combine(at, "Заметки"));
        s.Skills = [new("Примеры", Path.Combine(at, "Скиллы"))]; s.WantHeading = WantFormat.Usual; s.Mode = WriteMode.Real;
    }

    public static void Sort(IEnumerable<Entry> entries, TopicStore store)
    {
        foreach (var e in entries.Where(e => e.Skill is null))
            if (Topics.FirstOrDefault(t => e.Title.StartsWith(t.Start)) is { Topic: { } topic }) store.SetTopic(e, topic);
    }
}

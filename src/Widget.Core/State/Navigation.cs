using Widget.Core.Model;

namespace Widget.Core.State;

/// Что открыто: раздел → направление → запись. На каждом шаге не больше одного.
public sealed record Navigation(string? Section = null, string? Topic = null, string? Entry = null)
{
    public static readonly Navigation Closed = new();

    static string? Only(Board b, string? section) =>
        b.Sections.FirstOrDefault(s => s.Id == section) is { Topics.Count: 1 } s ? s.Topics[0].Name : null;

    public Navigation ToSection(Board b, string id) => id == Section ? Closed : new(id, Only(b, id));
    public Navigation ToTopic(string section, string topic) => section == Section && topic == Topic ? new(section) : new(section, topic);
    public Navigation ToEntry(string id) => this with { Entry = id };

    public Navigation Back(Board b) =>
        Entry != null ? this with { Entry = null } : Topic != null && Only(b, Section) == null ? new(Section) : Closed;

    /// После обновления файлов: закрывает только то, чего больше нет.
    public Navigation Fit(Board b)
    {
        if (b.Sections.FirstOrDefault(s => s.Id == Section) is not { } s) return Closed;
        if (Entry != null && s.Topics.FirstOrDefault(t => t.Items.Any(i => i.Id == Entry)) is { } home) return new(Section, home.Name, Entry);
        return new(Section, s.Topics.Any(t => t.Name == Topic) ? Topic : Only(b, Section));
    }
}

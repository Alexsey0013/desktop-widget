using Widget.App.Graphics;
using Widget.App.Looks.Dna;
using Widget.App.Looks.Tree;
using Widget.App.Looks.Sphere;
using Widget.Core.Layout;

namespace Widget.App.Looks;

/// Рисует кадр облика. Создаётся заново вместе с видеоустройством и при смене размера или расцветки.
public interface IPainter : IDisposable
{
    /// Готовит картинки, которых ещё нет в видеопамяти. Вызывается до начала кадра.
    void Prepare();
    void Draw();
}

/// Готовый облик: название в настройках, его расцветки, расстановка и рисование.
sealed record LookInfo(LookKind Kind, string Name, (string Text, SkinKind Skin)[] Skins, Func<Func<string, float>, ILook> Layout, Func<GpuSurface, ILook, TextFactory, IPainter> Painter);

/// Все готовые облики. Новый облик – одна запись здесь и свои файлы рядом, общая часть не меняется.
static class LookRegistry
{
    public static readonly LookInfo[] All =
    [
        new(LookKind.Dna, "ДНК",
            [("Кристалл", SkinKind.Crystal), ("Додекаэдр", SkinKind.Dodecahedron), ("Октаэдр", SkinKind.Octahedron), ("Организм", SkinKind.Organism), ("Шестерёнки", SkinKind.Gears)],
            measure => new DnaLayout(measure), (surface, look, text) => new DnaRenderer(surface, (DnaLayout)look, text)),
        new(LookKind.Tree, "Древо", [("Нейро", SkinKind.Neuro), ("Микросхема", SkinKind.Chip), ("Янтарь", SkinKind.Amber),
             ("Сакура", SkinKind.Sakura), ("Осень", SkinKind.Autumn), ("Лес", SkinKind.Forest), ("Иней", SkinKind.Frost), ("Аврора", SkinKind.Aurora)],
            measure => new TreeLayout(measure), (surface, look, text) => new TreeRenderer(surface, (TreeLayout)look, text)),
        new(LookKind.Sphere, "Сфера", [("Коллайдер", SkinKind.Collider), ("Золото и стекло", SkinKind.GoldGlass)],
            measure => new SphereLayout(measure), (surface, look, text) => new SphereRenderer(surface, (SphereLayout)look, text)),
    ];

    /// Облик, который ещё не готов, заменяет первый.
    public static LookInfo Find(LookKind kind) => All.FirstOrDefault(l => l.Kind == kind) ?? All[0];

    /// Расцветка облика. Чужая или неизвестная становится первой из его собственных.
    public static SkinKind Skin(LookInfo look, Widget.Core.State.Settings s) => s.SkinOf(look.Kind) is { } k && look.Skins.Any(x => x.Skin == k) ? k : look.Skins[0].Skin;
}

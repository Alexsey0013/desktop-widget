using Widget.Core.Model;
using Widget.Core.State;

namespace Widget.Core.Layout;

public enum HitKind { Body, Section, Topic, NewTopic, Entry, Sun, Gear, List, Wake }
/// Место, на которое можно нажать. Прямоугольник в единицах Windows от угла окна.
public sealed record Hit(HitKind Kind, Box Box, string? Section = null, string? Topic = null, string? Entry = null)
{
    /// Табличка с названием. Соседние орбиты перекрываются, а нажатие на название всегда значит именно его.
    public Box? Plate { get; init; }
    /// Место – овал, вписанный в Box, а не весь прямоугольник. Углы пропускают нажатия на рабочий стол.
    public bool Round { get; init; }
    public bool Covers(float x, float y)
    {
        if (!Round) return Box.Contains(x, y);
        float dx = (x - Box.X - Box.W / 2) / (Box.W / 2), dy = (y - Box.Y - Box.H / 2) / (Box.H / 2);
        return dx * dx + dy * dy <= 1;
    }
}

public readonly record struct Box(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public bool Contains(float x, float y) => x >= X && x <= Right && y >= Y && y <= Bottom;
    public bool Overlaps(Box o) => X < o.Right - .5f && o.X < Right - .5f && Y < o.Bottom - .5f && o.Y < Bottom - .5f;
}

/// Сколько места на мониторе слева и справа от середины закрытой фигуры, и высота фигуры.
public readonly record struct Space(float Left, float Right, float Height);

/// Запись, которую тащат мышью. Место в единицах Windows от угла окна.
public sealed record Drag(string Entry, string Title, int Color, float X, float Y);

/// Что светит над фигурой. Нажатие в любом случае открывает поле для мысли.
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StarKind>))]
public enum StarKind { Sun, BlackHole }

/// Форма всего виджета. Какие из них готовы, знает список обликов в программе.
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<LookKind>))]
public enum LookKind { Dna, Tree, Sphere }

/// Размеры облика в единицах Windows: ширина закрытой фигуры, половина окна вместе с подписями, высота и полоска для пометки под фигурой.
public sealed record LookSize(float FigureWidth, float HalfWidth, float MinHeight, float MaxHeight, float NoteHeight);

/// Из чего сложена фигура ДНК, затем расцветки древа и сферы.
[System.Text.Json.Serialization.JsonConverter(typeof(SkinNames))]
public enum SkinKind { Crystal, Organism, Dodecahedron, Octahedron, Gears, Neuro, Chip, Amber, Sakura, Autumn, Forest, Frost, Aurora, Collider, GoldGlass }

/// Вид, которого больше нет (была «Латунь»), становится кристаллом: из-за него нельзя терять остальные настройки.
sealed class SkinNames : System.Text.Json.Serialization.JsonConverter<SkinKind>
{
    public override SkinKind Read(ref System.Text.Json.Utf8JsonReader r, Type t, System.Text.Json.JsonSerializerOptions o)
    {
        if (r.TokenType != System.Text.Json.JsonTokenType.String) throw new System.Text.Json.JsonException();
        return Enum.TryParse<SkinKind>(r.GetString(), out var k) && Enum.IsDefined(k) ? k : SkinKind.Crystal;
    }
    public override void Write(System.Text.Json.Utf8JsonWriter w, SkinKind k, System.Text.Json.JsonSerializerOptions o) => w.WriteStringValue(k.ToString());
}

/// Note – пометка под фигурой, например «Пробный режим». CanWrite – записывать можно, значит солнце светит.
public sealed record LookInput(Board Board, Navigation Nav, Hit? Hover, Space Space, string? Note = null, bool CanWrite = false, Drag? Drag = null, StarKind Star = StarKind.Sun, bool Writing = false, bool Asleep = false);

/// Облик: рисует и отвечает, что под мышью. Что открыто, решает не он.
public interface ILook
{
    /// Продвигает движение. true – ещё не успокоилось и нужен следующий кадр.
    bool Advance(LookInput input, float seconds);
    void Scroll(float steps, bool overEntries);
    IReadOnlyList<Hit> Hits { get; }
    /// Куда поставить карточку: край фигуры и сторона.
    (float X, int Side) CardPlace { get; }
    LookSize Size { get; }
    /// Место, нажатие на которое будит спящую фигуру. Окно спящей фигуры узкое, шириной FigureWidth.
    Hit WakePlace { get; }
    /// Что под точкой. Список нажатий приходит снаружи: его снимок держит окно.
    Hit? HitAt(IReadOnlyList<Hit> hits, float x, float y);
    /// Куда упадёт запись из этого раздела: тема, «плюс», другой раздел или никуда.
    Hit? DropPlace(IReadOnlyList<Hit> hits, float x, float y, string section);
}

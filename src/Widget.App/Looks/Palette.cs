using System.Numerics;
using Widget.Core.Layout;

namespace Widget.App.Looks;

/// Цвета всех обликов для каждого вида. Порядок цветов один и тот же, поэтому тема не теряет свой цвет, а меняет оттенок.
static class Palette
{
    public static readonly Vector3 Ink = new(.88f, .92f, .97f), Hull = new(.045f, .07f, .12f);

    public const int FirstTopic = 6;
    /// 0 – верх спирали, 1–5 разделы, 6–11 направления.
    /// Многогранники светятся теми же цветами, что и кристалл.
    static readonly Dictionary<SkinKind, Vector3[]> Skins = new()
    {
        [SkinKind.Crystal] =
        [
            Ink, new(1, .73f, .2f), new(.33f, .45f, 1), new(.2f, .8f, 1), new(.22f, .88f, .45f), new(1, .3f, .66f),
            new(1, .73f, .2f), new(.2f, .72f, 1), new(.5f, .46f, 1), new(.42f, .9f, .36f), new(1, .38f, .56f), new(.16f, .88f, .74f),
        ],
        [SkinKind.Organism] =
        [
            new(.97f, .88f, .93f), new(1, .84f, .42f), new(.62f, .56f, 1), new(.36f, .74f, .95f), new(.5f, .88f, .66f), new(1, .56f, .78f),
            new(1, .8f, .4f), new(.38f, .74f, .95f), new(.7f, .58f, 1), new(.58f, .88f, .52f), new(1, .52f, .62f), new(.36f, .86f, .8f),
        ],
        // Древо: оттенки считаются от главного цвета по формуле наброска.
        [SkinKind.Neuro] =
        [
            new(1f, 0.373f, 0.824f), new(0.953f, 0.275f, 0.776f), new(0.263f, 0.969f, 0.588f), new(0.953f, 0.298f, 0.278f), new(0.953f, 0.875f, 0.278f), new(0.282f, 0.275f, 0.969f),
            new(0.953f, 0.275f, 0.776f), new(0.412f, 0.969f, 0.278f), new(0.263f, 0.969f, 0.761f), new(0.953f, 0.471f, 0.278f), new(0.263f, 0.365f, 0.969f), new(0.878f, 0.969f, 0.278f),
        ],
        [SkinKind.Chip] =
        [
            new(1f, 0.71f, 0.247f), new(0.969f, 0.702f, 0.263f), new(0.278f, 0.424f, 0.957f), new(0.722f, 0.969f, 0.263f), new(0.278f, 0.969f, 0.4f), new(0.969f, 0.275f, 0.706f),
            new(0.969f, 0.702f, 0.263f), new(0.278f, 0.89f, 0.957f), new(0.298f, 0.275f, 0.957f), new(0.541f, 0.969f, 0.263f), new(0.969f, 0.275f, 0.82f), new(0.278f, 0.969f, 0.573f),
        ],
        [SkinKind.Amber] =
        [
            new(1f, 0.51f, 0.212f), new(0.969f, 0.533f, 0.263f), new(0.278f, 0.588f, 0.957f), new(0.882f, 0.965f, 0.263f), new(0.302f, 0.965f, 0.263f), new(0.969f, 0.271f, 0.867f),
            new(0.969f, 0.533f, 0.263f), new(0.278f, 0.965f, 0.871f), new(0.278f, 0.412f, 0.957f), new(0.71f, 0.965f, 0.263f), new(0.945f, 0.271f, 0.957f), new(0.278f, 0.965f, 0.412f),
        ],
        [SkinKind.Sakura] = Tinted(new(.62f, .30f, .66f)),
        [SkinKind.Autumn] = Tinted(new(.93f, .27f, .20f)),
        [SkinKind.Forest] = Tinted(new(.80f, .60f, .30f)),
        [SkinKind.Frost] = Tinted(new(.42f, .62f, 1)),
        [SkinKind.Aurora] = Tinted(new(.60f, .34f, 1)),
        // Сфера: у каждого раздела своё кольцо, поэтому пять цветов разведены сильнее.
        [SkinKind.Collider] =
        [
            Ink, new(1, .42f, .10f), new(.16f, .38f, 1), new(.42f, .88f, 1), new(.10f, .95f, .62f), new(.80f, .24f, 1),
            new(1, .73f, .2f), new(.2f, .72f, 1), new(.5f, .46f, 1), new(.42f, .9f, .36f), new(1, .38f, .56f), new(.16f, .88f, .74f),
        ],
        [SkinKind.GoldGlass] =
        [
            new(1, .86f, .6f), new(1, .42f, .10f), new(.16f, .38f, 1), new(.42f, .88f, 1), new(.10f, .95f, .62f), new(.80f, .24f, 1),
            new(1, .73f, .2f), new(.2f, .72f, 1), new(.5f, .46f, 1), new(.42f, .9f, .36f), new(1, .38f, .56f), new(.16f, .88f, .74f),
        ],
    };
    /// Разделы и темы – цвета кристалла с лёгким оттенком ствола: они хорошо различимы при любой листве.
    static Vector3[] Tinted(Vector3 main) => [main, .. new Vector3[]
    {
        new(1, .73f, .2f), new(.33f, .45f, 1), new(.2f, .8f, 1), new(.22f, .88f, .45f), new(1, .3f, .66f),
        new(1, .73f, .2f), new(.2f, .72f, 1), new(.5f, .46f, 1), new(.42f, .9f, .36f), new(1, .38f, .56f), new(.16f, .88f, .74f),
    }.Select(c => Vector3.Lerp(c, main, .12f))];
    public static SkinKind Skin { get; private set; }
    public static Vector3[] All { get; private set; } = Skins[SkinKind.Crystal];
    public static void Use(SkinKind skin) { Skin = skin; All = Skins.GetValueOrDefault(skin) ?? Skins[SkinKind.Crystal]; }

    public static Vector3 Section(int s) => All[s + 1];
    public static int TopicIndex(int color) => FirstTopic + color % 6;
    public static Vector3 Topic(int color) => All[TopicIndex(color)];
}

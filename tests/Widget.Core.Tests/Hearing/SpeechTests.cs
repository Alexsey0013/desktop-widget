using System.Runtime.InteropServices;
using Widget.Core.Hearing;

namespace Widget.Core.Tests.Hearing;

public class SpeechTests
{
    static byte[] Tone(double seconds, double loud) =>
        MemoryMarshal.AsBytes(Enumerable.Range(0, (int)(Speech.Rate * seconds)).Select(i => (short)(Math.Sin(i * .1) * loud * 32767)).ToArray().AsSpan()).ToArray();

    [Theory]
    [InlineData("  Купить  штатив.\n Завтра. ", "Купить штатив. Завтра.")]
    [InlineData("[музыка] Проверка", "Проверка")]
    [InlineData("Записать идею. Продолжение следует...", "Записать идею.")]
    [InlineData("Субтитры сделал DimaTorzok", "")]
    [InlineData("У сериала продолжение следует из первой части", "У сериала продолжение следует из первой части")]
    [InlineData("Спасибо за просмотр моих планов", "Спасибо за просмотр моих планов")]
    public void Лишнее_убирается_а_своё_остаётся(string heard, string want) => Assert.Equal(want, Speech.Clean(heard));

    [Fact] public void Тишина_не_уходит_в_модель() { Assert.True(Speech.Silent(new byte[64000])); Assert.True(Speech.Silent([])); Assert.True(Speech.Silent(Tone(2, .002))); }
    [Fact] public void Тихий_голос_уходит() => Assert.False(Speech.Silent(Tone(.5, .03)));
    [Fact] public void Громкость_от_нуля_до_единицы() { Assert.Equal(0, Speech.Level([])); Assert.InRange(Speech.Level(Tone(1, 1)), .6f, .8f); }
}

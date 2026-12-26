using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Widget.App.Panels.Ui;

namespace Widget.App.Panels;

/// Первый запуск: показывать ещё нечего, предлагаем пример или свои файлы.
sealed class WelcomeWindow : Window
{
    public Action? Example, Own;

    public WelcomeWindow(string where)
    {
        Dress(this, "Виджет: первый запуск", 430);
        var line = Solid(90, 190, 240); var body = new StackPanel { Margin = new(20, 16, 20, 18) };
        body.Children.Add(new TextBlock { Text = "Привет! Здесь пока пусто", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ink });
        body.Children.Add(new TextBlock
        {
            Text = "Виджет показывает твои планы и заметки из обычных текстовых файлов. Всё хранится на этом компьютере, в интернет ничего не уходит.\n\nПроще всего начать с примера: виджет создаст папку с выдуманными записями, и на них видно, как всё работает.",
            Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 6),
        });
        body.Children.Add(new TextBlock { Text = "Папка: " + where, Foreground = Soft, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 12) });
        var row = new WrapPanel();
        void Add(string text, string tip, Action? act) { var b = Ui.Button(text, line, tip); b.Margin = new(0, 0, 8, 6); b.Click += (_, _) => { Close(); act?.Invoke(); }; row.Children.Add(b); }
        Add("Создать пример", "Новая папка с выдуманными записями", () => Example?.Invoke()); Add("Указать свои файлы", "Откроются настройки", () => Own?.Invoke()); Add("Позже", "Спрошу при следующем запуске", null);
        body.Children.Add(row);
        Content = new Border { Background = Back, BorderBrush = line, BorderThickness = new(1.4), CornerRadius = new(14), Child = body };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }
}

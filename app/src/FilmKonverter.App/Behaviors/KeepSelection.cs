using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FilmKonverter.App.Behaviors;

/// <summary>Strg+Klick und Strg+Leertaste wählen in einer Einzelauswahl den gewählten Eintrag ab: dann wäre kein Profil und kein Filter mehr gewählt.</summary>
public static class KeepSelection
{
    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) => e.Handled |= Deselects(s)));
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, e) => e.Handled |= e.Key == Key.Space && Deselects(s)));
    }

    private static bool Deselects(object sender) =>
        Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && sender is ListBoxItem { IsSelected: true } item
        && ItemsControl.ItemsControlFromItemContainer(item) is ListBox { SelectionMode: SelectionMode.Single };
}

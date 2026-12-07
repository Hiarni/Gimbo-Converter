using System.Windows;
using System.Windows.Controls;

namespace FilmKonverter.App.Controls;

/// <summary>
/// Ein Kasten, in dem mehrere Einstellungen als Zeilen mit Trennlinie untereinander stehen (wie in den Windows-Einstellungen
/// und im Gimbo Defragger). Jede SettingCard darin erbt <see cref="GroupedProperty"/> und zeichnet sich als Zeile.
/// </summary>
public sealed class SettingGroup : ItemsControl
{
    public static readonly DependencyProperty GroupedProperty =
        DependencyProperty.RegisterAttached("Grouped", typeof(bool), typeof(SettingGroup),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetGrouped(DependencyObject o) => (bool)o.GetValue(GroupedProperty);
    public static void SetGrouped(DependencyObject o, bool value) => o.SetValue(GroupedProperty, value);

    public SettingGroup() => SetValue(GroupedProperty, true);
}

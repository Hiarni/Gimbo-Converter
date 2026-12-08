using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FilmKonverter.App.Pages;

public partial class ProfilesPage
{
    public ProfilesPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Profiles;
    }

    // Das Menü ist ein eigener Fokusbereich: ein Feld mit „übernehmen beim Verlassen“ (AQ-Stärke, Dateitypen …) verliert
    // beim Öffnen nicht den Fokus, und das neue Profil würde gewählt, bevor die Eingabe im alten Profil ankommt.
    private void CommitPendingInput(object sender, RoutedEventArgs e)
    {
        var focused = FocusManager.GetFocusedElement(Window.GetWindow(this) ?? (DependencyObject)this) ?? Keyboard.FocusedElement;
        if (focused is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}

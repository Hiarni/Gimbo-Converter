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

    // Das Menü ist ein eigener Fokusbereich: ein Feld mit „übernehmen beim Verlassen“ verliert beim Öffnen den Fokus nicht, und das neue Profil würde vor seiner Eingabe gewählt.
    private void CommitPendingInput(object sender, RoutedEventArgs e)
    {
        var focused = FocusManager.GetFocusedElement(Window.GetWindow(this) ?? (DependencyObject)this) ?? Keyboard.FocusedElement;
        if (focused is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}

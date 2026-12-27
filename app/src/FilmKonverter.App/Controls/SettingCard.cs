using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace FilmKonverter.App.Controls;

/// <summary>Eine Einstellung als Zeile in einer <see cref="SettingGroup"/>.</summary>
public sealed class SettingCard : ContentControl
{
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(SymbolRegular), typeof(SettingCard), new PropertyMetadata(SymbolRegular.Empty));

    public static readonly DependencyProperty ToneProperty =
        DependencyProperty.Register(nameof(Tone), typeof(UiTone), typeof(SettingCard),
            new PropertyMetadata(UiTone.Neutral, (d, _) => ((SettingCard)d).UpdateIconColor()));

    public static readonly DependencyProperty WideProperty =
        DependencyProperty.Register(nameof(Wide), typeof(bool), typeof(SettingCard), new PropertyMetadata(false));

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public SymbolRegular Icon
    {
        get => (SymbolRegular)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Farbe des Symbols; Standard grau, eine Farbe nur, wenn das Symbol einen Zustand zeigt.</summary>
    public UiTone Tone
    {
        get => (UiTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    private FrameworkElement? _icon;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _icon = GetTemplateChild("Sym") as FrameworkElement;
        UpdateIconColor();
    }

    private void UpdateIconColor() =>
        _icon?.SetResourceReference(IconElement.ForegroundProperty,
            Tone == UiTone.Neutral ? "Text2" : UiTheme.Key(Tone));

    public bool Wide
    {
        get => (bool)GetValue(WideProperty);
        set => SetValue(WideProperty, value);
    }

    /// <summary>Hängt von der Einstellung darüber ab: eingerückt unter deren Schrift, ohne Symbol.</summary>
    public static readonly DependencyProperty SubProperty =
        DependencyProperty.Register(nameof(Sub), typeof(bool), typeof(SettingCard), new PropertyMetadata(false));

    public bool Sub
    {
        get => (bool)GetValue(SubProperty);
        set => SetValue(SubProperty, value);
    }
}

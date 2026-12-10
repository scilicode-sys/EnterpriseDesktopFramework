using System.Windows;
using System.Windows.Controls;

namespace Framework.WPF.Controls;

/// <summary>
/// Lie un <see cref="PasswordBox"/> à une propriété du ViewModel sans jamais
/// exposer <c>Password</c> en XAML : deux propriétés attachées font le pont.
/// </summary>
/// <remarks>
/// <para><c>Valeur</c> pousse la frappe vers le ViewModel et remet le champ à jour
/// quand le ViewModel le vide.</para>
/// <para><c>Jeton</c> est un compteur : chaque incrément efface le champ. C'est la
/// porte de sortie de l'écran quand il change de ligne — sans elle, le mot de passe
/// du compte précédent resterait affiché.</para>
/// </remarks>
public static class ChampSecret
{
    public static readonly DependencyProperty ValeurProperty = DependencyProperty.RegisterAttached(
        "Valeur",
        typeof(string),
        typeof(ChampSecret),
        new FrameworkPropertyMetadata(
            string.Empty,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            surValeurChangee));

    public static readonly DependencyProperty JetonProperty = DependencyProperty.RegisterAttached(
        "Jeton",
        typeof(int),
        typeof(ChampSecret),
        new PropertyMetadata(0, surJetonChange));

    private static readonly DependencyProperty BrancheProperty = DependencyProperty.RegisterAttached(
        "Branche",
        typeof(bool),
        typeof(ChampSecret),
        new PropertyMetadata(false));

    private static readonly DependencyProperty EcritureProperty = DependencyProperty.RegisterAttached(
        "Ecriture",
        typeof(bool),
        typeof(ChampSecret),
        new PropertyMetadata(false));

    public static string GetValeur(DependencyObject element) => (string)element.GetValue(ValeurProperty);

    public static void SetValeur(DependencyObject element, string valeur) => element.SetValue(ValeurProperty, valeur);

    public static int GetJeton(DependencyObject element) => (int)element.GetValue(JetonProperty);

    public static void SetJeton(DependencyObject element, int valeur) => element.SetValue(JetonProperty, valeur);

    private static void surValeurChangee(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not PasswordBox boite)
        {
            return;
        }

        brancher(boite);

        // Ne pas réécrire ce que la boîte vient d'envoyer : cela remettrait le
        // curseur au début à chaque frappe.
        if ((bool)boite.GetValue(EcritureProperty) || boite.Password == (string?)e.NewValue)
        {
            return;
        }

        boite.SetValue(EcritureProperty, true);
        boite.Password = (string?)e.NewValue ?? string.Empty;
        boite.SetValue(EcritureProperty, false);
    }

    private static void surJetonChange(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is PasswordBox boite)
        {
            boite.SetValue(EcritureProperty, true);
            boite.Password = string.Empty;
            boite.SetValue(EcritureProperty, false);
            SetValeur(boite, string.Empty);
        }
    }

    private static void brancher(PasswordBox boite)
    {
        if ((bool)boite.GetValue(BrancheProperty))
        {
            return;
        }

        boite.SetValue(BrancheProperty, true);

        boite.PasswordChanged += (_, _) =>
        {
            if ((bool)boite.GetValue(EcritureProperty))
            {
                return;
            }

            SetValeur(boite, boite.Password);
        };
    }
}

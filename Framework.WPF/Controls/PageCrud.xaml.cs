using System.Windows;
using System.Windows.Controls;

namespace Framework.WPF.Controls;

/// <summary>
/// Chrome standard d'un écran CRUD : en-tête, barre de recherche, grille paginée,
/// état et formulaire latéral. Le DataContext est un
/// <see cref="Framework.WPF.ViewModels.CrudViewModelBase{TEntite, TLigne}"/> ;
/// l'écran ne fournit que ses colonnes et les champs du formulaire.
/// </summary>
public partial class PageCrud : UserControl
{
    public PageCrud()
    {
        InitializeComponent();
    }

    /// <summary>Colonnes de la grille, déclarées par l'écran.</summary>
    public ColonneCrud[]? Colonnes
    {
        get => (ColonneCrud[]?)GetValue(ColonnesProperty);
        set => SetValue(ColonnesProperty, value);
    }

    public static readonly DependencyProperty ColonnesProperty = DependencyProperty.Register(
        nameof(Colonnes),
        typeof(ColonneCrud[]),
        typeof(PageCrud),
        new PropertyMetadata(null, (d, e) => ((PageCrud)d).construireColonnes()));

    /// <summary>Champs du formulaire : l'écran les écrit, le chrome les encadre.</summary>
    public object? ContenuFormulaire
    {
        get => GetValue(ContenuFormulaireProperty);
        set => SetValue(ContenuFormulaireProperty, value);
    }

    public static readonly DependencyProperty ContenuFormulaireProperty = DependencyProperty.Register(
        nameof(ContenuFormulaire),
        typeof(object),
        typeof(PageCrud),
        new PropertyMetadata(null));

    public string PlaceholderFiltre
    {
        get => (string)GetValue(PlaceholderFiltreProperty);
        set => SetValue(PlaceholderFiltreProperty, value);
    }

    public static readonly DependencyProperty PlaceholderFiltreProperty = DependencyProperty.Register(
        nameof(PlaceholderFiltre),
        typeof(string),
        typeof(PageCrud),
        new PropertyMetadata("Filtrer la liste"));

    public string TexteNouveau
    {
        get => (string)GetValue(TexteNouveauProperty);
        set => SetValue(TexteNouveauProperty, value);
    }

    public static readonly DependencyProperty TexteNouveauProperty = DependencyProperty.Register(
        nameof(TexteNouveau),
        typeof(string),
        typeof(PageCrud),
        new PropertyMetadata("Nouvelle ligne"));

    private void construireColonnes()
    {
        Grille.Columns.Clear();

        if (Colonnes is null)
        {
            return;
        }

        foreach (var colonne in Colonnes)
        {
            Grille.Columns.Add(colonne.Creer());
        }
    }
}

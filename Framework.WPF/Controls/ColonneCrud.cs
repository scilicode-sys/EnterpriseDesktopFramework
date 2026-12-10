using System.Windows.Data;
using System.Windows.Controls;

namespace Framework.WPF.Controls;

/// <summary>
/// Description d'une colonne de <see cref="PageCrud"/> : un en-tête, un chemin de
/// liaison et une largeur. Les écrans déclarent leurs colonnes en XAML, sans
/// reconstruire une <c>DataGrid</c> complète.
/// </summary>
public sealed class ColonneCrud
{
    public string Entete { get; set; } = string.Empty;

    public string Chemin { get; set; } = string.Empty;

    /// <summary>Largeur fixe, ignorée quand <see cref="Etoile"/> est vrai.</summary>
    public double Largeur { get; set; } = 150;

    /// <summary>La colonne prend l'espace restant.</summary>
    public bool Etoile { get; set; }

    /// <summary>Fabrique une colonne neuve : une <c>DataGridColumn</c> ne se partage pas entre deux grilles.</summary>
    public DataGridColumn Creer()
        => new DataGridTextColumn
        {
            Header = Entete,
            Binding = new Binding(Chemin),
            Width = Etoile
                ? new DataGridLength(1, DataGridLengthUnitType.Star)
                : new DataGridLength(Largeur),
        };
}

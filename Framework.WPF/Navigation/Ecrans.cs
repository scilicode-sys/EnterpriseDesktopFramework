using Framework.Core.Rbac;
using Framework.WPF.ViewModels;
using Framework.WPF.Views;

namespace Framework.WPF.Navigation;

/// <summary>
/// Un écran métier du produit, déclaré une seule fois : libellé du menu, glyphe
/// Segoe MDL2, ViewModel cible et permission requise. La vue se déduit du nom du
/// ViewModel (<c>ComptesViewModel</c> → <c>ComptesView</c>) ; une vue au nom
/// différent se passe en cinquième argument.
/// </summary>
/// <remarks>
/// Ce registre remplace les trois listes qui devaient rester d'accord à la main :
/// la DI (<c>AddTransient</c>), les <c>DataTemplate</c> de <c>App.xaml</c> et la
/// barre latérale du shell. Ajouter un écran = ajouter une ligne ici.
/// </remarks>
public sealed record EcranMetier(
    string Libelle,
    string Glyphe,
    Type ViewModelType,
    string? DroitRequis = null,
    Type? VueType = null)
{
    /// <summary>Vue qui porte ce ViewModel : déclarée, ou trouvée par convention de nom.</summary>
    public Type Vue => VueType ?? VueParConvention();

    private Type VueParConvention()
    {
        const string SuffixeModele = "ViewModel";
        const string SuffixeVue = "View";

        var nom = ViewModelType.Name;

        if (!nom.EndsWith(SuffixeModele, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Écran « {Libelle} » : {ViewModelType.Name} ne finit pas par {SuffixeModele}. "
                + "Déclarez sa vue dans le cinquième argument du registre.");
        }

        var nomVue = nom[..^SuffixeModele.Length] + SuffixeVue;
        var espaceVue = (ViewModelType.Namespace ?? string.Empty).Replace(".ViewModels", ".Views", StringComparison.Ordinal);
        var vue = ViewModelType.Assembly.GetType($"{espaceVue}.{nomVue}", throwOnError: false);

        return vue ?? throw new InvalidOperationException(
            $"Écran « {Libelle} » : aucune vue {espaceVue}.{nomVue} dans l'assembly. "
            + "Créez-la ou déclarez la vraie vue dans le cinquième argument du registre.");
    }
}

/// <summary>
/// Le registre des écrans du produit, dans l'ordre du menu latéral. La composition
/// root enregistre chaque ViewModel dans la DI, installe son <c>DataTemplate</c>
/// et le shell construit sa barre depuis cette même liste.
/// </summary>
public static class Ecrans
{
    public static IReadOnlyList<EcranMetier> Tous { get; } = new[]
    {
        new EcranMetier("Tableau de bord", "\uE80F", typeof(DashboardViewModel)),

        // <demo>
        new EcranMetier("Exemples", "\uE75D", typeof(ExempleViewModel), Droits.ExemplesConsulter),
        // </demo>

        new EcranMetier("Comptes", "\uE756", typeof(ComptesViewModel), Droits.ComptesConsulter),
        new EcranMetier("Rôles et permissions", "\uE763", typeof(DroitsViewModel), Droits.DroitsConsulter),

        // EF-12 : réglages du poste. Un rôle qui ne tient que « parametres.consulter »
        // ouvre l'écran en lecture ; les boutons restent grisés par leurs droits.
        new EcranMetier(
            "Paramétrage", "\uE713", typeof(ParametresPosteViewModel), Droits.ParametresConsulter,
            typeof(ParametresView)),
    };
}

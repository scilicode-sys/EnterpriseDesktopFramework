using System.Windows;
using Framework.Core.Rbac;
using Framework.WPF.Navigation;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// Le registre des écrans est désormais la seule liste : la DI, les DataTemplate
/// et le menu se construisent dessus. S'il ment (vue absente, libellé doublé),
/// l'application casse au démarrage — donc au premier test qui lit le registre.
/// </summary>
public class EcransTests
{
    [Fact]
    public void ChaqueEcran_TrouveSaVue_ParConventionOuDeclaree()
    {
        Assert.NotEmpty(Ecrans.Tous);

        foreach (var ecran in Ecrans.Tous)
        {
            Assert.True(
                typeof(FrameworkElement).IsAssignableFrom(ecran.Vue),
                $"{ecran.Libelle} : {ecran.Vue.FullName} n'est pas une vue WPF.");
        }
    }

    [Fact]
    public void Registre_LibellesEtCiblesSontUniques()
    {
        Assert.Equal(
            Ecrans.Tous.Count,
            Ecrans.Tous.Select(ecran => ecran.Libelle).Distinct(StringComparer.Ordinal).Count());

        Assert.Equal(
            Ecrans.Tous.Count,
            Ecrans.Tous.Select(ecran => ecran.ViewModelType).Distinct().Count());
    }

    [Fact]
    public void PremierEcran_LeTableauDeBord_SansPermission()
    {
        var premier = Ecrans.Tous[0];

        Assert.Equal("Tableau de bord", premier.Libelle);
        Assert.Null(premier.DroitRequis);
    }

    [Fact]
    public void ChaqueEcranProtege_EstOuvrableParAuMoinsUnRole()
    {
        var matrice = MatriceParDefaut.Creer();

        foreach (var ecran in Ecrans.Tous.Where(e => e.DroitRequis is not null))
        {
            Assert.True(
                matrice.Roles.Any(role => matrice.EstAccordee(role.Cle, ecran.DroitRequis!)),
                $"{ecran.Libelle} : aucune rôle ne tient « {ecran.DroitRequis} », l'écran est mort.");
        }
    }
}

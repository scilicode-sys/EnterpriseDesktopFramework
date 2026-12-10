using System.IO;
using Framework.Core.Produit;
using Framework.Data.Postgres;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// L'identité du produit vient de <c>produit.json</c> : un renommage ne doit
/// toucher qu'un fichier. Ces tests tiennent les deux moitiés ensemble — le
/// fichier lu à l'exécution et le nom de l'assembly posé par
/// <c>Directory.Build.props</c> — et vérifient que le canal de synchro reste une
/// constante unique, celle que les triggers écrivent.
/// </summary>
public sealed class ProduitIdentiteTests
{
    [Fact]
    public void ProduitJson_EstTrouveALaRacineDuDepot()
    {
        Assert.NotNull(ProduitIdentite.CheminFichier);
        Assert.EndsWith(ProduitIdentite.NomFichier, ProduitIdentite.CheminFichier, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NomDuProduit_EstCeluiDeLAssembly()
    {
        // Les deux moitiés de l'identité : produit.json à l'exécution,
        // Directory.Build.props à la compilation. Un renommage partiel casse ici.
        Assert.Equal(ProduitIdentite.Courant.Nom, typeof(Framework.WPF.App).Assembly.GetName().Name);
    }

    [Fact]
    public void ChampsDIdentite_SontRenseignes()
    {
        var produit = ProduitIdentite.Courant;

        Assert.False(string.IsNullOrWhiteSpace(produit.Titre));
        Assert.False(string.IsNullOrWhiteSpace(produit.Editeur));
        Assert.False(string.IsNullOrWhiteSpace(produit.BaseParDefaut));
        Assert.False(string.IsNullOrWhiteSpace(produit.CleLicence));

        // Le nom sert de dossier : aucun caractère interdit ne doit y entrer.
        Assert.DoesNotContain(produit.Nom, c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0);
    }

    [Fact]
    public void CanalDeSynchro_EstUneConstanteUnique()
    {
        Assert.Equal("framework_sync", SyncNotifySql.CanalParDefaut);

        // Le trigger et l'écouteur doivent parler du même canal : c'est
        // exactement ce que le réglage par poste avait cassé.
        Assert.Contains(SyncNotifySql.CanalParDefaut, SyncNotifySql.FonctionTrigger(), StringComparison.Ordinal);
        Assert.Contains(
            SyncNotifySql.CanalParDefaut,
            SyncNotifySql.Script(SyncNotifySql.CanalParDefaut, new[] { "Comptes" }),
            StringComparison.Ordinal);
    }
}

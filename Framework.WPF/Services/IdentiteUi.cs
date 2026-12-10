using Framework.Core.Produit;

namespace Framework.WPF.Services;

/// <summary>
/// Titres de fenêtres, lus dans <c>produit.json</c>. Les vues les prennent par
/// <c>{x:Static}</c> : aucun titre de produit n'est recopié en XAML, un renommage
/// ne touche donc qu'un fichier.
/// </summary>
public static class IdentiteUi
{
    public static string Titre => ProduitIdentite.Courant.Titre;

    /// <summary>Sous-titre de l'écran de connexion.</summary>
    public static string SousTitre => $"{Titre} — socle de démarrage générique.";

    public static string TitreConnexion => $"Connexion — {Titre}";

    public static string TitreConfigurationReseau => $"Configuration réseau — {Titre}";
}

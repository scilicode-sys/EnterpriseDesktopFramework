using System.Text.Json;

namespace Framework.Core.Produit;

/// <summary>
/// Identité du produit dérivé, lue dans <c>produit.json</c> : c'est le seul
/// endroit qui décide du nom de l'installation (dossier <c>%LocalAppData%</c> et
/// <c>%AppData%</c>), des titres de fenêtres, de l'éditeur, du nom de base
/// proposé par l'assistant réseau et de la clé HMAC de licence.
/// </summary>
/// <remarks>
/// Le fichier est cherché à côté de l'exécutable, puis en remontant jusqu'à la
/// racine du dépôt : la même identité sert donc à l'application publiée et à
/// l'outillage <c>dotnet ef</c>, qui tourne dans la sortie de
/// <c>Framework.Data</c>. La variable <c>FRAMEWORK_PRODUIT</c> force un autre
/// fichier (tests, plusieurs produits dans un même dossier).
/// Aucun repli n'est recopié ailleurs : la valeur par défaut ci-dessous est le
/// seul filet, et elle ne sert que si aucun <c>produit.json</c> n'est lisible.
/// </remarks>
public sealed record ProduitIdentite
{
    /// <summary>Nom du fichier, à la racine du dépôt et copié dans chaque sortie.</summary>
    public const string NomFichier = "produit.json";

    /// <summary>Variable qui impose un autre fichier d'identité (chemin ou dossier).</summary>
    public const string VariableFichier = "FRAMEWORK_PRODUIT";

    private const int ProfondeurRecherche = 8;

    private static readonly JsonSerializerOptions Lecture = new(JsonSerializerDefaults.Web);

    /// <summary>Nom de l'installation : nom du dossier de réglages, du journal et de l'assembly.</summary>
    public string Nom { get; init; } = "FrameworkDemo";

    /// <summary>Titre affiché dans les barres de fenêtres.</summary>
    public string Titre { get; init; } = "Framework Desktop";

    /// <summary>Éditeur du produit, repris dans les métadonnées et les documents.</summary>
    public string Editeur { get; init; } = "Framework";

    /// <summary>Nom de base proposé par l'assistant réseau au premier lancement.</summary>
    public string BaseParDefaut { get; init; } = "Framework_Test";

    /// <summary>Clé HMAC du produit. Vide : le module licence n'est pas enregistré.</summary>
    public string CleLicence { get; init; } = string.Empty;

    /// <summary>Identité du produit courant, chargée une fois par processus.</summary>
    public static ProduitIdentite Courant => Porteur.Instance;

    /// <summary>Fichier réellement lu ; <c>null</c> si le filet interne a servi.</summary>
    public static string? CheminFichier => Porteur.Chemin;

    private static ProduitIdentite Charger()
    {
        foreach (var chemin in Candidats())
        {
            try
            {
                if (!File.Exists(chemin))
                {
                    continue;
                }

                var identite = JsonSerializer.Deserialize<ProduitIdentite>(File.ReadAllText(chemin), Lecture);

                if (identite is null || string.IsNullOrWhiteSpace(identite.Nom))
                {
                    continue;
                }

                Porteur.Chemin = chemin;
                return identite with { Nom = NomDeDossier(identite.Nom) };
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // Fichier absent, verrouillé ou cabossé : la recherche continue,
                // le poste démarre sur le filet interne plutôt que de mourir.
            }
        }

        return new ProduitIdentite();
    }

    private static IEnumerable<string> Candidats()
    {
        var impose = Environment.GetEnvironmentVariable(VariableFichier);

        if (!string.IsNullOrWhiteSpace(impose))
        {
            yield return Directory.Exists(impose) ? Path.Combine(impose, NomFichier) : impose;
        }

        var repertoire = new DirectoryInfo(AppContext.BaseDirectory);

        for (var niveau = 0; niveau < ProfondeurRecherche && repertoire is not null; niveau++)
        {
            yield return Path.Combine(repertoire.FullName, NomFichier);
            repertoire = repertoire.Parent;
        }
    }

    /// <summary>Un nom de dossier ne porte ni séparateur ni caractère interdit.</summary>
    private static string NomDeDossier(string nom)
    {
        var interdits = Path.GetInvalidFileNameChars();
        var propre = new string(nom.Trim().Where(c => Array.IndexOf(interdits, c) < 0).ToArray());

        return string.IsNullOrWhiteSpace(propre) ? "Application" : propre;
    }

    /// <summary>
    /// Porteur de l'instance : une seule lecture par processus. <c>Instance</c>
    /// est déclaré avant <c>Chemin</c> pour que le chargement l'écrive avant que
    /// la valeur par défaut du champ ne prenne sa place.
    /// </summary>
    private static class Porteur
    {
        internal static readonly ProduitIdentite Instance = Charger();

        internal static string? Chemin;
    }
}

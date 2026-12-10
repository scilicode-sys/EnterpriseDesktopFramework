using System.Globalization;
using System.Text;

namespace Framework.Core.Data;

/// <summary>
/// Comparaison de texte pour une recherche d'écran : « Eleve », « élève » et
/// « ELEVE » se cherchent de la même façon.
/// </summary>
/// <remarks>
/// Sur PostgreSQL la comparaison se fait en base (<c>unaccent</c> + <c>ILIKE</c>) ;
/// cette classe donne la même règle quand la requête s'exécute en mémoire
/// (tests, cache local), pour que l'écran ne change pas de comportement selon
/// le fournisseur.
/// </remarks>
public static class RechercheTexte
{
    /// <summary>« Bêta » devient « Beta » : les diacritiques tombent, la lettre reste.</summary>
    public static string SansAccents(string? texte)
    {
        if (string.IsNullOrEmpty(texte))
        {
            return string.Empty;
        }

        var decompose = texte.Normalize(NormalizationForm.FormD);
        var propre = new StringBuilder(decompose.Length);

        foreach (var caractere in decompose)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark)
            {
                propre.Append(caractere);
            }
        }

        return propre.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Forme de comparaison : sans accents, en minuscules, sans espaces aux bords.</summary>
    public static string Normaliser(string? texte)
        => SansAccents(texte).Trim().ToLowerInvariant();

    /// <summary>Vrai si <paramref name="texte"/> contient <paramref name="filtre"/>, casse et accents ignorés.</summary>
    public static bool Contient(string? texte, string? filtre)
        => Normaliser(texte).Contains(Normaliser(filtre), StringComparison.Ordinal);
}

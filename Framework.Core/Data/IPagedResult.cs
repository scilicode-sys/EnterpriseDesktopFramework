namespace Framework.Core.Data;

/// <summary>
/// Une tranche de résultats : les lignes de la page demandée, le total de la
/// requête <b>avant</b> découpage, et la position courante. L'écran n'a pas à
/// deviner s'il reste une page : il lit <see cref="ASuivante"/>.
/// </summary>
/// <remarks>
/// <see cref="Total"/> vient d'un <c>COUNT</c> sur la même requête filtrée :
/// une liste paginée qui affiche « 25 lignes » sans le total ment à l'exploitant
/// sur ce qu'il ne voit pas.
/// </remarks>
public interface IPagedResult<out T>
{
    IReadOnlyList<T> Items { get; }

    /// <summary>Page courante, à partir de 1.</summary>
    int Page { get; }

    int TaillePage { get; }

    /// <summary>Nombre de lignes qui correspondent, toutes pages confondues.</summary>
    int Total { get; }

    /// <summary>Nombre de pages ; 0 quand la requête ne ramène rien.</summary>
    int Pages { get; }

    bool APrecedente { get; }

    bool ASuivante { get; }
}

/// <summary>Résultat paginé immuable : une page hors bornes est ramenée dans la plage réelle.</summary>
public sealed class PagedResult<T> : IPagedResult<T>
{
    public PagedResult(IReadOnlyList<T> items, int page, int taillePage, int total)
    {
        Items = items;
        TaillePage = Math.Max(1, taillePage);
        Total = Math.Max(0, total);
        Pages = Total == 0 ? 0 : (Total + TaillePage - 1) / TaillePage;

        // Demander la page 5 d'une liste qui n'en a plus que 2 n'est pas une panne :
        // c'est le résultat d'une suppression faite ailleurs. On rend la dernière.
        Page = Math.Clamp(page, 1, Math.Max(1, Pages));
    }

    public IReadOnlyList<T> Items { get; }

    public int Page { get; }

    public int TaillePage { get; }

    public int Total { get; }

    public int Pages { get; }

    public bool APrecedente => Page > 1;

    public bool ASuivante => Page < Pages;

    public static PagedResult<T> Vide(int taillePage = PagedRequete<object>.TailleParDefaut)
        => new(Array.Empty<T>(), 1, taillePage, 0);
}

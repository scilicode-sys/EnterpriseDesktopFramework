using System.Linq.Expressions;

namespace Framework.Core.Data;

/// <summary>
/// Ce qu'un écran de liste demande au dépôt : une page, un filtre texte, un tri.
/// Le filtre ne passe jamais par « charge tout puis trie en mémoire » — les
/// champs sont traduits en SQL, le découpage aussi.
/// </summary>
/// <remarks>
/// <see cref="ChampsFiltrables"/> est une liste d'expressions de propriété :
/// un écran choisit les colonnes que l'exploitant peut chercher, le dépôt
/// compose le <c>OR</c> et l'échappement <c>LIKE</c>.
/// </remarks>
public sealed class PagedRequete<T> where T : class
{
    /// <summary>25 lignes : une page lisible sans ascenseur, un aller-retour raisonnable.</summary>
    public const int TailleParDefaut = 25;

    /// <summary>Au-delà, la page n'est plus une page : c'est un export déguisé.</summary>
    public const int TailleMaximale = 200;

    public int Page { get; init; } = 1;

    public int TaillePage { get; init; } = TailleParDefaut;

    /// <summary>Texte cherché, insensible à la casse et aux accents.</summary>
    public string? Filtre { get; init; }

    /// <summary>Colonnes texte interrogées par <see cref="Filtre"/>, en <c>OR</c>.</summary>
    public IReadOnlyList<Expression<Func<T, string?>>> ChampsFiltrables { get; init; }
        = Array.Empty<Expression<Func<T, string?>>>();

    /// <summary>Restriction fixe de l'écran (une catégorie, un site), appliquée avant tout.</summary>
    public Expression<Func<T, bool>>? Predicat { get; init; }

    /// <summary>Tri serveur : sans lui, l'ordre dépend du serveur et change entre deux pages.</summary>
    public Func<IQueryable<T>, IOrderedQueryable<T>>? Tri { get; init; }
}

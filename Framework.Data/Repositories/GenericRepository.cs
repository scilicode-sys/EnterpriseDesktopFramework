using System.Linq.Expressions;
using Framework.Core.Data;
using Framework.Core.Domain;
using Framework.Data.Recherche;
using Microsoft.EntityFrameworkCore;

namespace Framework.Data.Repositories;

/// <summary>
/// Dépôt EF Core branché sur un DbSet. Aucune sauvegarde ici : l'Unit of Work
/// décide du moment du SaveChanges, la requête reste exprimable via Query().
/// </summary>
public class GenericRepository<TEntity> : IGenericRepository<TEntity>
    where TEntity : class, IEntity
{
    protected readonly DbContext Context;
    protected DbSet<TEntity> Set => Context.Set<TEntity>();

    private bool? _estPostgres;

    /// <summary>
    /// Le fournisseur décide de la traduction du filtre : <c>unaccent</c> + <c>ILIKE</c>
    /// sur PostgreSQL, comparaison mémoire ailleurs (tests InMemory). Lu une fois.
    /// </summary>
    protected bool EstPostgres => _estPostgres ??=
        (Context.Database.ProviderName ?? string.Empty).Contains("Npgsql", StringComparison.OrdinalIgnoreCase);

    public GenericRepository(DbContext context)
    {
        Context = context;
    }

    public virtual async Task<TEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await Set.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public virtual async Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default)
        => await Set.ToListAsync(cancellationToken);

    public virtual async Task<IReadOnlyList<TEntity>> FindAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
        => await Set.Where(predicate).ToListAsync(cancellationToken);

    public virtual async Task<IPagedResult<TEntity>> PagedAsync(
        PagedRequete<TEntity> requete,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, requete.Page);
        var taille = Math.Clamp(requete.TaillePage, 1, PagedRequete<TEntity>.TailleMaximale);
        var source = Set.AsNoTracking();

        if (requete.Predicat is not null)
        {
            source = source.Where(requete.Predicat);
        }

        if (!string.IsNullOrWhiteSpace(requete.Filtre) && requete.ChampsFiltrables.Count > 0)
        {
            source = source.Where(FiltreTexte.Contient(requete.ChampsFiltrables, requete.Filtre!, EstPostgres));
        }

        var total = await source.CountAsync(cancellationToken);

        if (total == 0)
        {
            return new PagedResult<TEntity>(Array.Empty<TEntity>(), page, taille, 0);
        }

        // Une page hors bornes est ramenée sur la dernière AVANT le découpage :
        // demander la page 9 d'une liste qui n'en a plus que 2 doit rendre les
        // 5 dernières lignes, pas un écran vide avec « page 2 / 2 ».
        var pages = (total + taille - 1) / taille;
        var pageReelle = Math.Min(page, pages);

        // Tri par défaut : la clé. Stable, donc deux pages ne se chevauchent pas,
        // même quand le tri demandé par l'écran laisse des égalités.
        var ordonnee = requete.Tri is not null ? requete.Tri(source) : source.OrderBy(e => e.Id);

        var items = await ordonnee
            .Skip((pageReelle - 1) * taille)
            .Take(taille)
            .ToListAsync(cancellationToken);

        return new PagedResult<TEntity>(items, pageReelle, taille, total);
    }

    public virtual IQueryable<TEntity> Query() => Set.AsNoTracking();

    public virtual async Task AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        => await Set.AddAsync(entity, cancellationToken);

    public virtual void Update(TEntity entity) => Set.Update(entity);

    public virtual void Remove(TEntity entity) => Set.Remove(entity);
}

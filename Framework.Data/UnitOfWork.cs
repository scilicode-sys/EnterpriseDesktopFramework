using System.Collections.Concurrent;
using Framework.Core.Data;
using Framework.Core.Domain;
using Framework.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Framework.Data;

/// <summary>
/// Unit of Work générique : un contexte privé créé par la fabrique, des dépôts
/// à la demande, une frontière d'écriture unique (SaveChanges ou transaction).
/// Réservé Transient dans la DI : jamais deux écrans ne partagent le même contexte.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly FrameworkDbContext _context;
    private readonly ConcurrentDictionary<Type, object> _repositories = new();
    private bool _disposed;

    public UnitOfWork(IDbContextFactory<FrameworkDbContext> contextFactory)
    {
        _context = contextFactory.CreateDbContext();
    }

    public IGenericRepository<TEntity> Repository<TEntity>() where TEntity : class, IEntity
    {
        if (_repositories.TryGetValue(typeof(TEntity), out var existant))
        {
            return (IGenericRepository<TEntity>)existant;
        }

        var depot = new GenericRepository<TEntity>(_context);
        _repositories[typeof(TEntity)] = depot;
        return depot;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw TraduireConflit(ex);
        }
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        // CreateExecutionStrategy rend la transaction compatible avec
        // EnableRetryOnFailure : sans lui, Npgsql lève une InvalidOperationException.
        var strategy = _context.Database.CreateExecutionStrategy();

        try
        {
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                await action(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // La transaction est déjà annulée par l'échec : rien n'est passé.
            throw TraduireConflit(ex);
        }
    }

    /// <summary>
    /// Le jeton de concurrence est une donnée de bas de page technique : ce que
    /// l'écran doit lire, c'est une phrase sur ce qui s'est passé entre deux postes.
    /// </summary>
    private static ConflitEntrePostesException TraduireConflit(DbUpdateConcurrencyException ex)
        => new(ex.Entries.Select(entrée => entrée.Entity.GetType().Name).Distinct().ToArray(), ex);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _context.Dispose();
        _disposed = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _context.DisposeAsync();
        _disposed = true;
    }
}

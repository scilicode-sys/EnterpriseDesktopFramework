using Framework.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Framework.Data.Services;

/// <summary>
/// Lit l'historique EF de la base du poste et renvoie les migrations en attente.
/// La question est posée à la base elle-même : un fichier de version local
/// mentirait dès qu'un autre poste a migré.
/// </summary>
public sealed class EtatBase : IEtatBase
{
    private readonly IDbContextFactory<FrameworkDbContext> _contextes;

    public EtatBase(IDbContextFactory<FrameworkDbContext> contextes) => _contextes = contextes;

    public async Task<IReadOnlyList<string>> MigrationsEnAttenteAsync(CancellationToken cancellationToken = default)
    {
        await using var contexte = await _contextes.CreateDbContextAsync(cancellationToken);

        var enAttente = await contexte.Database.GetPendingMigrationsAsync(cancellationToken);

        return enAttente.ToList();
    }
}

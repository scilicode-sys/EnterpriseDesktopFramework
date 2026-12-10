using Framework.Core.Auth;
using Framework.Core.Data;
using Framework.Core.Settings;
using Framework.Core.Sync;
using Framework.Core.Time;
using Framework.Data.Postgres;
using Framework.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.Data.Extensions;

/// <summary>Options d'installation du socle données.</summary>
public class FrameworkDataOptions
{
    /// <summary>Canal LISTEN/NOTIFY partagé par tous les postes du produit.</summary>
    public string SyncChannel { get; set; } = "framework_sync";

    /// <summary>
    /// Clé de réglage du canal : un changement fait depuis l'écran de paramétrage
    /// est relu au démarrage du poste, sinon il ne vaudrait que pour la session.
    /// </summary>
    public const string CleReglageCanal = "Sync.Channel";
}

public static class FrameworkDataServiceExtensions
{
    /// <summary>
    /// Enregistre le socle données : resolver de connexion, fabrique de contexte
    /// PostgreSQL résiliente, Unit of Work, service de session et écouteur de
    /// synchronisation. Un projet dérivé remplace FrameworkDbContext par le sien
    /// via la surcharge générique.
    /// </summary>
    public static IServiceCollection AddFrameworkData(
        this IServiceCollection services,
        Action<FrameworkDataOptions>? configure = null)
        => services.AddFrameworkData<FrameworkDbContext>(configure);

    /// <summary>Même enregistrement, avec le contexte propre au projet dérivé.</summary>
    public static IServiceCollection AddFrameworkData<TContext>(
        this IServiceCollection services,
        Action<FrameworkDataOptions>? configure = null)
        where TContext : FrameworkDbContext
    {
        var options = new FrameworkDataOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton<PostgresConnectionResolver>();

        // Surcharge (provider, builder) : le resolver est résolu depuis le
        // conteneur définitif, jamais via un BuildServiceProvider temporaire
        // qui dupliquerait les singletons.
        // L'audit est posé sur TOUTES les fabriques de contexte, y compris celles
        // d'un produit dérivé. Exige IHorloge (apporté par AddFrameworkCommon).
        //
        // La session est demandée PAR CHAQUE ÉCRITURE, jamais à la construction :
        // lier l'intercepteur au service de session en dur fermait une boucle dans
        // le graphe — intercepteur → session → fabrique de contexte → options EF →
        // intercepteur. Une telle boucle ne lève pas, elle ENDORT le poste : la
        // résolution ne revient jamais (mesurée hors dépôt, 25 s sans réponse, alors
        // que le même graphe sans ce lien se résout en une milliseconde).
        services.AddSingleton<AuditSaveChangesInterceptor>(provider => new AuditSaveChangesInterceptor(
            () => provider.GetRequiredService<IAuthService>().CurrentUser,
            provider.GetRequiredService<IHorloge>()));

        services.AddDbContextFactory<TContext>((provider, builder) =>
        {
            var connectionString = provider
                .GetRequiredService<PostgresConnectionResolver>()
                .ConnectionString;

            builder.UseNpgsql(connectionString, npgsql => npgsql
                .EnableRetryOnFailure(3, TimeSpan.FromSeconds(2), null)
                .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));

            builder.AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        // Passerelle pour un produit dérivé : lui n'enregistre que SON contexte,
        // mais la frontière d'écriture et le service de session du socle parlent le
        // contexte de base. Sans elle, AddFrameworkData<MesContexte> ne résout ni
        // IUnitOfWork ni IAuthService — le produit hérite d'écrans inutilisables.
        // Guardé sur typeof : enregistrée à l'identique sur FrameworkDbContext, la
        // passerelle se résoudrait elle-même, en boucle.
        if (typeof(TContext) != typeof(FrameworkDbContext))
        {
            services.AddSingleton<IDbContextFactory<FrameworkDbContext>>(provider =>
                new FabriqueContextePasserelle<TContext>(
                    provider.GetRequiredService<IDbContextFactory<TContext>>()));
        }

        services.AddTransient<IUnitOfWork, UnitOfWork>();

        // Singleton VOLONTAIRE : CurrentUser est l'état de session du poste, pas
        // celui d'une fenêtre. Transitoire, le shell singleton et la fenêtre de
        // connexion auraient chacun leur propre session — l'écran resterait
        // « hors session » après une connexion réussie, et le RBAC refuserait tout.
        services.AddSingleton<IAuthService, AuthService>();
        services.AddSingleton<ISyncNotificationService>(provider =>
        {
            // Le canal choisi sur ce poste gagne sur le canal par défaut du produit.
            // GetService, pas GetRequiredService : le socle données se déclare aussi
            // sans service de réglages (tests, hôte sans Common).
            var reglages = provider.GetService<ISettingsService>();
            var canal = reglages?.Get(FrameworkDataOptions.CleReglageCanal, options.SyncChannel)
                        ?? options.SyncChannel;

            return new PostgresSyncListener(
                provider.GetRequiredService<PostgresConnectionResolver>(),
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PostgresSyncListener>>(),
                canal);
        });

        return services;
    }

    /// <summary>
    /// Fabrique de contexte du socle qui fabrique en réalité celui du produit :
    /// le contexte dérivé EST un FrameworkDbContext, ses DbSets à lui s'atteignent
    /// par Set{TEntity}() — donc Unit of Work et session n'ont rien à savoir de plus.
    /// </summary>
    private sealed class FabriqueContextePasserelle<TContext> : IDbContextFactory<FrameworkDbContext>
        where TContext : FrameworkDbContext
    {
        private readonly IDbContextFactory<TContext> _fabriqueDuProduit;

        public FabriqueContextePasserelle(IDbContextFactory<TContext> fabriqueDuProduit)
            => _fabriqueDuProduit = fabriqueDuProduit;

        public FrameworkDbContext CreateDbContext() => _fabriqueDuProduit.CreateDbContext();

        public async ValueTask<FrameworkDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => await _fabriqueDuProduit.CreateDbContextAsync(cancellationToken);
    }
}

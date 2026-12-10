using Framework.Core.Auth;
using Framework.Core.Data;
using Framework.Core.Domain;
using Framework.Core.Settings;
using Framework.Core.Time;
using Framework.Data;
using Framework.Data.Entities;
using Framework.Data.Extensions;
using Framework.Data.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// Ce que le socle donne à un produit dérivé. La suite ne joue que sur la
/// résolution des services : aucune connexion n'est ouverte, une fabrique EF ne
/// construit que son modèle. Deux défauts étaient possibles et sont désormais
/// mesurés — l'Unit of Work et la session réclament le contexte du socle, alors
/// qu'un produit n'enregistre que le sien ; et la passerelle qui les relie ne
/// doit surtout pas s'enregistrer sur le socle lui-même, faute de quoi elle se
/// résoudrait elle-même sans fin.
/// </summary>
public sealed class CadreDonnéesProduitTests
{
    private static ServiceProvider portes<TContext>()
        where TContext : FrameworkDbContext
        => new ServiceCollection()
            .AddSingleton<ISettingsService>(new RéglagesDeSonde())
            .AddSingleton<IHorloge>(new FakeHorloge())
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddFrameworkData<TContext>()
            .BuildServiceProvider();

    [Fact]
    public void ProduitDérivé_LesServicesDuSocleSeRésolvent()
    {
        using var portes = portes<ContexteProduit>();

        // Avant la passerelle : « Unable to resolve service
        // 'IDbContextFactory<FrameworkDbContext>' » — l'écran du produit refusait
        // de s'ouvrir, sans que le tuteur de produit ait écrit une ligne de tort.
        var unTravail = portes.GetRequiredService<IUnitOfWork>();
        var session = portes.GetRequiredService<IAuthService>();
        var fabrique = portes.GetRequiredService<IDbContextFactory<FrameworkDbContext>>();

        Assert.NotNull(unTravail);
        Assert.NotNull(session);

        // Et le contexte qui traverse la frontière d'écriture est bien celui du
        // produit : ses tables à lui, plus les conventions du socle.
        using var contexte = fabrique.CreateDbContext();
        Assert.IsType<ContexteProduit>(contexte);
        Assert.NotNull(contexte.Set<EleveEntity>());
    }

    [Fact]
    public void ProduitDérivé_LeContexteDuProduitPorteAussiLesTablesDuSocle()
    {
        using var portes = portes<ContexteProduit>();
        using var unTravail = portes.GetRequiredService<IUnitOfWork>();

        // L'écran de connexion d'un produit tape dans « Comptes » par le contexte
        // du socle : si la passerelle donnait un contexte amputé, la session
        // échouerait chez le produit sans rien dire. La requête est construite,
        // jamais envoyée — aucun serveur n'est nécessaire pour le prouver.
        var sql = unTravail.Repository<CompteEntity>().Query().ToQueryString();

        Assert.Contains("\"Comptes\"", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Socle_LaPasserelleNEstPasEnregistréeChezLui()
    {
        using var portes = portes<FrameworkDbContext>();

        // Sans le garde typeof, cette résolution bouclerait : la passerelle
        // demanderait la passerelle. Ici, c'est la vraie fabrique du contexte.
        var fabrique = portes.GetRequiredService<IDbContextFactory<FrameworkDbContext>>();
        using var contexte = fabrique.CreateDbContext();

        Assert.IsType<FrameworkDbContext>(contexte);
    }

    [Fact]
    public void Socle_LeGrapheDiSeRésoutSansEndormirLePoste()
    {
        using var portes = portes<FrameworkDbContext>();

        // Le piège mesuré pendant la brique d'audit : intercepteur → session →
        // fabrique de contexte → options EF → intercepteur. Une boucle de singletons
        // ne lève rien sous Microsoft.Extensions.DependencyInjection, elle BLOQUE :
        // le poste se tait au premier accès aux données, sans message et sans plantage.
        // D'où le délai, et l'ordre le plus défavorable — l'intercepteur d'abord.
        SansSeBloquer("l'intercepteur d'audit", () => portes.GetRequiredService<AuditSaveChangesInterceptor>());
        SansSeBloquer("la fabrique de contexte", () => portes.GetRequiredService<IDbContextFactory<FrameworkDbContext>>());
        SansSeBloquer("la session", () => portes.GetRequiredService<IAuthService>());
        using var unTravail = SansSeBloquer("la frontière d'écriture", () => portes.GetRequiredService<IUnitOfWork>());

        // Résoudre ne suffit pas : c'est à la création du contexte que le graphe
        // se rouvrait sur lui-même.
        SansSeBloquer("un contexte réellement créé", () =>
            portes.GetRequiredService<IDbContextFactory<FrameworkDbContext>>().CreateDbContext());
        Assert.NotNull(unTravail);
    }

    /// <summary>
    /// Résout dans un délai : un cycle de singletons ne lève pas, il suspend la
    /// résolution — sans garde-fou, la suite pendrait au lieu de rougir.
    /// </summary>
    private static T SansSeBloquer<T>(string quoi, Func<T> resoudre)
    {
        var tâche = Task.Run(resoudre);

        Assert.True(
            tâche.Wait(TimeSpan.FromSeconds(10)),
            $"Le conteneur du socle se bloque en résolvant {quoi} : cycle de singletons dans AddFrameworkData.");

        return tâche.Result;
    }

    /// <summary>Contexte d'un produit : son contexte, ses tables, rien d'autre.</summary>
    private sealed class ContexteProduit : FrameworkDbContext
    {
        public ContexteProduit(DbContextOptions<ContexteProduit> options)
            : base(options)
        {
        }

        public DbSet<EleveEntity> Élèves => Set<EleveEntity>();
    }

    private sealed class EleveEntity : EntityBase
    {
        public string Nom { get; set; } = string.Empty;
    }

    /// <summary>
    /// Réglages de sonde : une chaîne de connexion jamais ouverte, donc aucun
    /// secret — seul le chemin d'enregistrement du socle est exercé ici.
    /// </summary>
    private sealed class RéglagesDeSonde : ISettingsService
    {
        public T Get<T>(string key, T defaultValue)
            => key == PostgresConnectionResolver.SettingsKey
                ? (T)(object)new PostgresConnectionSettings
                {
                    Host = "serveur-de-sonde-injoignable",
                    Port = 5432,
                    Database = "sonde",
                    Username = "sonde",
                    Password = "sonde",
                }
                : defaultValue;

        public void Set<T>(string key, T value)
        {
        }

        public bool TryGet<T>(string key, out T? value)
        {
            value = default;
            return false;
        }

        public bool Has(string key) => true;

        public void Delete(string key)
        {
        }
    }
}

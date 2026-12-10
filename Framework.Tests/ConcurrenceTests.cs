using System.Globalization;
using Framework.Core.Data;
using Framework.Core.Domain;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Data;
using Framework.Data.Entities;
using Framework.WPF.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// Concurrence optimiste entre postes : deux postes qui ouvrent la même ligne ne
/// doivent pas se récrire dessus. Le jeton est <c>xmin</c>, colonne système
/// PostgreSQL — donc aucune colonne à créer, aucun trigger à entretenir, et la
/// convention du contexte la donne aussi aux entités d'un produit dérivé.
///
/// Limites mesurées, écrites ici plutôt que cachées sous un vert commode : EF
/// InMemory ne compare jamais le jeton (dernière test), donc la preuve d'un vrai
/// conflit se joue sur un poste branché sur PostgreSQL, pas dans cette suite.
/// </summary>
public sealed class ConcurrenceTests
{
    private readonly DbContextOptions<FrameworkDbContext> _options;

    public ConcurrenceTests()
    {
        var session = new FakeSession();

        _options = new DbContextOptionsBuilder<FrameworkDbContext>()
            .UseInMemoryDatabase($"framework-concurrence-{Guid.NewGuid():N}")
            // La frontière transactionnelle de l'Unit of Work doit être testable sans
            // serveur : InMemory ne sait pas transactionner, il le dit par un warning
            // qu'EF transforme en erreur. Le rollback réel, lui, se vérifie sur PostgreSQL.
            .ConfigureWarnings(alertes => alertes.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new AuditSaveChangesInterceptor(() => session.CurrentUser, new FakeHorloge()))
            .Options;
    }

    /// <summary>
    /// Modèle construit pour le vrai fournisseur, sans jamais ouvrir de connexion :
    /// c'est suffisant pour lire ce qu'EF enverrait comme SQL.
    /// </summary>
    private static DbContextOptions<TContext> optionsPostgres<TContext>()
        where TContext : FrameworkDbContext
        => new DbContextOptionsBuilder<TContext>()
            .UseNpgsql("Host=serveur-de-sonde-injoignable;Database=sonde;Username=sonde;Password=sonde")
            .Options;

    [Fact]
    public void SousPostgres_ChaqueEntitéDuSocleReçoitLeJetonXmin()
    {
        using var contexte = new FrameworkDbContext(optionsPostgres<FrameworkDbContext>());

        foreach (var type in contexte.Model.GetEntityTypes())
        {
            var jeton = type.FindProperty(FrameworkDbContext.ColonneConcurrence);

            Assert.NotNull(jeton);
            Assert.True(jeton!.IsConcurrencyToken, $"{type.ShortName()} sans jeton de concurrence");
            Assert.Equal(ValueGenerated.OnAddOrUpdate, jeton.ValueGenerated);
            Assert.True(jeton.IsShadowProperty(), "xmin reste une colonne système, jamais une propriété CLR");
            Assert.Equal("xid", jeton.GetColumnType());
            Assert.Equal("xmin", jeton.GetColumnName());
        }

        // Les deux tables réelles du socle sont bien couvertes, aucune autre.
        Assert.Equal(
            new[] { "Comptes", "Exemples" },
            contexte.Model.GetEntityTypes()
                .Select(type => type.GetTableName())
                .OrderBy(nom => nom, StringComparer.Ordinal)
                .ToArray());
    }

    [Fact]
    public void SousPostgres_UnProduitDérivéHériteDuJetonSansLeDéclarer()
    {
        // Le chemin exact d'un produit : son contexte, sa table, aucune ligne de
        // configuration de concurrence écrite par lui.
        using var contexte = new ContexteProduit(optionsPostgres<ContexteProduit>());

        var jeton = contexte.Model.FindEntityType(typeof(EleveTestEntity))!
            .FindProperty(FrameworkDbContext.ColonneConcurrence);

        Assert.NotNull(jeton);
        Assert.True(jeton!.IsConcurrencyToken);
        Assert.Equal("xmin", jeton.GetColumnName());
    }

    [Fact]
    public async Task UnitOfWork_LeConflitDuFournisseurDevientUnePhraseDécran()
    {
        Guid id;
        await using (var contexte = new FrameworkDbContext(_options))
        {
            var amorce = new ExempleEntity { Libelle = "Frais de cantine", Categorie = "Divers" };
            contexte.Exemples.Add(amorce);
            await contexte.SaveChangesAsync();
            id = amorce.Id;
        }

        using var portes = portesEnConflit();
        var unTravail = portes.GetRequiredService<IUnitOfWork>();
        var ligne = await unTravail.Repository<ExempleEntity>().GetByIdAsync(id);
        ligne!.Libelle = "Frais de cantine requalifiés";

        var ex = await Assert.ThrowsAsync<ConflitEntrePostesException>(
            () => unTravail.SaveChangesAsync());

        // La phrase est française et dit ce qui reste à faire ; le nom de la
        // colonne et celui de la classe restent dans l'exception interne, au journal.
        Assert.Contains("un autre poste", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Rien n'a été écrit", ex.Message, StringComparison.Ordinal);
        Assert.IsType<DbUpdateConcurrencyException>(ex.InnerException);
    }

    [Fact]
    public async Task UnitOfWork_DansUneTransaction_LeConflitRemonteTraduitEtRienNEstPassé()
    {
        using var portes = portesEnConflit();
        var unTravail = portes.GetRequiredService<IUnitOfWork>();

        var ex = await Assert.ThrowsAsync<ConflitEntrePostesException>(
            () => unTravail.ExecuteInTransactionAsync(async cancellationToken =>
            {
                await unTravail.Repository<ExempleEntity>().AddAsync(
                    new ExempleEntity { Libelle = "Bourse annulée", Categorie = "Divers" },
                    cancellationToken);
                await unTravail.SaveChangesAsync(cancellationToken);
            }));

        Assert.Contains("un autre poste", ex.Message, StringComparison.Ordinal);

        // Échec en bloc : rien n'atteint la base. InMemory n'ayant pas de vraie
        // transaction, le rollback lui-même se vérifie sur Framework_Test ; ce que
        // ce test prouve, c'est que le conflit traverse la frontière transactionnelle
        // déjà traduit en phrase d'écran.
        await using var lecture = new FrameworkDbContext(_options);
        Assert.Empty(await lecture.Exemples
            .IgnoreQueryFilters()
            .Where(e => e.Libelle == "Bourse annulée")
            .ToListAsync());
    }

    [Fact]
    public void ConflitEntrePostes_LaPhraseSuitLeNombreDeLignes_ToujoursSansJargon()
    {
        var une = new ConflitEntrePostesException(new[] { nameof(ExempleEntity) });
        Assert.StartsWith(
            "La ligne que vous modifiez vient d'être changée par un autre poste.",
            une.Message,
            StringComparison.Ordinal);
        Assert.Equal(new[] { nameof(ExempleEntity) }, une.EntitesEnConflit);

        var plusieurs = new ConflitEntrePostesException(
            new[] { nameof(ExempleEntity), nameof(CompteEntity) });
        Assert.StartsWith("Plusieurs lignes que vous modifiez", plusieurs.Message, StringComparison.Ordinal);
        Assert.Equal(2, plusieurs.EntitesEnConflit.Count);
    }

    [Fact]
    public async Task EcranExemple_UnConflitSeMontreEnFrançais_SansFausseAlerte()
    {
        await using (var contexte = new FrameworkDbContext(_options))
        {
            contexte.Exemples.Add(new ExempleEntity
            {
                Libelle = "Cantine février",
                Categorie = "Divers",
            });
            await contexte.SaveChangesAsync();
        }

        var alertes = new AlertesEnMemoire();
        using var portes = new ServiceCollection()
            .AddSingleton<IDbContextFactory<FrameworkDbContext>>(new FabriqueContexteEnConflit(_options))
            .AddTransient<IUnitOfWork, UnitOfWork>()
            .AddSingleton<IAlertService>(alertes)
            .BuildServiceProvider();

        var ecran = new ExempleViewModel(
            portes.GetRequiredService<IServiceScopeFactory>(),
            alertes,
            new AutorisationService(
                new FakeSession(MatriceParDefaut.Administrateur),
                MatriceParDefaut.Creer()));

        await ecran.ChargerAsync();
        ecran.Libelle = "Cantine février payée";
        ecran.Categorie = "Divers";
        ecran.Montant = 120m.ToString("0.00", CultureInfo.CurrentCulture);

        await ecran.EnregistrerCommand.ExecuteAsync(null);

        Assert.Contains("un autre poste", ecran.MessageErreur, StringComparison.Ordinal);
        Assert.DoesNotContain("Enregistrement impossible", ecran.MessageErreur, StringComparison.Ordinal);

        // Un conflit entre deux postes est un événement de travail : pas de popup.
        Assert.Empty(alertes.Erreurs);

        // Et l'écran a bien rechargé la valeur vraie, celle de l'autre poste.
        Assert.Equal("Cantine février", Assert.Single(ecran.Lignes).Libelle);
    }

    [Fact]
    public async Task InMemory_NeContrôlePasLeJeton_LaPreuveVraieVientDUnPostePostgreSQL()
    {
        // Acte d'une limite, pas d'un succès : la fabrique InMemory écrit toutes
        // les colonnes et ne compare jamais le jeton. Deux « postes » de test qui
        // se marchent dessus gagnent tous les deux — la suite ne PEUT donc pas
        // prouver un conflit, seul un poste réel sur Framework_Test le peut.
        var options = new DbContextOptionsBuilder<FrameworkDbContext>()
            .UseInMemoryDatabase($"framework-concurrence-limite-{Guid.NewGuid():N}")
            .Options;

        Guid id;
        await using (var contexte = new FrameworkDbContext(options))
        {
            var ligne = new ExempleEntity { Libelle = "Prestation initiale", Categorie = "Divers" };
            contexte.Exemples.Add(ligne);
            await contexte.SaveChangesAsync();
            id = ligne.Id;
        }

        string valeurFinale;
        await using (var poste1 = new FrameworkDbContext(options))
        {
            await using var poste2 = new FrameworkDbContext(options);

            var ligne1 = await poste1.Exemples.SingleAsync(e => e.Id == id);
            var ligne2 = await poste2.Exemples.SingleAsync(e => e.Id == id);
            ligne1.Libelle = "Écriture du poste 1";
            ligne2.Libelle = "Écriture du poste 2";

            await poste1.SaveChangesAsync();
            await poste2.SaveChangesAsync();
        }

        // Un contexte qui a écrit garde sa propre valeur en mémoire : seule une
        // relecture fraîche dit ce que le fournisseur a réellement écrit.
        await using (var lecture = new FrameworkDbContext(options))
        {
            valeurFinale = (await lecture.Exemples.SingleAsync(e => e.Id == id)).Libelle;
        }

        Assert.Equal("Écriture du poste 2", valeurFinale);
    }

    /// <summary>Conteneur dont la seule écriture est refusée, comme le ferait PostgreSQL.</summary>
    private ServiceProvider portesEnConflit()
        => new ServiceCollection()
            .AddSingleton<IDbContextFactory<FrameworkDbContext>>(new FabriqueContexteEnConflit(_options))
            .AddTransient<IUnitOfWork, UnitOfWork>()
            .BuildServiceProvider();

    /// <summary>Contexte d'un produit dérivé : son contexte, sa table, rien d'autre.</summary>
    private sealed class ContexteProduit : FrameworkDbContext
    {
        public ContexteProduit(DbContextOptions<ContexteProduit> options)
            : base(options)
        {
        }

        public DbSet<EleveTestEntity> Élèves => Set<EleveTestEntity>();
    }

    private sealed class EleveTestEntity : EntityBase
    {
        public string Nom { get; set; } = string.Empty;
    }

    private sealed class FabriqueContexteEnConflit : IDbContextFactory<FrameworkDbContext>
    {
        private readonly DbContextOptions<FrameworkDbContext> _options;

        public FabriqueContexteEnConflit(DbContextOptions<FrameworkDbContext> options) => _options = options;

        public FrameworkDbContext CreateDbContext() => new ContexteEnConflit(_options);
    }

    /// <summary>
    /// Le fournisseur réel lève cette exception quand le <c>xmin</c> lu à la
    /// relecture n'est plus celui de la ligne : ici, elle est levée sans serveur.
    /// </summary>
    private sealed class ContexteEnConflit : FrameworkDbContext
    {
        public ContexteEnConflit(DbContextOptions<FrameworkDbContext> options)
            : base(options)
        {
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => throw new DbUpdateConcurrencyException("xmin périmé (sonde de test, aucun serveur).");
    }

    private sealed class AlertesEnMemoire : IAlertService
    {
        public List<string> Erreurs { get; } = new();

        public void Notify(AlertKind kind, string message)
        {
            if (kind == AlertKind.Error)
            {
                Erreurs.Add(message);
            }
        }
    }
}

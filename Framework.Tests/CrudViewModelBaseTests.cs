using Framework.Core.Data;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Core.Sync;
using Framework.Data;
using Framework.Data.Entities;
using Framework.WPF.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// La base CRUD d'écran, mesurée sur l'écran de référence qui en dérive :
/// pagination (page, total, boutons), nom de table déduit du modèle EF, et
/// recherche qui repart de la première page. Le reste du cycle — validation,
/// écriture, suppression, droits, notifications — est couvert par
/// <see cref="ExempleViewModelTests"/> et <see cref="ComptesViewModelTests"/>,
/// qui passent désormais par cette même base.
/// </summary>
public sealed class CrudViewModelBaseTests : IDisposable
{
    private readonly DbContextOptions<FrameworkDbContext> _options;
    private readonly ServiceProvider _portes;
    private readonly FakeSession _session = new(MatriceParDefaut.Administrateur);

    public CrudViewModelBaseTests()
    {
        _options = new DbContextOptionsBuilder<FrameworkDbContext>()
            .UseInMemoryDatabase($"framework-crud-base-{Guid.NewGuid():N}")
            .AddInterceptors(new AuditSaveChangesInterceptor(() => _session.CurrentUser, new FakeHorloge()))
            .Options;

        var services = new ServiceCollection();
        services.AddSingleton<IDbContextFactory<FrameworkDbContext>>(new FabriqueContexte(_options));
        services.AddTransient<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<IAlertService>(new AlertesEnMemoire());
        _portes = services.BuildServiceProvider();
    }

    public void Dispose() => _portes.Dispose();

    private ExempleViewModel creerEcran()
        => new(
            _portes.GetRequiredService<IServiceScopeFactory>(),
            _portes.GetRequiredService<IAlertService>(),
            new AutorisationService(_session, MatriceParDefaut.Creer()));

    private async Task semerAsync(int nombre)
    {
        await using var contexte = new FrameworkDbContext(_options);

        for (var i = 1; i <= nombre; i++)
        {
            contexte.Exemples.Add(new ExempleEntity
            {
                Libelle = $"Ligne {i:00}",
                Categorie = "Stock",
                Montant = i,
            });
        }

        await contexte.SaveChangesAsync();
    }

    [Fact]
    public void NomTable_VientDuModeleEf_PasDUneConstanteDeLEcran()
    {
        var ecran = creerEcran();

        // ExempleEntityConfiguration dit ToTable("Exemples") : aucun écran ne le recopie.
        Assert.Equal("Exemples", ecran.NomTable);
    }

    [Fact]
    public async Task Chargement_PremierePage_SurVingtCinqLignesParDefaut()
    {
        await semerAsync(30);

        var ecran = creerEcran();
        await ecran.ChargerAsync();

        Assert.Equal(25, ecran.Lignes.Count);
        Assert.Equal(30, ecran.Total);
        Assert.Equal(2, ecran.Pages);
        Assert.Equal(1, ecran.Page);
        Assert.True(ecran.BoutonSuivanteActif);
        Assert.False(ecran.BoutonPrecedenteActif);
        Assert.Contains("Page 1 / 2", ecran.TextePagination, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageSuivante_PorteLaFinDeLaListe()
    {
        await semerAsync(30);

        var ecran = creerEcran();
        await ecran.ChargerAsync();

        await ecran.PageSuivanteCommand.ExecuteAsync(null);

        Assert.Equal(2, ecran.Page);
        Assert.Equal(5, ecran.Lignes.Count);
        Assert.False(ecran.BoutonSuivanteActif);
        Assert.True(ecran.BoutonPrecedenteActif);

        await ecran.PagePrecedenteCommand.ExecuteAsync(null);

        Assert.Equal(1, ecran.Page);
        Assert.Equal(25, ecran.Lignes.Count);
    }

    [Fact]
    public async Task Chargement_AUneAutrePage_LeBoutonSuivantNeDepasseJamais()
    {
        await semerAsync(30);

        var ecran = creerEcran();
        await ecran.ChargerAsync();
        await ecran.PageSuivanteCommand.ExecuteAsync(null);

        // Déjà en page 2 sur 2 : la commande ne bouge pas et ne recharge pas à vide.
        await ecran.PageSuivanteCommand.ExecuteAsync(null);

        Assert.Equal(2, ecran.Page);
        Assert.Equal(5, ecran.Lignes.Count);
    }

    [Fact]
    public async Task Recherche_RepartToujoursDeLaPremierePage()
    {
        await semerAsync(30);

        var ecran = creerEcran();
        await ecran.ChargerAsync();
        await ecran.PageSuivanteCommand.ExecuteAsync(null);
        Assert.Equal(2, ecran.Page);

        ecran.Filtre = "Ligne 1";

        Assert.Equal(1, ecran.Page);

        await ecran.RechargerCommand.ExecuteAsync(null);

        // « Ligne 10 » à « Ligne 19 » : dix libellés, une seule page.
        Assert.Equal(10, ecran.Total);
        Assert.Equal(1, ecran.Pages);
        Assert.Equal(10, ecran.Lignes.Count);
    }

    [Fact]
    public async Task Recherche_SansResultat_LEtatLeDitSansInventerDePage()
    {
        await semerAsync(3);

        var ecran = creerEcran();
        ecran.Filtre = "introuvable";
        await ecran.ChargerAsync();

        Assert.Empty(ecran.Lignes);
        Assert.Equal(0, ecran.Total);
        Assert.Equal("Aucune ligne", ecran.TextePagination);
        Assert.False(ecran.BoutonSuivanteActif);
    }

    [Fact]
    public async Task Notification_DeduitLaTable_RechargeLaPageCourante()
    {
        await semerAsync(3);

        var ecran = creerEcran();
        await ecran.ChargerAsync();

        await semerAsync(3);

        await ecran.ReactualiserSiNotreTableAsync(new SyncNotificationDto
        {
            Table = ecran.NomTable,
            Operation = "I",
            Sender = "framework-autre-poste-4242",
        });

        Assert.Equal(6, ecran.Total);
        Assert.Contains("autre poste", ecran.Etat, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FabriqueContexte : IDbContextFactory<FrameworkDbContext>
    {
        private readonly DbContextOptions<FrameworkDbContext> _options;

        public FabriqueContexte(DbContextOptions<FrameworkDbContext> options) => _options = options;

        public FrameworkDbContext CreateDbContext() => new(_options);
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

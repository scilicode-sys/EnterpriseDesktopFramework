using System.Linq.Expressions;
using Framework.Core.Data;
using Framework.Data;
using Framework.Data.Entities;
using Framework.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// Pagination serveur : le découpage et le comptage total se font dans la requête,
/// pas après un <c>ToList</c>. EF InMemory suffit pour mesurer la mécanique — le
/// SQL de production est le même <c>Skip</c>/<c>Take</c>/<c>Count</c>.
/// </summary>
public sealed class PaginationTests : IDisposable
{
    private readonly DbContextOptions<FrameworkDbContext> _options;
    private readonly FrameworkDbContext _contexte;
    private readonly GenericRepository<ExempleEntity> _depot;

    private static readonly IReadOnlyList<Expression<Func<ExempleEntity, string?>>> Champs =
    [
        e => e.Libelle,
        e => e.Categorie,
    ];

    public PaginationTests()
    {
        _options = new DbContextOptionsBuilder<FrameworkDbContext>()
            .UseInMemoryDatabase($"framework-pagination-{Guid.NewGuid():N}")
            .Options;

        _contexte = new FrameworkDbContext(_options);
        _depot = new GenericRepository<ExempleEntity>(_contexte);
    }

    public void Dispose() => _contexte.Dispose();

    private void semer(int nombre, string prefixe = "Ligne")
    {
        for (var i = 1; i <= nombre; i++)
        {
            _contexte.Exemples.Add(new ExempleEntity
            {
                Libelle = $"{prefixe} {i:00}",
                Categorie = "Stock",
                Montant = i,
            });
        }

        _contexte.SaveChanges();
    }

    private Task<IPagedResult<ExempleEntity>> pageAsync(int page, int taille = 10, string? filtre = null)
        => _depot.PagedAsync(new PagedRequete<ExempleEntity>
        {
            Page = page,
            TaillePage = taille,
            Filtre = filtre,
            ChampsFiltrables = Champs,
            Tri = requete => requete.OrderBy(e => e.Libelle),
        });

    [Fact]
    public async Task Paged_CompteLeTotalEtNeRendQueLaTranche()
    {
        semer(25);

        var resultat = await pageAsync(1, 10);

        Assert.Equal(25, resultat.Total);
        Assert.Equal(3, resultat.Pages);
        Assert.Equal(10, resultat.Items.Count);
        Assert.Equal("Ligne 01", resultat.Items[0].Libelle);
        Assert.True(resultat.ASuivante);
        Assert.False(resultat.APrecedente);
    }

    [Fact]
    public async Task Paged_DernierePage_PorteLeReste()
    {
        semer(25);

        var resultat = await pageAsync(3, 10);

        Assert.Equal(5, resultat.Items.Count);
        Assert.Equal(3, resultat.Page);
        Assert.False(resultat.ASuivante);
        Assert.True(resultat.APrecedente);
    }

    [Fact]
    public async Task Paged_PageHorsBornes_EstRameneSurLaDerniere()
    {
        semer(15);

        var resultat = await pageAsync(9, 10);

        // Une suppression faite depuis un autre poste ne doit pas vider l'écran.
        Assert.Equal(2, resultat.Page);
        Assert.Equal(5, resultat.Items.Count);
        Assert.Equal(15, resultat.Total);
    }

    [Fact]
    public async Task Paged_TableVide_RetourneUnePageSansPage()
    {
        var resultat = await pageAsync(1, 10);

        Assert.Equal(0, resultat.Total);
        Assert.Equal(0, resultat.Pages);
        Assert.Equal(1, resultat.Page);
        Assert.Empty(resultat.Items);
        Assert.False(resultat.ASuivante);
    }

    [Fact]
    public async Task Paged_Filtre_IgnoreCasseEtAccents()
    {
        _contexte.Exemples.AddRange(
            new ExempleEntity { Libelle = "Élève inscrit", Categorie = "Scolarité", Montant = 1m },
            new ExempleEntity { Libelle = "Beta", Categorie = "Vente", Montant = 2m });
        _contexte.SaveChanges();

        var resultat = await pageAsync(1, 10, "eleve");

        var ligne = Assert.Single(resultat.Items);
        Assert.Equal("Élève inscrit", ligne.Libelle);
        Assert.Equal(1, resultat.Total);
    }

    [Fact]
    public async Task Paged_FiltreSurCategorie_CompteLeTotalFiltre()
    {
        semer(12);
        _contexte.Exemples.Add(new ExempleEntity { Libelle = "Autre", Categorie = "Vente", Montant = 0m });
        _contexte.SaveChanges();

        var resultat = await pageAsync(1, 10, "vente");

        Assert.Single(resultat.Items);
        Assert.Equal(1, resultat.Total);
    }

    [Fact]
    public async Task Paged_JokersDeLike_SontCherchesLitteralement()
    {
        semer(3);

        var resultat = await pageAsync(1, 10, "%");

        Assert.Empty(resultat.Items);
        Assert.Equal(0, resultat.Total);
    }

    [Fact]
    public async Task Paged_TailleDemandee_HorsBornes_EstBornee()
    {
        semer(30);

        var enorme = await _depot.PagedAsync(new PagedRequete<ExempleEntity>
        {
            Page = 1,
            TaillePage = 5_000,
            ChampsFiltrables = Champs,
        });

        // 30 lignes semées seulement : la borne se lit sur la taille retenue.
        Assert.Equal(PagedRequete<ExempleEntity>.TailleMaximale, enorme.TaillePage);
        Assert.Equal(30, enorme.Items.Count);

        var nulle = await _depot.PagedAsync(new PagedRequete<ExempleEntity>
        {
            Page = 0,
            TaillePage = 0,
        });

        Assert.Equal(1, nulle.Page);
        Assert.Equal(1, nulle.TaillePage);
        Assert.Single(nulle.Items);
    }

    [Fact]
    public void Resultat_SansLigne_NAnnonceNiPageNiSuite()
    {
        var vide = PagedResult<ExempleEntity>.Vide(25);

        Assert.Equal(0, vide.Total);
        Assert.Equal(0, vide.Pages);
        Assert.Equal(1, vide.Page);
        Assert.False(vide.APrecedente);
        Assert.False(vide.ASuivante);
    }
}

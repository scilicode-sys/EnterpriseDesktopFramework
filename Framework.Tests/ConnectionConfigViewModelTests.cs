using Framework.Core.Produit;
using Framework.Core.Settings;
using Framework.Data.Postgres;
using Framework.WPF.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Framework.Tests;

/// <summary>
/// Logique de l'assistant réseau, testée sans fenêtre : validation du
/// formulaire, diagnostic de test, refus d'enregistrer sur un poste injoignable,
/// reprise des réglages existants.
/// </summary>
public class ConnectionConfigViewModelTests
{
    private static (ConnectionConfigViewModel vue, ReglagesEnMemoire settings) CreerAssistant(
        PostgresConnectionSettings? existants = null)
    {
        ISettingsService settings = new ReglagesEnMemoire();

        if (existants is not null)
        {
            settings.Set(PostgresConnectionResolver.SettingsKey, existants);
        }

        var resolver = new PostgresConnectionResolver(settings, NullLogger<PostgresConnectionResolver>.Instance);

        return (new ConnectionConfigViewModel(
            settings,
            NullLogger<ConnectionConfigViewModel>.Instance,
            resolver), (ReglagesEnMemoire)settings);
    }

    [Fact]
    public void NouveauPoste_LaBaseVientDeProduitJson()
    {
        var (vue, _) = CreerAssistant();

        Assert.Equal("localhost", vue.Hote);
        Assert.Equal("5432", vue.Port);

        // Le nom de base n'est plus un champ vide : il vient de produit.json,
        // pour qu'un nouveau poste n'invente pas un nom différent des autres.
        Assert.Equal(ProduitIdentite.Courant.BaseParDefaut, vue.Base);
        Assert.Equal("", vue.MotDePasse);
        Assert.False(vue.EstConfigure);
    }

    [Fact]
    public void RéglagesExistants_SontRepérés()
    {
        var (vue, _) = CreerAssistant(new PostgresConnectionSettings
        {
            Host = "10.1.2.3",
            Port = 5433,
            Database = "auto_ecole",
            Username = "amara",
            SslRequired = true,
        });

        Assert.Equal("10.1.2.3", vue.Hote);
        Assert.Equal("5433", vue.Port);
        Assert.Equal("auto_ecole", vue.Base);
        Assert.Equal("amara", vue.Utilisateur);
        Assert.True(vue.SslRequis);
    }

    [Fact]
    public void ReglagesActuels_TrimEtPortNumérique()
    {
        var (vue, _) = CreerAssistant();
        vue.Hote = "  db.local  ";
        vue.Base = " salon ";
        vue.Utilisateur = " postgres ";
        vue.Port = "pas-un-nombre";

        var reglages = vue.ReglagesActuels();

        Assert.Equal("db.local", reglages.Host);
        Assert.Equal("salon", reglages.Database);
        Assert.Equal("postgres", reglages.Username);
        Assert.Equal(5432, reglages.Port);
    }

    [Theory]
    [InlineData("", "base", "user")]
    [InlineData("hote", "", "user")]
    [InlineData("hote", "base", "")]
    public async Task Tester_ChampsManquants_MessageSansAppelRéseau(string hote, string basen, string user)
    {
        var (vue, _) = CreerAssistant();
        vue.Hote = hote;
        vue.Base = basen;
        vue.Utilisateur = user;

        await vue.TesterCommand.ExecuteAsync(null);

        Assert.Equal("Serveur, base et utilisateur sont obligatoires.", vue.MessageResultat);
        Assert.False(vue.ResultatPositif);
    }

    [Fact]
    public async Task Tester_PortFoubille_DemandeCorrectionAvantRéseau()
    {
        var (vue, _) = CreerAssistant();
        vue.Hote = "127.0.0.1";
        vue.Base = "base";
        vue.Utilisateur = "user";
        vue.Port = "99999";

        await vue.TesterCommand.ExecuteAsync(null);

        Assert.Equal("Le port doit être un nombre entre 1 et 65535.", vue.MessageResultat);
    }

    [Fact]
    public async Task Tester_ServeurInjoignable_DiagnosticFrançaisPasDeSauvegarde()
    {
        var (vue, settings) = CreerAssistant();
        vue.Hote = "127.0.0.1";
        vue.Port = "1";
        vue.Base = "base_test";
        vue.Utilisateur = "user";

        await vue.TesterCommand.ExecuteAsync(null);

        Assert.False(vue.ResultatPositif);
        Assert.Contains("PostgreSQL est démarré", vue.MessageResultat);
        Assert.False(settings.Has(PostgresConnectionResolver.SettingsKey));
    }

    [Fact]
    public async Task Enregistrer_ServeurInjoignable_NEnregistreRien()
    {
        var (vue, settings) = CreerAssistant();
        vue.Hote = "127.0.0.1";
        vue.Port = "1";
        vue.Base = "base_test";
        vue.Utilisateur = "user";

        await vue.EnregistrerCommand.ExecuteAsync(null);

        Assert.False(vue.EstConfigure);
        Assert.False(settings.Has(PostgresConnectionResolver.SettingsKey));
    }

    [Fact]
    public void Finaliser_NotifieLaFermetureEtRessourceLeResolver()
    {
        ISettingsService settings = new ReglagesEnMemoire();
        var resolver = new PostgresConnectionResolver(settings, NullLogger<PostgresConnectionResolver>.Instance);
        var vue = new ConnectionConfigViewModel(
            settings, NullLogger<ConnectionConfigViewModel>.Instance, resolver);

        vue.Hote = "10.0.0.9";
        vue.Port = "5433";
        vue.Base = "salon";
        vue.Utilisateur = "postgres";

        var levees = new List<string?>();
        vue.PropertyChanged += (_, e) => levees.Add(e.PropertyName);

        vue.Finaliser("La base a été créée sur le serveur. Elle est vide de tables : "
            + "installez le schéma avec la migration EF avant de créer le premier compte.");

        // Sans cette notification, la fenêtre d'assistant reste ouverte sur un
        // poste pourtant enregistré — l'exploitant croit l'enregistrement refusé.
        Assert.Contains(nameof(ConnectionConfigViewModel.EstConfigure), levees);
        Assert.True(vue.EstConfigure);
        Assert.True(vue.ResultatPositif);

        Assert.Equal("10.0.0.9", resolver.Host);
        Assert.Equal(5433, resolver.Port);
        Assert.Equal("salon", resolver.Database);

        Assert.Contains("vide de tables", vue.MessageResultat);
        Assert.Contains("ce poste est prêt", vue.MessageResultat);
    }

    [Fact]
    public async Task Enregistrer_DiagnosticÉchoué_NLèvePasLaNotificationDeFermeture()
    {
        var (vue, _) = CreerAssistant();
        vue.Hote = "127.0.0.1";
        vue.Port = "1";
        vue.Base = "base_test";
        vue.Utilisateur = "user";

        var levees = new List<string?>();
        vue.PropertyChanged += (_, e) => levees.Add(e.PropertyName);

        await vue.EnregistrerCommand.ExecuteAsync(null);

        Assert.DoesNotContain(nameof(ConnectionConfigViewModel.EstConfigure), levees);
    }
}

using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using Framework.Common.Extensions;
using Framework.Common.Telemetry;
using Framework.Common.Update;
using Framework.Core.Navigation;
using Framework.Core.Produit;
using Framework.Core.Rbac;
using Framework.Core.Settings;
using Framework.Core.Sync;
using Framework.Core.Theming;
using Framework.Data.Extensions;
using Framework.Data.Postgres;
using Framework.WPF.Messages;
using Framework.WPF.Navigation;
using Framework.WPF.Services;
using Framework.WPF.ViewModels;
using Framework.WPF.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Framework.WPF;

/// <summary>
/// Composition root du shell : hôte DI (Serilog + Common + Data + WPF),
/// amorçage Velopack en toute première ligne, écouteur inter-postes ponté
/// vers le messager faible (le singleton ne retient jamais un ViewModel).
/// Les fenêtres sont transitoires : une fenêtre WPF fermée ne se rouvre pas.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Identité du produit, lue une fois dans <c>produit.json</c> : nom de
    /// l'installation (dossier %LocalAppData% / %AppData%), titres, éditeur,
    /// base par défaut et clé de licence. Aucun de ces noms n'est écrit ici.
    /// </summary>
    public static ProduitIdentite Produit { get; } = ProduitIdentite.Courant;

    private IHost? _hote;
    private ISyncNotificationService? _sync;
    private Window? _fenetreCourante;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Un DataTemplate implicite par écran déclaré : le ContentControl du
        // shell résout la vue tout seul, App.xaml n'a plus à les recopier.
        EnregistrerTemplates();

        // Velopack exige d'être la toute première instruction exécutée du poste.
        VelopackUpdateService.DemarrerTantQuePointDentree();

        _hote = Host.CreateDefaultBuilder()
            .UseSerilog((_, configuration) => configuration
                .MinimumLevel.Debug()
                .WriteTo.File(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        Produit.Nom, "Logs", "app-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 15))
            .ConfigureServices(services =>
            {
                // La clé de licence vient de produit.json : celle du cadre n'a
                // aucune valeur commerciale, un produit dérivé met la sienne.
                services.AddFrameworkCommon(Produit.Nom, Produit.CleLicence);
                services.AddFrameworkData();

                services.AddSingleton<NavigationService>();
                services.AddSingleton<INavigationService>(provider =>
                    provider.GetRequiredService<NavigationService>());

                services.AddSingleton<IThemeService, ThemeService>();

                // RBAC : la matrice est une décision de conception, pas une table.
                // Un produit dérivé remplace MatriceParDefaut.Creer() par la sienne.
                services.AddSingleton<IMatriceRoles>(_ => MatriceParDefaut.Creer());
                services.AddSingleton<IAutorisationService, AutorisationService>();

                services.AddTransient<LoginViewModel>();

                // Un écran = une ligne dans le registre. La DI et la barre latérale
                // suivent sans qu'on touche à cette composition root.
                foreach (var ecran in Ecrans.Tous)
                {
                    services.AddTransient(ecran.ViewModelType);
                }

                services.AddSingleton<ShellViewModel>();
                services.AddTransient<ConnectionConfigViewModel>();

                services.AddTransient<LoginWindow>();
                services.AddTransient<MainWindow>();
                services.AddTransient<ConnectionConfigWindow>();
            })
            .Build();

        await _hote.StartAsync();

        _hote.Services.GetRequiredService<IThemeService>().ApplySavedSettings();

        // Premier lancement du poste : aucun PostgreSQL réglé dans les settings →
        // l'assistant réseau autonome ouvre le bal avant toute tentative de connexion.
        if (!PostgresConfigure())
        {
            OuvrirConfigurationReseau();
        }

        _sync = _hote.Services.GetRequiredService<ISyncNotificationService>();
        _sync.EntityChanged += (_, notification) =>
            WeakReferenceMessenger.Default.Send(new ExternalEntityChangedMessage(notification));
        await _sync.StartAsync();

        OuvrirConnexion();
    }

    /// <summary>
    /// Installe un template ViewModel → vue par écran du registre. L'ordre suit
    /// <see cref="Ecrans.Tous"/> ; un type déjà déclaré dans App.xaml serait en
    /// double, c'est pourquoi les templates ont quitté le XAML.
    /// </summary>
    private void EnregistrerTemplates()
    {
        foreach (var ecran in Ecrans.Tous)
        {
            // La clé implicite d'un DataTemplate est un DataTemplateKey, pas le
            // type brut : c'est ce que le moteur WPF cherche quand il résout la
            // vue d'un ViewModel. Une clé brute fait FindResource réussir mais
            // l'application implicite échoue et la vue affiche ToString().
            Resources[new System.Windows.DataTemplateKey(ecran.ViewModelType)] = new DataTemplate
            {
                DataType = ecran.ViewModelType,
                VisualTree = new System.Windows.FrameworkElementFactory(ecran.Vue),
            };
        }
    }

    /// <summary>Fenêtre de connexion (premier écran, ou retour après fermeture de session).</summary>
    public void OuvrirConnexion()
    {
        BasculerVers(_hote!.Services.GetRequiredService<LoginWindow>());
    }

    /// <summary>Assistant réseau autonome : test, création de base et enregistrement des réglages.</summary>
    public void OuvrirConfigurationReseau()
    {
        var fenetre = _hote!.Services.GetRequiredService<ConnectionConfigWindow>();
        fenetre.Owner = _fenetreCourante;
        fenetre.ShowDialog();
    }

    private bool PostgresConfigure()
    {
        var reglages = _hote!.Services.GetRequiredService<ISettingsService>()
            .Get(PostgresConnectionResolver.SettingsKey, new PostgresConnectionSettings());

        return !string.IsNullOrWhiteSpace(reglages.Host)
            && !string.IsNullOrWhiteSpace(reglages.Database)
            && !string.IsNullOrWhiteSpace(reglages.Username);
    }

    /// <summary>Shell principal, appelé par la fenêtre de connexion après un succès.</summary>
    public void OuvrirShell()
    {
        BasculerVers(_hote!.Services.GetRequiredService<MainWindow>());
    }

    private void BasculerVers(Window nouvelle)
    {
        var ancienne = _fenetreCourante;

        // La nouvelle fenêtre est montrée AVANT de fermer l'ancienne :
        // ShutdownMode=OnLastWindowClose éteindrait le poste sur le trou entre les deux.
        _fenetreCourante = nouvelle;
        MainWindow = nouvelle;
        nouvelle.Show();

        ancienne?.Close();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_sync is not null)
        {
            _sync.StopAsync().GetAwaiter().GetResult();
        }

        TelemetrySentry.VidangerAsync().GetAwaiter().GetResult();
        _hote?.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        _hote?.Dispose();

        base.OnExit(e);
    }
}

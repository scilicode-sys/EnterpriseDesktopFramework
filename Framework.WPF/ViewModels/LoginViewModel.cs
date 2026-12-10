using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Framework.Core.Auth;
using Framework.Core.Data;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Data.Diagnostics;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Connexion + amorce du déploiement : si aucune table de comptes n'est peuplée,
/// le même écran devient création du premier compte. Le mot de passe arrive par
/// le code-behind (PasswordBox), jamais par une liaison.
/// </summary>
/// <remarks>
/// Trois pannes se ressemblent à l'écran et n'ont pas le même remède : le réseau,
/// une base dont le schéma est en retard d'une migration, et un mot de passe
/// PostgreSQL refusé. Le même message générique envoyait l'exploitant vérifier
/// un câblage déjà bon.
/// </remarks>
public partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly IAlertService _alertes;
    private readonly IEtatBase _etatBase;

    [ObservableProperty]
    private string _identifiant = string.Empty;

    [ObservableProperty]
    private string _motDePasse = string.Empty;

    [ObservableProperty]
    private string _nomComplet = string.Empty;

    [ObservableProperty]
    private string _confirmation = string.Empty;

    [ObservableProperty]
    private bool _modePremierCompte;

    [ObservableProperty]
    private bool _estOccupe;

    [ObservableProperty]
    private string? _messageErreur;

    /// <summary>Migrations déclarées mais pas encore appliquées à cette base.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _migrationsEnAttente = Array.Empty<string>();

    /// <summary>Les tables de la base sont à jour : rien à migrer avant de se connecter.</summary>
    public bool SchemaAJour => MigrationsEnAttente.Count == 0;

    public event EventHandler? ConnexionReussie;

    public LoginViewModel(IAuthService auth, IAlertService alertes, IEtatBase etatBase)
    {
        _auth = auth;
        _alertes = alertes;
        _etatBase = etatBase;
    }

    /// <summary>Appelé à l'ouverture de la fenêtre : décide du mode premier compte.</summary>
    public async Task PreparerAsync()
    {
        try
        {
            var comptesPresents = await _auth.HasAnyAccountAsync();

            // Posée après la table des comptes : sur une base neuve elle-même
            // absente, l'historique EF n'existe pas encore et la question serait
            // une seconde erreur au lieu d'un diagnostic.
            MigrationsEnAttente = await _etatBase.MigrationsEnAttenteAsync();

            if (!SchemaAJour)
            {
                ModePremierCompte = false;
                MessageErreur = PhraseMigrations();
                _alertes.Warning(MessageErreur);
                return;
            }

            ModePremierCompte = !comptesPresents;
        }
        catch (SchemaNonInstalleException ex)
        {
            // Le poste est bien branché : c'est son schéma qui manque. Renvoyer
            // l'exploitant vers la configuration réseau le ferait sécher les
            // mêmes réglages pendant des heures.
            MessageErreur = ex.Message;
            _alertes.Error(ex.Message);
        }
        catch (Exception ex)
        {
            MessageErreur = PhrasePanne(ex);
            _alertes.Error(ex.Message);
        }
    }

    [RelayCommand]
    private async Task SeConnecterAsync()
    {
        if (EstOccupe)
        {
            return;
        }

        MessageErreur = null;

        if (!SchemaAJour)
        {
            // Une base plus ancienne que le modèle ferait échouer la connexion
            // sur une colonne absente : autant le dire avant de saisir un mot de passe.
            MessageErreur = PhraseMigrations();
            return;
        }

        if (string.IsNullOrWhiteSpace(Identifiant) || string.IsNullOrWhiteSpace(MotDePasse))
        {
            MessageErreur = "Identifiant et mot de passe sont requis.";
            return;
        }

        try
        {
            EstOccupe = true;

            AuthenticationResult resultat;

            if (ModePremierCompte)
            {
                if (string.IsNullOrWhiteSpace(NomComplet))
                {
                    MessageErreur = "Le nom complet est requis pour le premier compte.";
                    return;
                }

                if (MotDePasse != Confirmation)
                {
                    MessageErreur = "La confirmation ne correspond pas au mot de passe.";
                    return;
                }

                resultat = await _auth.CreerPremierCompteAsync(
                    Identifiant.Trim(), NomComplet.Trim(), MatriceParDefaut.Administrateur, MotDePasse);

                if (!resultat.IsSuccess)
                {
                    MessageErreur = resultat.Message;
                    return;
                }

                ModePremierCompte = false;
            }

            resultat = await _auth.LoginAsync(Identifiant.Trim(), MotDePasse);

            if (resultat.IsSuccess)
            {
                ConnexionReussie?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                // Refus d'identifiants, compte gelé, compte désactivé : le service
                // de session a déjà la phrase exacte, l'écran ne la réécrit pas.
                MessageErreur = resultat.Message ?? "Connexion refusée.";
            }
        }
        catch (SchemaNonInstalleException ex)
        {
            MessageErreur = ex.Message;
            _alertes.Error(ex.Message);
        }
        catch (Exception ex)
        {
            MessageErreur = PhrasePanne(ex);
            _alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
        }
    }

    partial void OnMigrationsEnAttenteChanged(IReadOnlyList<string> value)
        => OnPropertyChanged(nameof(SchemaAJour));

    private string PhraseMigrations()
    {
        var liste = string.Join(", ", MigrationsEnAttente);
        var nombre = MigrationsEnAttente.Count;

        return $"{nombre} migration{(nombre > 1 ? "s" : string.Empty)} en attente sur cette base ({liste}). "
            + "Lancez « dotnet ef database update --project Framework.Data » sur ce poste, puis relancez l'application.";
    }

    /// <summary>Phrase d'écran par famille de panne ; la trame technique part à l'alerte et au journal.</summary>
    private static string PhrasePanne(Exception ex) => DiagnosticConnexion.Classer(ex) switch
    {
        PanneBase.Authentification =>
            "Le serveur de données répond, mais il refuse le compte PostgreSQL du poste. "
            + "Vérifiez l'utilisateur, le mot de passe et le nom de la base dans la configuration réseau.",

        PanneBase.SchemaAbsent =>
            "La base répond, mais son schéma ne correspond pas au modèle (migration manquante). "
            + "Lancez « dotnet ef database update --project Framework.Data » sur ce poste.",

        PanneBase.Reseau =>
            "Serveur de données injoignable : réseau coupé, ou service PostgreSQL arrêté. "
            + "Vérifiez le câblage du poste, puis le service sur le serveur.",

        _ => $"Connexion au serveur de données impossible : {ex.Message}",
    };
}

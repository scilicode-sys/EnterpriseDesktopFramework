using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Framework.Core.Licensing;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Core.Settings;
using Framework.Core.Sync;
using Framework.Core.Theming;
using Framework.Data.Extensions;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Écran « Paramétrage du poste » (EF-12) : thème, accent, canal de synchro et
/// licence, gardé par <c>parametres.consulter</c> / <c>parametres.gerer</c> et
/// <c>licence.gerer</c>. La vue XAML vit dans <c>Views/ParametresView.xaml</c>,
/// son entrée de barre latérale dans <c>ShellViewModel</c>.
/// </summary>
/// <remarks>
/// Rien n'est écrit en base : tout passe par <see cref="ISettingsService"/>,
/// <see cref="IThemeService"/> et <see cref="ILicenseService"/>. Le canal de
/// synchronisation se change à chaud : l'écouteur est redémarré sur le nouveau
/// canal, et le choix est gardé pour le prochain démarrage.
/// </remarks>
public partial class ParametresPosteViewModel : ObservableObject
{
    /// <summary>Hexa à six chiffres, avec le dièse : la seule forme qu'accepte le thème.</summary>
    private const string MotifCouleur = "^#[0-9A-Fa-f]{6}$";

    private readonly IThemeService _theme;
    private readonly ILicenseService _licence;
    private readonly IAutorisationService _autorisation;
    private readonly ISyncNotificationService _sync;
    private readonly ISettingsService _settings;

    /// <summary>Thème rendu à l'écran ; les deux commandes ci-dessous le changent.</summary>
    [ObservableProperty]
    private string _themeActuel = string.Empty;

    /// <summary>Couleur d'accent en cours, éditable par le champ hexa.</summary>
    [ObservableProperty]
    private string _accentHexa = string.Empty;

    /// <summary>Canal réellement écouté par ce poste, mis à jour après chaque bascule.</summary>
    [ObservableProperty]
    private string _canalSynchronisation = string.Empty;

    /// <summary>Canal demandé par l'opérateur, pas encore appliqué.</summary>
    [ObservableProperty]
    private string _canalSaisi = string.Empty;

    /// <summary>Défi matériel à transmettre au distributeur pour obtenir un code.</summary>
    [ObservableProperty]
    private string _empreintePoste = string.Empty;

    [ObservableProperty]
    private string _statutLicence = string.Empty;

    [ObservableProperty]
    private string _detailLicence = string.Empty;

    [ObservableProperty]
    private string _codeActivation = string.Empty;

    [ObservableProperty]
    private string _clientLicence = string.Empty;

    [ObservableProperty]
    private bool _estOccupe;

    [ObservableProperty]
    private string _messageErreur = string.Empty;

    [ObservableProperty]
    private string _etat = "Prêt.";

    public bool PeutConsulter => _autorisation.Peut(Droits.ParametresConsulter);

    /// <summary>Thème et accent : écrire un réglage du poste, pas seulement le lire.</summary>
    public bool PeutGerer => _autorisation.Peut(Droits.ParametresGerer);

    /// <summary>Activation et retrait de licence : clé distincte, un technicien peut la tenir sans le reste.</summary>
    public bool PeutGererLicence => _autorisation.Peut(Droits.LicenceGerer);

    /// <summary>Un bouton actif = le droit ET l'état de l'écran, jamais l'un des deux seul.</summary>
    public bool BoutonThemeActif => PeutGerer && !EstOccupe;

    public bool BoutonAccentActif => PeutGerer && !EstOccupe;

    public bool BoutonCanalActif => PeutGerer && !EstOccupe;

    public bool BoutonLicenceActif => PeutGererLicence && !EstOccupe;

    public bool BoutonRetirerActif => PeutGererLicence && !EstOccupe;

    public ParametresPosteViewModel(
        IThemeService theme,
        ILicenseService licence,
        IAutorisationService autorisation,
        ISyncNotificationService sync,
        ISettingsService settings)
    {
        _theme = theme;
        _licence = licence;
        _autorisation = autorisation;
        _sync = sync;
        _settings = settings;
    }

    /// <summary>Appelé par la vue à son chargement, comme sur les autres écrans.</summary>
    public Task ChargerAsync() => chargerAsync();

    [RelayCommand]
    private Task RechargerAsync() => chargerAsync();

    [RelayCommand]
    private void BasculerTheme()
    {
        try
        {
            _autorisation.Exiger(Droits.ParametresGerer);

            _theme.ToggleTheme();
            rafraichirTheme();
            Etat = $"Thème « {ThemeActuel} » appliqué et enregistré sur ce poste.";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("changer le thème");
        }
    }

    [RelayCommand]
    private void AppliquerAccent()
    {
        MessageErreur = string.Empty;

        var couleur = AccentHexa.Trim();

        if (!System.Text.RegularExpressions.Regex.IsMatch(couleur, MotifCouleur))
        {
            MessageErreur = "La couleur d'accent s'écrit en hexadécimal, dièse compris : par exemple #0E9384.";
            return;
        }

        try
        {
            _autorisation.Exiger(Droits.ParametresGerer);

            _theme.SetAccentColor(couleur);
            rafraichirTheme();
            Etat = $"Accent « {AccentHexa} » appliqué et enregistré sur ce poste.";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("changer l'accent");
        }
    }

    [RelayCommand]
    private async Task ChangerCanalAsync()
    {
        MessageErreur = string.Empty;

        try
        {
            _autorisation.Exiger(Droits.ParametresGerer);

            EstOccupe = true;

            await _sync.ChangerCanalAsync(CanalSaisi);

            // Le réglage vaut pour les prochains démarrages : sans lui, le poste
            // reviendrait au canal du produit en refermant la session.
            _settings.Set(FrameworkDataOptions.CleReglageCanal, _sync.Channel);

            rafraichirCanal();
            Etat = $"Canal « {CanalSynchronisation} » appliqué : l'écoute a repris sans redémarrer le poste.";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("changer le canal de synchronisation");
        }
        catch (ArgumentException ex)
        {
            // Nom refusé par l'écouteur : la phrase est déjà en français et pointe le champ.
            MessageErreur = ex.Message;
        }
        catch (Exception)
        {
            MessageErreur = "Changement de canal impossible : l'écoute des autres postes est arrêtée. "
                            + "Réessayez, ou rétablissez le canal précédent.";
        }
        finally
        {
            EstOccupe = false;
            rafraichirCanal();
        }
    }

    [RelayCommand]
    private void ActiverLicence()
    {
        MessageErreur = string.Empty;

        var code = CodeActivation.Trim();
        var client = ClientLicence.Trim();

        if (string.IsNullOrEmpty(code))
        {
            MessageErreur = "Collez le code d'activation fourni par l'éditeur.";
            return;
        }

        if (string.IsNullOrEmpty(client))
        {
            MessageErreur = "Indiquez le nom du client : il figure dans le fichier de licence.";
            return;
        }

        try
        {
            _autorisation.Exiger(Droits.LicenceGerer);

            EstOccupe = true;

            var resultat = _licence.Activate(code, client);

            if (resultat.IsSuccess)
            {
                CodeActivation = string.Empty;
                Etat = resultat.Message ?? "Licence activée sur ce poste.";
            }
            else
            {
                MessageErreur = resultat.Message ?? PhraseDe(resultat.Status);
            }
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("activer une licence");
        }
        catch (Exception)
        {
            MessageErreur = "Activation impossible : le fichier de licence n'a pas pu être écrit.";
        }
        finally
        {
            EstOccupe = false;
            rafraichirLicence();
        }
    }

    [RelayCommand]
    private void RetirerLicence()
    {
        MessageErreur = string.Empty;

        try
        {
            _autorisation.Exiger(Droits.LicenceGerer);

            EstOccupe = true;
            _licence.Remove();
            Etat = "Licence retirée de ce poste : il repart sans activation.";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("retirer la licence");
        }
        catch (Exception)
        {
            MessageErreur = "Retrait impossible : le fichier de licence est resté en place.";
        }
        finally
        {
            EstOccupe = false;
            rafraichirLicence();
        }
    }

    partial void OnEstOccupeChanged(bool value)
    {
        OnPropertyChanged(nameof(BoutonThemeActif));
        OnPropertyChanged(nameof(BoutonAccentActif));
        OnPropertyChanged(nameof(BoutonCanalActif));
        OnPropertyChanged(nameof(BoutonLicenceActif));
        OnPropertyChanged(nameof(BoutonRetirerActif));
    }

    private Task chargerAsync()
    {
        // Écran atteignable par « retour » après un changement de session : il
        // refuse proprement d'afficher, il ne lève pas dans le Loaded d'une vue.
        if (!PeutConsulter)
        {
            ThemeActuel = string.Empty;
            AccentHexa = string.Empty;
            CanalSynchronisation = string.Empty;
            CanalSaisi = string.Empty;
            EmpreintePoste = string.Empty;
            StatutLicence = string.Empty;
            DetailLicence = string.Empty;
            Etat = Refus("consulter le paramétrage du poste");
            return Task.CompletedTask;
        }

        rafraichirTheme();
        rafraichirCanal();
        EmpreintePoste = _licence.GetChallenge();
        rafraichirLicence();

        Etat = "Réglages du poste affichés.";
        return Task.CompletedTask;
    }

    private void rafraichirTheme()
    {
        ThemeActuel = _theme.CurrentTheme == AppTheme.Dark ? "sombre" : "clair";
        AccentHexa = _theme.AccentColor;
    }

    private void rafraichirCanal()
    {
        CanalSynchronisation = _sync.Channel;
        CanalSaisi = _sync.Channel;
    }

    private void rafraichirLicence()
    {
        var statut = _licence.GetStatus(out var info);

        StatutLicence = PhraseDe(statut);

        DetailLicence = info is null
            ? string.Empty
            : $"{info.Product} — client « {info.Customer} » — expire le {info.ExpirationDate:dd/MM/yyyy}.";

        if (info is not null)
        {
            ClientLicence = info.Customer;
        }
    }

    /// <summary>Une phrase française par statut : le code technique reste au journal.</summary>
    private static string PhraseDe(LicenseStatus statut) => statut switch
    {
        LicenseStatus.Valid => "Licence valide sur ce poste.",
        LicenseStatus.Missing => "Aucune licence : ce poste tourne sans activation.",
        LicenseStatus.Expired => "Licence expirée : un nouveau code est nécessaire.",
        LicenseStatus.HardwareMismatch => "Licence liée à un autre poste : elle ne vaut pas ici.",
        LicenseStatus.Invalid => "Licence illisible ou signature invalide.",
        LicenseStatus.OnlineRevoked => "Licence révoquée par l'éditeur.",
        _ => "État de licence inconnu.",
    };

    /// <summary>Phrase d'écran d'un refus : la clef de permission reste au journal, pas au poste de travail.</summary>
    private string Refus(string action)
        => $"Droits insuffisants pour {action} depuis ce poste (rôle « {_autorisation.RoleCourant ?? "(hors session)"} »).";
}

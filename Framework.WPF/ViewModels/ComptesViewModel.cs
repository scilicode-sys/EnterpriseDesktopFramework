using System.Linq.Expressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Framework.Core.Auth;
using Framework.Core.Data;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Core.Security;
using Framework.Data.Entities;
using Framework.WPF.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Écran « Comptes » : un Administrateur crée, inactive, change le rôle et dégèle
/// un compte **sans toucher à SQL**. Il repose sur
/// <see cref="CrudViewModelBase{TEntite, TLigne}"/> : portée DI par écriture,
/// <see cref="IAutorisationService.Exiger"/> comme vraie garde, rechargement sur
/// notification d'un autre poste.
/// </summary>
/// <remarks>
/// Trois gardes s'ajoutent à la base, et elles sont indispensables : changer son
/// propre rôle, désactiver ou supprimer le compte dont ce poste tient la session
/// vide la barre latérale sans laisser de retour possible.
/// </remarks>
public partial class ComptesViewModel : CrudViewModelBase<CompteEntity, CompteLigne>
{
    /// <summary>Plancher posé ici, pas en base : le compte doit tenir l'anti-force-brute.</summary>
    private const int TailleMinimaleMotDePasse = 8;

    private static readonly IReadOnlyList<Expression<Func<CompteEntity, string?>>> Champs =
    [
        c => c.Username,
        c => c.NomComplet,
        c => c.Role,
    ];

    private readonly IAuthService _auth;
    private readonly IMatriceRoles _matrice;

    [ObservableProperty]
    private string _identifiant = string.Empty;

    [ObservableProperty]
    private string _nomComplet = string.Empty;

    [ObservableProperty]
    private string _roleSelectionne = string.Empty;

    /// <summary>Poussé par le code-behind (PasswordBox) : jamais lié, jamais relu depuis la base.</summary>
    [ObservableProperty]
    private string _motDePasse = string.Empty;

    [ObservableProperty]
    private string _confirmation = string.Empty;

    [ObservableProperty]
    private bool _actif = true;

    /// <summary>Porte de nettoyage des deux PasswordBox : la vue l'écoute, le mot de passe ne se lie pas.</summary>
    [ObservableProperty]
    private int _generationMotDePasse;

    public ComptesViewModel(
        IServiceScopeFactory portes,
        IAlertService alertes,
        IAutorisationService autorisation,
        IAuthService auth,
        IMatriceRoles matrice)
        : base(portes, alertes, autorisation)
    {
        _auth = auth;
        _matrice = matrice;
    }

    public override string TitreEcran => "Comptes";

    public override string SousTitreEcran
        => "Créer un compte, changer un rôle, activer ou désactiver, lever un gel — sans SQL.";

    public override string DroitConsulter => Droits.ComptesConsulter;

    public override string DroitModifier => Droits.ComptesGerer;

    public override string DroitSupprimer => Droits.ComptesGerer;

    protected override string TitreCreation => "Créer un compte";

    protected override string TitreModification => "Modifier le compte";

    protected override string EtatNouveau => "Nouveau compte.";

    protected override string LibelleSupprimer => "Supprimer le compte";

    protected override string MessageSelectionSuppression => "Sélectionnez un compte à supprimer.";

    /// <summary>Le droit unique de l'écran, nommé comme avant la base générique.</summary>
    public bool PeutGerer => PeutModifier;

    public bool BoutonBasculerActif => EstEnEdition && PeutGerer;

    public bool BoutonDegelerActif => EstEnEdition && PeutGerer && LigneSelectionnee?.GelJusqua is not null;

    /// <summary>Rôles proposés au choix : uniquement ceux déclarés dans la matrice.</summary>
    public IReadOnlyList<string> Roles => _matrice.Roles
        .OrderByDescending(role => role.Cle.Equals(MatriceParDefaut.Administrateur, StringComparison.OrdinalIgnoreCase))
        .ThenBy(role => role.Cle, StringComparer.CurrentCultureIgnoreCase)
        .Select(role => role.Cle)
        .ToList();

    /// <summary>Texte du champ mot de passe : la règle n'est pas la même en création et en modification.</summary>
    public string ConsigneMotDePasse => EstEnEdition
        ? "Laissez vide pour conserver le mot de passe actuel."
        : $"{TailleMinimaleMotDePasse} caractères minimum.";

    protected override IReadOnlyList<Expression<Func<CompteEntity, string?>>> ChampsFiltrables => Champs;

    protected override Expression<Func<CompteEntity, CompteLigne>> Projection
    {
        get
        {
            // La projection s'exécute en mémoire, après le découpage : elle peut lire
            // la session de ce poste sans qu'EF ait à la traduire en SQL.
            var session = _auth.CurrentUser;
            return c => new CompteLigne(
                c.Id, c.Username, c.NomComplet, c.Role, c.Actif,
                c.EchecsConsecutifs, c.GelJusqua, c.UpdatedAt ?? c.CreatedAt,
                session != null && session.Id == c.Id);
        }
    }

    protected override Func<IQueryable<CompteEntity>, IOrderedQueryable<CompteEntity>> Tri
        => requete => requete.OrderBy(c => c.Username);

    protected override Guid IdDe(CompteLigne ligne) => ligne.Id;

    protected override string DescriptionDe(CompteLigne ligne) => ligne.Username;

    protected override string DescriptionEntite(CompteEntity entite) => entite.Username;

    protected override string MessageCreation(CompteEntity entite)
        => $"« {entite.Username} » créé avec le rôle « {entite.Role} ».";

    protected override string MessageModification(CompteEntity entite)
        => $"« {entite.Username} » enregistré.";

    protected override string MessageSuppression(CompteEntity entite)
        => $"« {entite.Username} » supprimé : il ne peut plus se connecter.";

    protected override CompteEntity CreerEntite() => new();

    protected override void Appliquer(CompteEntity cible)
    {
        cible.Username = Identifiant.Trim();
        cible.NomComplet = NomComplet.Trim();
        cible.Role = RoleSelectionne;
        cible.Actif = Actif;

        if (string.IsNullOrEmpty(MotDePasse))
        {
            // Le hash n'est jamais remonté vers la vue : champ vide veut dire « conserver ».
            return;
        }

        cible.PasswordHash = PasswordHasher.Hash(MotDePasse);

        // Un mot de passe posé depuis cet écran est un mot de passe choisi : le gel
        // et les échecs accumulés sous l'ancien n'ont plus de raison d'être.
        cible.EchecsConsecutifs = 0;
        cible.GelJusqua = null;
    }

    protected override void ViderFormulaire()
    {
        Identifiant = string.Empty;
        NomComplet = string.Empty;
        RoleSelectionne = _matrice.Connait(Autorisation.RoleCourant)
            ? Autorisation.RoleCourant!
            : MatriceParDefaut.Utilisateur;
        MotDePasse = string.Empty;
        Confirmation = string.Empty;
        Actif = true;
        GenerationMotDePasse++;
    }

    protected override void ChargerFormulaire(CompteLigne ligne)
    {
        Identifiant = ligne.Username;
        NomComplet = ligne.NomComplet;
        RoleSelectionne = ligne.Role;
        Actif = ligne.Actif;
        MotDePasse = string.Empty;
        Confirmation = string.Empty;
        GenerationMotDePasse++;

        OnPropertyChanged(nameof(BoutonDegelerActif));
    }

    protected override async Task<bool> VerifierAvantEcritureAsync(
        IUnitOfWork travail,
        CompteEntity? existante,
        CancellationToken cancellationToken)
    {
        var username = Identifiant.Trim();
        var homonymes = await travail.Repository<CompteEntity>()
            .FindAsync(c => c.Username == username, cancellationToken);

        if (homonymes.Any(c => c.Id != existante?.Id))
        {
            MessageErreur = $"L'identifiant « {username} » est déjà porté par un compte.";
            return false;
        }

        return true;
    }

    protected override Task<bool> VerifierAvantSuppressionAsync(CompteLigne cible)
    {
        if (EstLeCompteCourant(cible.Id))
        {
            MessageErreur = "Impossible de supprimer le compte dont ce poste tient la session : "
                + "l'amorce du premier compte est fermée, seul SQL pourrait rouvrir le déploiement.";
            return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }

    [RelayCommand]
    private async Task BasculerActifAsync()
    {
        var cible = LigneSelectionnee;

        if (cible is null)
        {
            MessageErreur = "Sélectionnez un compte à activer ou désactiver.";
            return;
        }

        string? resultat = null;

        try
        {
            Autorisation.Exiger(Droits.ComptesGerer);

            if (EstLeCompteCourant(cible.Id))
            {
                MessageErreur = "Impossible de désactiver le compte dont ce poste tient la session : "
                    + "plus aucun écran ne lui serait accessible, et seul SQL pourrait le réactiver.";
                return;
            }

            EstOccupe = true;
            MessageErreur = string.Empty;

            await using var portee = Portes.CreateAsyncScope();
            var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var depot = travail.Repository<CompteEntity>();

            var entite = await depot.GetByIdAsync(cible.Id);

            if (entite is null)
            {
                MessageErreur = "Ce compte a déjà été supprimé.";
                return;
            }

            entite.Actif = !entite.Actif;
            await travail.SaveChangesAsync();

            resultat = $"« {entite.Username} » "
                       + (entite.Actif
                           ? "activé : il peut de nouveau se connecter."
                           : "désactivé : sa connexion est désormais refusée.");
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("activer ou désactiver un compte");
        }
        catch (ConflitEntrePostesException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = "Opération impossible. Réessayez.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
            await ChargerAsync();
            if (resultat is not null)
            {
                Etat = resultat;
            }
        }
    }

    [RelayCommand]
    private async Task DegelerAsync()
    {
        var cible = LigneSelectionnee;

        if (cible is null)
        {
            MessageErreur = "Sélectionnez un compte à dégeler.";
            return;
        }

        string? resultat = null;

        try
        {
            Autorisation.Exiger(Droits.ComptesGerer);

            EstOccupe = true;
            MessageErreur = string.Empty;

            await using var portee = Portes.CreateAsyncScope();
            var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var depot = travail.Repository<CompteEntity>();

            var entite = await depot.GetByIdAsync(cible.Id);

            if (entite is null)
            {
                MessageErreur = "Ce compte a déjà été supprimé.";
                return;
            }

            // Le gel de l'anti-force-brute se lève tout seul en soixante secondes ;
            // ce bouton évite à l'exploitant d'écrire un UPDATE sur cette table.
            entite.EchecsConsecutifs = 0;
            entite.GelJusqua = null;
            await travail.SaveChangesAsync();

            resultat = $"« {entite.Username} » dégagé de son gel : il peut retenter une connexion.";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("dégeler un compte");
        }
        catch (ConflitEntrePostesException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = "Opération impossible. Réessayez.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
            await ChargerAsync();
            if (resultat is not null)
            {
                Etat = resultat;
            }
        }
    }

    protected override void EcranModifie()
    {
        OnPropertyChanged(nameof(BoutonBasculerActif));
        OnPropertyChanged(nameof(BoutonDegelerActif));
        OnPropertyChanged(nameof(ConsigneMotDePasse));
    }

    partial void OnActifChanged(bool value) => EcranModifie();

    protected override bool Valider()
    {
        MessageErreur = string.Empty;

        if (string.IsNullOrWhiteSpace(Identifiant))
        {
            MessageErreur = "L'identifiant de connexion est obligatoire.";
            return false;
        }

        var username = Identifiant.Trim();

        if (username.Length > 64)
        {
            MessageErreur = "L'identifiant ne peut pas dépasser 64 caractères.";
            return false;
        }

        if (username.Any(char.IsWhiteSpace))
        {
            MessageErreur = "L'identifiant ne peut pas contenir d'espace : c'est lui que l'on tape à la connexion.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(NomComplet))
        {
            MessageErreur = "Le nom complet est obligatoire.";
            return false;
        }

        if (NomComplet.Trim().Length > 128)
        {
            MessageErreur = "Le nom complet ne peut pas dépasser 128 caractères.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(RoleSelectionne))
        {
            MessageErreur = "Choisissez un rôle dans la liste.";
            return false;
        }

        // Un rôle hors matrice se connecterait mais ne tiendrait aucun écran :
        // la liste est fermée, c'est précisément ce qu'elle doit rester.
        if (!_matrice.Connait(RoleSelectionne))
        {
            MessageErreur = $"Le rôle « {RoleSelectionne} » n'est pas déclaré dans la matrice : "
                            + "il ne donnerait accès à aucun écran.";
            return false;
        }

        if (LigneSelectionnee is null && string.IsNullOrEmpty(MotDePasse))
        {
            MessageErreur = "Le mot de passe est obligatoire à la création d'un compte.";
            return false;
        }

        if (!string.IsNullOrEmpty(MotDePasse) && MotDePasse.Length < TailleMinimaleMotDePasse)
        {
            MessageErreur = $"Le mot de passe doit compter au moins {TailleMinimaleMotDePasse} caractères.";
            return false;
        }

        if (!string.IsNullOrEmpty(MotDePasse) && MotDePasse != Confirmation)
        {
            MessageErreur = "La confirmation ne correspond pas au mot de passe.";
            return false;
        }

        if (LigneSelectionnee is { } cible
            && EstLeCompteCourant(cible.Id)
            && !string.Equals(RoleSelectionne, _auth.CurrentUser?.Role, StringComparison.Ordinal))
        {
            MessageErreur = "Vous ne pouvez pas changer votre propre rôle : la matrice ne vous laisserait "
                            + "plus ouvrir cet écran, et seul SQL pourrait vous y ramener.";
            return false;
        }

        return true;
    }

    /// <summary>La session de CE poste, lue à l'instant où la garde décide — pas la ligne chargée à l'écran.</summary>
    private bool EstLeCompteCourant(Guid id)
        => _auth.CurrentUser is { } utilisateur && utilisateur.Id == id;
}

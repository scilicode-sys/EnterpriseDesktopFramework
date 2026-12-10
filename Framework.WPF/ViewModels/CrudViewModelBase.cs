using System.Collections.ObjectModel;
using System.Linq.Expressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Framework.Core.Data;
using Framework.Core.Domain;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Core.Sync;
using Framework.Data;
using Framework.WPF.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Base des écrans de liste + formulaire du socle. Elle tient tout le cycle de
/// vie : chargement paginé, recherche, sélection, sauvegarde, suppression,
/// droits (<c>Peut</c> pour griser, <c>Exiger</c> pour refuser), synchro
/// LISTEN/NOTIFY et messages d'erreur.
/// </summary>
/// <remarks>
/// <para>Un écran métier n'écrit plus cette mécanique : il déclare son entité,
/// sa ligne, ses droits, ses colonnes filtrables et ses deux opérations de
/// formulaire (<see cref="CreerEntite"/> / <see cref="Appliquer"/>). Tout le
/// reste — portée DI par écriture, ConflitEntrePostes, suppression logique,
/// rechargement sur notification d'un autre poste — est ici, une seule fois.</para>
/// <para>Le nom de table de la synchro n'est pas recopié : il vient du modèle EF
/// (<c>GetTableName</c>), donc il suit un renommage de table sans que l'écran
/// le sache.</para>
/// </remarks>
public abstract partial class CrudViewModelBase<TEntite, TLigne> : ObservableObject, IRecipient<ExternalEntityChangedMessage>
    where TEntite : class, IEntity
    where TLigne : class
{
    private readonly IServiceScopeFactory _portes;
    private Func<TEntite, TLigne>? _projeter;
    private string? _nomTable;
    private bool _rechargementEnCours;

    protected readonly IAlertService Alertes;
    protected readonly IAutorisationService Autorisation;

    public ObservableCollection<TLigne> Lignes { get; } = new();

    [ObservableProperty]
    private string _filtre = string.Empty;

    [ObservableProperty]
    private TLigne? _ligneSelectionnee;

    [ObservableProperty]
    private bool _estEnEdition;

    [ObservableProperty]
    private bool _estOccupe;

    [ObservableProperty]
    private string _messageErreur = string.Empty;

    [ObservableProperty]
    private string _etat = "Prêt.";

    [ObservableProperty]
    private int _page = 1;

    [ObservableProperty]
    private int _pages;

    [ObservableProperty]
    private int _total;

    // ─────────────────────────── Ce que l'écran déclare ───────────────────────────

    /// <summary>Titre affiché en haut de la liste.</summary>
    public abstract string TitreEcran { get; }

    public virtual string SousTitreEcran => string.Empty;

    public abstract string DroitConsulter { get; }

    public abstract string DroitModifier { get; }

    public abstract string DroitSupprimer { get; }

    /// <summary>Colonnes texte interrogées par la recherche.</summary>
    protected abstract IReadOnlyList<Expression<Func<TEntite, string?>>> ChampsFiltrables { get; }

    /// <summary>Entité → ligne d'affichage. Jamais un objet suivi par un contexte.</summary>
    protected abstract Expression<Func<TEntite, TLigne>> Projection { get; }

    /// <summary>Tri serveur ; l'ordre doit être stable pour que deux pages ne se chevauchent pas.</summary>
    protected virtual Func<IQueryable<TEntite>, IOrderedQueryable<TEntite>> Tri
        => requete => requete.OrderBy(e => e.Id);

    protected virtual int TaillePage => PagedRequete<TEntite>.TailleParDefaut;

    /// <summary>Restriction fixe de l'écran, appliquée avant la recherche.</summary>
    protected virtual Expression<Func<TEntite, bool>>? Predicat => null;

    protected abstract Guid IdDe(TLigne ligne);

    /// <summary>Nom lisible de la ligne, pour les phrases de l'écran.</summary>
    protected abstract string DescriptionDe(TLigne ligne);

    protected abstract string DescriptionEntite(TEntite entite);

    protected abstract string TitreCreation { get; }

    protected abstract string TitreModification { get; }

    protected virtual string LibelleSupprimer => "Supprimer la ligne";

    protected virtual string EtatNouveau => "Nouveau.";

    protected virtual string MessageSelectionSuppression => "Sélectionnez une ligne à supprimer.";

    /// <summary>Vide les champs du formulaire (état « création »).</summary>
    protected abstract void ViderFormulaire();

    /// <summary>Recopie la ligne sélectionnée dans le formulaire.</summary>
    protected virtual void ChargerFormulaire(TLigne ligne)
    {
    }

    protected abstract TEntite CreerEntite();

    /// <summary>Recopie le formulaire dans l'entité à écrire.</summary>
    protected abstract void Appliquer(TEntite cible);

    /// <summary>Validation d'écran : renseigne <see cref="MessageErreur"/> et renvoie faux pour arrêter.</summary>
    protected virtual bool Valider() => true;

    /// <summary>
    /// Vérification qui exige le contexte (unicité d'un identifiant, etc.).
    /// Renvoyer faux arrête l'écriture sans exception.
    /// </summary>
    protected virtual Task<bool> VerifierAvantEcritureAsync(
        IUnitOfWork travail,
        TEntite? existante,
        CancellationToken cancellationToken)
        => Task.FromResult(true);

    /// <summary>Garde d'écran avant suppression (compte de la session, etc.).</summary>
    protected virtual Task<bool> VerifierAvantSuppressionAsync(TLigne cible) => Task.FromResult(true);

    protected virtual string MessageCreation(TEntite entite) => $"« {DescriptionEntite(entite)} » créée.";

    protected virtual string MessageModification(TEntite entite) => $"« {DescriptionEntite(entite)} » enregistrée.";

    protected virtual string MessageSuppression(TEntite entite) => $"« {DescriptionEntite(entite)} » supprimée.";

    protected virtual string EtatChargement(int total)
        => $"{total} ligne{(total > 1 ? "s" : string.Empty)} affichée{(total > 1 ? "s" : string.Empty)}.";

    /// <summary>Porte de sortie DI pour un écran qui ajoute ses propres commandes.</summary>
    protected IServiceScopeFactory Portes => _portes;

    // ─────────────────────────── État dérivé ───────────────────────────

    /// <summary>Table écoutée par la synchro, lue dans les métadonnées EF (nom réel).</summary>
    public string NomTable => _nomTable ??= deduireNomTable();

    public bool PeutModifier => Autorisation.Peut(DroitModifier);

    public bool PeutSupprimer => Autorisation.Peut(DroitSupprimer);

    /// <summary>Compatibilité d'écran : « écrire » veut dire modifier.</summary>
    public bool PeutEcrire => PeutModifier;

    public bool BoutonEnregistrerActif => !EstOccupe && PeutModifier;

    public bool BoutonSupprimerActif => EstEnEdition && PeutSupprimer;

    public bool BoutonPrecedenteActif => !EstOccupe && Page > 1;

    public bool BoutonSuivanteActif => !EstOccupe && Page < Pages;

    public string LibelleFormulaire => EstEnEdition ? TitreModification : TitreCreation;

    public string TextePagination => Total == 0
        ? "Aucune ligne"
        : $"Page {Page} / {Pages} · {Total} ligne{(Total > 1 ? "s" : string.Empty)}";

    protected CrudViewModelBase(
        IServiceScopeFactory portes,
        IAlertService alertes,
        IAutorisationService autorisation)
    {
        _portes = portes;
        Alertes = alertes;
        Autorisation = autorisation;

        WeakReferenceMessenger.Default.Register<ExternalEntityChangedMessage>(this);
    }

    /// <summary>Appelé par la vue à son chargement.</summary>
    public Task ChargerAsync() => rechargerAsync();

    [RelayCommand]
    private Task RechargerAsync() => rechargerAsync();

    [RelayCommand]
    private async Task PagePrecedenteAsync()
    {
        if (Page <= 1)
        {
            return;
        }

        Page--;
        await rechargerAsync();
    }

    [RelayCommand]
    private async Task PageSuivanteAsync()
    {
        if (Page >= Pages)
        {
            return;
        }

        Page++;
        await rechargerAsync();
    }

    [RelayCommand]
    private void Nouveau()
    {
        LigneSelectionnee = null;
        EstEnEdition = false;
        MessageErreur = string.Empty;
        ViderFormulaire();
        Etat = EtatNouveau;
    }

    // ─────────────────────────── Écriture ───────────────────────────

    [RelayCommand]
    private async Task EnregistrerAsync()
    {
        if (!Valider())
        {
            return;
        }

        var id = LigneSelectionnee is { } ligne ? IdDe(ligne) : (Guid?)null;

        // Le message de fin est gardé hors du finally : le rechargement y écrit son
        // comptage, et écraserait « créée » / « enregistrée ».
        string? resultat = null;

        try
        {
            // La vue grise déjà le bouton ; ceci est la vraie garde, atteinte aussi
            // par un raccourci ou par un autre ViewModel.
            Autorisation.Exiger(DroitModifier);

            EstOccupe = true;
            MessageErreur = string.Empty;

            await using var portee = _portes.CreateAsyncScope();
            var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var depot = travail.Repository<TEntite>();

            if (id is null)
            {
                var entite = CreerEntite();
                Appliquer(entite);

                if (!await VerifierAvantEcritureAsync(travail, null, CancellationToken.None))
                {
                    return;
                }

                await depot.AddAsync(entite);
                resultat = MessageCreation(entite);
            }
            else
            {
                var existante = await depot.GetByIdAsync(id.Value);

                if (existante is null)
                {
                    MessageErreur = "Cette ligne a disparu de la base (supprimée entre-temps).";
                    return;
                }

                // L'entité est suivie par ce contexte : muter ses champs suffit.
                Appliquer(existante);

                if (!await VerifierAvantEcritureAsync(travail, existante, CancellationToken.None))
                {
                    return;
                }

                resultat = MessageModification(existante);
            }

            await travail.SaveChangesAsync();
            Nouveau();
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("enregistrer");
        }
        catch (ConflitEntrePostesException ex)
        {
            // La phrase vient du socle Data : un conflit entre deux postes est un
            // événement de travail, pas une panne.
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = "Enregistrement impossible. Réessayez.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
            await rechargerAsync();
            clore(resultat);
        }
    }

    [RelayCommand]
    private async Task SupprimerAsync()
    {
        var cible = LigneSelectionnee;

        if (cible is null)
        {
            MessageErreur = MessageSelectionSuppression;
            return;
        }

        string? resultat = null;

        try
        {
            Autorisation.Exiger(DroitSupprimer);

            if (!await VerifierAvantSuppressionAsync(cible))
            {
                return;
            }

            EstOccupe = true;
            MessageErreur = string.Empty;

            await using var portee = _portes.CreateAsyncScope();
            var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var depot = travail.Repository<TEntite>();

            var entite = await depot.GetByIdAsync(IdDe(cible));

            if (entite is null)
            {
                MessageErreur = "Cette ligne a déjà été supprimée.";
                return;
            }

            // Remove n'efface rien : la convention du contexte convertit le DELETE
            // en IsDeleted = true, et le filtre global la cache à toute requête.
            depot.Remove(entite);
            await travail.SaveChangesAsync();

            resultat = MessageSuppression(entite);
            Nouveau();
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("supprimer");
        }
        catch (ConflitEntrePostesException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = "Suppression impossible. Réessayez.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
            await rechargerAsync();
            clore(resultat);
        }
    }

    // ─────────────────────────── Chargement ───────────────────────────

    private async Task rechargerAsync()
    {
        if (!Autorisation.Peut(DroitConsulter))
        {
            Lignes.Clear();
            Total = 0;
            Pages = 0;
            Etat = Refus("consulter cette liste");
            return;
        }

        // « Actualiser » et la notification d'un autre poste peuvent se croiser :
        // sans garde-fou, la liste finirait dans un état qui n'est celui d'aucune requête.
        if (_rechargementEnCours)
        {
            return;
        }

        _rechargementEnCours = true;

        try
        {
            await using var portee = _portes.CreateAsyncScope();
            var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var resultat = await travail.Repository<TEntite>().PagedAsync(new PagedRequete<TEntite>
            {
                Page = Page,
                TaillePage = TaillePage,
                Filtre = Filtre,
                Predicat = Predicat,
                ChampsFiltrables = ChampsFiltrables,
                Tri = Tri,
            });

            _projeter ??= Projection.Compile();

            Total = resultat.Total;
            Pages = resultat.Pages;
            Page = resultat.Page;

            Lignes.Clear();
            foreach (var entite in resultat.Items)
            {
                Lignes.Add(_projeter(entite));
            }

            Etat = EtatChargement(Total);
        }
        catch (Exception ex)
        {
            MessageErreur = "Serveur de données injoignable : la liste est restée en l'état.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            _rechargementEnCours = false;
        }
    }

    // ─────────────────────────── Synchro temps réel ───────────────────────────

    public void Receive(ExternalEntityChangedMessage message)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(
            async () => await ReactualiserSiNotreTableAsync(message.Notification));
    }

    /// <summary>
    /// Partie testable de <see cref="Receive"/>, sans Dispatcher. Une notification
    /// sur une autre table ne doit pas faire boucler cet écran ; une écriture en
    /// cours sur ce poste n'est pas percutée, sa fin de commande recharge déjà.
    /// </summary>
    public async Task ReactualiserSiNotreTableAsync(SyncNotificationDto notification)
    {
        if (!string.Equals(notification.Table, NomTable, StringComparison.Ordinal) || EstOccupe)
        {
            return;
        }

        await rechargerAsync();
        Etat = $"Liste rechargée : un autre poste a modifié la table « {NomTable} ».";
    }

    // ─────────────────────────── Notifications d'état ───────────────────────────

    partial void OnEstOccupeChanged(bool value)
    {
        notifierBoutons();
        EcranModifie();
    }

    partial void OnEstEnEditionChanged(bool value)
    {
        OnPropertyChanged(nameof(LibelleFormulaire));
        OnPropertyChanged(nameof(BoutonSupprimerActif));
        EcranModifie();
    }

    partial void OnLigneSelectionneeChanged(TLigne? value)
    {
        EstEnEdition = value is not null;
        MessageErreur = string.Empty;

        if (value is null)
        {
            ViderFormulaire();
        }
        else
        {
            ChargerFormulaire(value);
        }

        EcranModifie();
    }

    partial void OnPageChanged(int value) => notifierPagination();

    partial void OnPagesChanged(int value) => notifierPagination();

    partial void OnTotalChanged(int value) => notifierPagination();

    partial void OnFiltreChanged(string value)
    {
        // Une recherche se lit toujours depuis la première page : garder la page 4
        // d'un résultat qui n'en a plus qu'une afficherait une liste vide sans raison.
        Page = 1;
    }

    /// <summary>Un écran qui ajoute des boutons dépendants de l'état les rafraîchit ici.</summary>
    protected virtual void EcranModifie()
    {
    }

    private void notifierBoutons()
    {
        OnPropertyChanged(nameof(BoutonEnregistrerActif));
        OnPropertyChanged(nameof(BoutonSupprimerActif));
        OnPropertyChanged(nameof(BoutonPrecedenteActif));
        OnPropertyChanged(nameof(BoutonSuivanteActif));
    }

    private void notifierPagination()
    {
        OnPropertyChanged(nameof(TextePagination));
        OnPropertyChanged(nameof(BoutonPrecedenteActif));
        OnPropertyChanged(nameof(BoutonSuivanteActif));
    }

    /// <summary>Phrase d'écran d'un refus : la clef de permission reste au journal, pas au poste.</summary>
    protected string Refus(string action)
        => $"Droits insuffisants pour {action} depuis ce poste (rôle « {Autorisation.RoleCourant ?? "(hors session)"} »).";

    /// <summary>
    /// Rend l'écran à l'opération qui vient de réussir : le rechargement termine en
    /// écrivant son comptage dans <see cref="Etat"/>, ce qui effacerait la trace.
    /// </summary>
    private void clore(string? resultat)
    {
        if (resultat is not null)
        {
            Etat = resultat;
        }
    }

    /// <summary>
    /// Le nom de table vient du modèle EF : un produit qui renomme « Eleves » en
    /// « Élèves » n'a rien à répéter dans son écran, la synchro suit.
    /// </summary>
    private string deduireNomTable()
    {
        try
        {
            using var portee = _portes.CreateScope();
            var fabrique = portee.ServiceProvider.GetRequiredService<IDbContextFactory<FrameworkDbContext>>();

            using var contexte = fabrique.CreateDbContext();
            var table = contexte.Model.FindEntityType(typeof(TEntite))?.GetTableName();

            return string.IsNullOrWhiteSpace(table) ? typeof(TEntite).Name : table;
        }
        catch
        {
            // Modèle indisponible (écran construit hors DI) : mieux vaut un nom
            // approché qu'un écran qui refuse de s'ouvrir.
            return typeof(TEntite).Name;
        }
    }
}

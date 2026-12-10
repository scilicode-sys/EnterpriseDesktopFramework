using System.Globalization;
using System.Linq.Expressions;
using CommunityToolkit.Mvvm.ComponentModel;
using Framework.Core.Data;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Framework.Data.Entities;
using Framework.WPF.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Écran CRUD **de référence** du framework : la version courte de ce que
/// <see cref="CrudViewModelBase{TEntite, TLigne}"/> porte. Un produit dérivé
/// copie ce fichier, remplace l'entité et la ligne, et garde deux méthodes.
/// </summary>
public partial class ExempleViewModel : CrudViewModelBase<ExempleEntity, ExempleLigne>
{
    private static readonly IReadOnlyList<Expression<Func<ExempleEntity, string?>>> Champs =
    [
        e => e.Libelle,
        e => e.Categorie,
    ];

    [ObservableProperty]
    private string _libelle = string.Empty;

    [ObservableProperty]
    private string _categorie = string.Empty;

    [ObservableProperty]
    private string _montant = "0,00";

    [ObservableProperty]
    private string _note = string.Empty;

    public ExempleViewModel(
        IServiceScopeFactory portes,
        IAlertService alertes,
        IAutorisationService autorisation)
        : base(portes, alertes, autorisation)
    {
    }

    public override string TitreEcran => "Lignes d'exemple";

    public override string SousTitreEcran
        => "Écran de référence du socle : recherche serveur, pagination, formulaire latéral, suppression logique.";

    public override string DroitConsulter => Droits.ExemplesConsulter;

    public override string DroitModifier => Droits.ExemplesModifier;

    public override string DroitSupprimer => Droits.ExemplesSupprimer;

    protected override string TitreCreation => "Créer une ligne";

    protected override string TitreModification => "Modifier la ligne";

    protected override string EtatNouveau => "Nouvelle ligne.";

    protected override IReadOnlyList<Expression<Func<ExempleEntity, string?>>> ChampsFiltrables => Champs;

    protected override Expression<Func<ExempleEntity, ExempleLigne>> Projection
        => e => new ExempleLigne(e.Id, e.Libelle, e.Categorie, e.Montant, e.Note, e.UpdatedAt ?? e.CreatedAt);

    protected override Func<IQueryable<ExempleEntity>, IOrderedQueryable<ExempleEntity>> Tri
        => requete => requete.OrderBy(e => e.Categorie).ThenBy(e => e.Libelle);

    protected override Guid IdDe(ExempleLigne ligne) => ligne.Id;

    protected override string DescriptionDe(ExempleLigne ligne) => ligne.Libelle;

    protected override string DescriptionEntite(ExempleEntity entite) => entite.Libelle;

    protected override ExempleEntity CreerEntite() => new();

    protected override void Appliquer(ExempleEntity cible)
    {
        cible.Libelle = Libelle.Trim();
        cible.Categorie = Categorie.Trim();
        cible.Montant = decimal.Parse(Montant, NumberStyles.Number, CultureInfo.CurrentCulture);
        cible.Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
    }

    protected override void ViderFormulaire()
    {
        Libelle = string.Empty;
        Categorie = string.Empty;
        Montant = "0,00";
        Note = string.Empty;
    }

    protected override void ChargerFormulaire(ExempleLigne ligne)
    {
        Libelle = ligne.Libelle;
        Categorie = ligne.Categorie;
        Montant = ligne.Montant.ToString("0.00", CultureInfo.CurrentCulture);
        Note = ligne.Note ?? string.Empty;
    }

    protected override bool Valider()
    {
        MessageErreur = string.Empty;

        if (string.IsNullOrWhiteSpace(Libelle))
        {
            MessageErreur = "Le libellé est obligatoire.";
            return false;
        }

        if (Libelle.Trim().Length > 128)
        {
            MessageErreur = "Le libellé ne peut pas dépasser 128 caractères.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Categorie))
        {
            MessageErreur = "La catégorie est obligatoire.";
            return false;
        }

        if (Categorie.Trim().Length > 32)
        {
            MessageErreur = "La catégorie ne peut pas dépasser 32 caractères.";
            return false;
        }

        if (!decimal.TryParse(Montant, NumberStyles.Number, CultureInfo.CurrentCulture, out var montant))
        {
            MessageErreur = "Le montant doit être un nombre, séparateur décimal compris.";
            return false;
        }

        if (decimal.Round(montant, 2) != montant)
        {
            MessageErreur = "Le montant est limité à deux décimales.";
            return false;
        }

        if (Note.Trim().Length > 512)
        {
            MessageErreur = "La note ne peut pas dépasser 512 caractères.";
            return false;
        }

        return true;
    }
}

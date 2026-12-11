namespace Framework.WPF.ViewModels;

/// <summary>
/// Partie « état » de <see cref="CrudViewModelBase{TEntite, TLigne}"/> : les
/// réactions aux changements de propriétés et le rafraîchissement des boutons
/// dérivés. Tout est ici pour que l'écran n'ait jamais à appeler une notification
/// à la main.
/// </summary>
public abstract partial class CrudViewModelBase<TEntite, TLigne>
    where TEntite : class, Framework.Core.Domain.IEntity
    where TLigne : class
{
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
        OnPropertyChanged(nameof(BoutonExporterActif));
        OnPropertyChanged(nameof(BoutonPrecedenteActif));
        OnPropertyChanged(nameof(BoutonSuivanteActif));
    }

    private void notifierPagination()
    {
        OnPropertyChanged(nameof(TextePagination));
        OnPropertyChanged(nameof(BoutonPrecedenteActif));
        OnPropertyChanged(nameof(BoutonSuivanteActif));
    }
}

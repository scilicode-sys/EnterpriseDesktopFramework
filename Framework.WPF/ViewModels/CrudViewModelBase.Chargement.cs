using CommunityToolkit.Mvvm.Input;
using Framework.Core.Data;
using Framework.Core.Sync;
using Framework.WPF.Messages;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Partie « lecture » de <see cref="CrudViewModelBase{TEntite, TLigne}"/> :
/// chargement paginé, navigation de pages et rechargement demandé par un autre
/// poste (LISTEN/NOTIFY).
/// </summary>
public abstract partial class CrudViewModelBase<TEntite, TLigne>
    where TEntite : class, Framework.Core.Domain.IEntity
    where TLigne : class
{
    private bool _rechargementEnCours;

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
}

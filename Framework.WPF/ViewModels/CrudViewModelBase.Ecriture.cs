using CommunityToolkit.Mvvm.Input;
using Framework.Core.Data;
using Framework.Core.Notifications;
using Framework.Core.Rbac;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Partie « écriture » de <see cref="CrudViewModelBase{TEntite, TLigne}"/> :
/// enregistrer et supprimer, avec les gardes de droits, la portée DI par
/// opération et les pannes traduites en phrases d'écran.
/// </summary>
public abstract partial class CrudViewModelBase<TEntite, TLigne>
    where TEntite : class, Framework.Core.Domain.IEntity
    where TLigne : class
{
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
}

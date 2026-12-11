using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using Framework.Common.Reporting;
using Framework.Core.Data;
using Framework.Core.Rbac;
using Framework.WPF.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.WPF.ViewModels;

/// <summary>
/// Partie « export » de <see cref="CrudViewModelBase{TEntite, TLigne}"/> :
/// lecture de toutes les lignes filtrées (pas seulement la page affichée) et
/// écriture du fichier CSV, avec le droit d'export vérifié.
/// </summary>
public abstract partial class CrudViewModelBase<TEntite, TLigne>
    where TEntite : class, Framework.Core.Domain.IEntity
    where TLigne : class
{
    private static readonly Dictionary<(Type Ligne, string Chemin), Func<object, object?>> Accesseurs = new();

    /// <summary>Plafond de sécurité : au-delà, l'export pose une question de requête, pas de fichier.</summary>
    protected virtual int LignesExportMax => 20000;

    /// <summary>
    /// Lit <b>toutes</b> les lignes filtrées, pas seulement la page affichée, et les
    /// met en texte selon les colonnes de la grille. Partie testable de l'export :
    /// aucune boîte de dialogue, aucun fichier écrit.
    /// </summary>
    public async Task<(IReadOnlyList<string> Entetes, IReadOnlyList<IReadOnlyList<string>> Lignes)> ConstruireExportAsync(
        IReadOnlyList<ColonneCrud> colonnes,
        CancellationToken cancellationToken = default)
    {
        var entetes = colonnes.Select(c => c.Entete).ToList();
        var accesseurs = colonnes.Select(c => accesseurDe(c.Chemin)).ToList();
        var options = new CsvOptions();
        var textes = new List<IReadOnlyList<string>>();

        _projeter ??= Projection.Compile();

        await using var portee = _portes.CreateAsyncScope();
        var travail = portee.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var depot = travail.Repository<TEntite>();

        // Le dépôt plafonne une page à 200 lignes : un export les enchaîne, sinon
        // il ne contiendrait que ce que l'écran montre déjà.
        for (var page = 1; textes.Count < LignesExportMax; page++)
        {
            var resultat = await depot.PagedAsync(new PagedRequete<TEntite>
            {
                Page = page,
                TaillePage = PagedRequete<TEntite>.TailleMaximale,
                Filtre = Filtre,
                Predicat = Predicat,
                ChampsFiltrables = ChampsFiltrables,
                Tri = Tri,
            }, cancellationToken);

            if (resultat.Items.Count == 0)
            {
                break;
            }

            foreach (var entite in resultat.Items)
            {
                var ligne = _projeter(entite);
                textes.Add(accesseurs
                    .Select(accesseur => CsvExportService.Formater(accesseur(ligne), options))
                    .ToList());
            }

            if (page >= resultat.Pages)
            {
                break;
            }
        }

        return (entetes, textes);
    }

    /// <summary>Bouton « Exporter CSV » de <see cref="PageCrud"/> : colonnes passées en paramètre, droit vérifié.</summary>
    [RelayCommand]
    private async Task ExporterAsync(ColonneCrud[]? colonnes)
    {
        if (colonnes is null || colonnes.Length == 0)
        {
            MessageErreur = "Aucune colonne à exporter sur cet écran.";
            return;
        }

        try
        {
            Autorisation.Exiger(DroitExporter);

            EstOccupe = true;
            MessageErreur = string.Empty;

            var (entetes, lignes) = await ConstruireExportAsync(colonnes);

            if (lignes.Count == 0)
            {
                Etat = "Export vide : aucune ligne ne correspond au filtre.";
                return;
            }

            var dialogue = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exporter la liste en CSV",
                FileName = nomFichierExport(),
                DefaultExt = ".csv",
                Filter = "Fichier CSV (*.csv)|*.csv",
                AddExtension = true,
                OverwritePrompt = true,
            };

            if (dialogue.ShowDialog() != true)
            {
                Etat = "Export annulé.";
                return;
            }

            CsvExportService.Exporter(entetes, lignes, dialogue.FileName);

            var nombre = lignes.Count;
            Etat = $"{nombre} ligne{(nombre > 1 ? "s" : string.Empty)} exportée{(nombre > 1 ? "s" : string.Empty)} "
                + $"vers « {Path.GetFileName(dialogue.FileName)} ».";
        }
        catch (AutorisationRefuseeException)
        {
            MessageErreur = Refus("exporter cette liste");
        }
        catch (Exception ex)
        {
            MessageErreur = "Export impossible : vérifiez que le fichier n'est pas ouvert dans Excel.";
            Alertes.Error(ex.Message);
        }
        finally
        {
            EstOccupe = false;
        }
    }

    /// <summary>Nom de fichier proposé : le titre de l'écran, un horodatage, aucune date ambiguë.</summary>
    private string nomFichierExport()
    {
        var titre = string.Join(
            "-",
            TitreEcran.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

        return $"{titre.Trim()} {DateTime.Now:yyyy-MM-dd-HHmm}.csv";
    }

    /// <summary>
    /// Une colonne de grille est un chemin de liaison : la même chaîne sert à lire
    /// la ligne exportée. Une colonne à chemin imbriqué (« Client.Nom ») suit.
    /// </summary>
    private static Func<object, object?> accesseurDe(string chemin)
    {
        lock (Accesseurs)
        {
            if (Accesseurs.TryGetValue((typeof(TLigne), chemin), out var connu))
            {
                return connu;
            }

            Func<object, object?> accesseur = instance => instance;
            var type = typeof(TLigne);

            foreach (var nom in chemin.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                var propriete = type.GetProperty(nom, BindingFlags.Public | BindingFlags.Instance)
                    ?? throw new InvalidOperationException(
                        $"La colonne « {chemin} » n'existe pas sur {typeof(TLigne).Name}.");

                var precedent = accesseur;
                accesseur = instance => propriete.GetValue(precedent(instance));
                type = propriete.PropertyType;
            }

            Accesseurs[(typeof(TLigne), chemin)] = accesseur;
            return accesseur;
        }
    }
}

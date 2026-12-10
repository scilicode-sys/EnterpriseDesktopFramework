namespace Framework.Core.Sync;

/// <summary>
/// Écouteur du temps réel inter-postes. Les événements sont émis sur un fil
/// d'arrière-plan : la couche présentation doit maréchaliser elle-même sur son Dispatcher.
/// </summary>
public interface ISyncNotificationService : IAsyncDisposable
{
    event EventHandler<SyncNotificationDto>? EntityChanged;

    bool IsConnected { get; }

    /// <summary>Canal LISTEN/NOTIFY réellement écouté par ce poste.</summary>
    string Channel { get; }

    /// <summary>Identifiant de ce poste, comparé au champ « sender » pour l'anti-écho.</summary>
    string ClientSyncId { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Change le canal d'écoute à chaud : l'écoute en cours est arrêtée, la
    /// nouvelle connexion écoute le canal demandé, sans redémarrer le poste.
    /// Lève <see cref="ArgumentException"/> si le nom n'est pas un identifiant
    /// PostgreSQL sûr.
    /// </summary>
    Task ChangerCanalAsync(string canal, CancellationToken cancellationToken = default);

    bool IsFromSelf(SyncNotificationDto notification);
}

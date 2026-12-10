namespace Framework.Core.Sync;

/// <summary>
/// Écouteur du temps réel inter-postes. Les événements sont émis sur un fil
/// d'arrière-plan : la couche présentation doit maréchaliser elle-même sur son Dispatcher.
/// </summary>
/// <remarks>
/// Le canal n'est plus réglable : il vient de la constante du socle
/// (<c>SyncNotifySql.CanalParDefaut</c>), la même que celle écrite dans les
/// triggers des migrations. Un canal choisi par poste arrêtait de recevoir les
/// notifications sans aucune erreur — d'où le retrait de ce réglage.
/// </remarks>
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

    bool IsFromSelf(SyncNotificationDto notification);
}

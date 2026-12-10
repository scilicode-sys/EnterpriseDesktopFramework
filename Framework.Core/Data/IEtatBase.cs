namespace Framework.Core.Data;

/// <summary>
/// État du schéma d'une base déjà joignable. Un poste dont les tables sont
/// plus anciennes que le modèle n'a pas une panne réseau : il lui manque une
/// migration, et l'écran doit le dire avant toute tentative de connexion.
/// </summary>
public interface IEtatBase
{
    /// <summary>Migrations déclarées dans l'assembly mais jamais appliquées à la base.</summary>
    Task<IReadOnlyList<string>> MigrationsEnAttenteAsync(CancellationToken cancellationToken = default);
}

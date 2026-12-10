using System.Net.Sockets;
using Framework.Core.Data;
using Npgsql;

namespace Framework.Data.Diagnostics;

/// <summary>
/// Famille d'une panne d'accès à la base. Un écran qui range tout sous
/// « serveur injoignable » fait reconfigurer un poste dont la seule faute est
/// un mot de passe PostgreSQL ou une migration non passée.
/// </summary>
public enum PanneBase
{
    /// <summary>Le serveur ne répond pas : réseau coupé, service arrêté, délai dépassé.</summary>
    Reseau,

    /// <summary>Le serveur répond mais refuse le compte, le mot de passe ou la base demandés.</summary>
    Authentification,

    /// <summary>La base répond ; c'est son schéma qui ne correspond pas au modèle.</summary>
    SchemaAbsent,

    /// <summary>Aucune des trois : l'erreur se remonte telle quelle.</summary>
    Autre,
}

/// <summary>
/// Classe une exception d'accès aux données sans jamais la masquer : l'appelant
/// choisit sa phrase, la trame d'origine reste disponible pour le journal.
/// </summary>
public static class DiagnosticConnexion
{
    public static PanneBase Classer(Exception exception)
    {
        foreach (var cause in causes(exception))
        {
            switch (cause)
            {
                case SchemaNonInstalleException:
                    return PanneBase.SchemaAbsent;

                // PostgresException descend de NpgsqlException : ce cas passe d'abord,
                // sinon toute erreur SQL deviendrait une panne réseau.
                case PostgresException erreur:
                    return classerPostgres(erreur);

                case NpgsqlException:
                case SocketException:
                case TimeoutException:
                    return PanneBase.Reseau;
            }
        }

        return PanneBase.Autre;
    }

    private static PanneBase classerPostgres(PostgresException erreur) => erreur.SqlState switch
    {
        PostgresErrorCodes.UndefinedTable
            or PostgresErrorCodes.UndefinedColumn
            or PostgresErrorCodes.InvalidSchemaName => PanneBase.SchemaAbsent,

        PostgresErrorCodes.InvalidPassword
            or PostgresErrorCodes.InvalidAuthorizationSpecification
            or PostgresErrorCodes.InvalidCatalogName
            or PostgresErrorCodes.InsufficientPrivilege => PanneBase.Authentification,

        PostgresErrorCodes.CannotConnectNow
            or PostgresErrorCodes.TooManyConnections
            or PostgresErrorCodes.ConnectionFailure => PanneBase.Reseau,

        _ => PanneBase.Autre,
    };

    /// <summary>L'exception, puis ses causes, en dépliant les agrégats sans boucler sur un cycle.</summary>
    private static IEnumerable<Exception> causes(Exception exception)
    {
        var vus = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pile = new Stack<Exception>();
        pile.Push(exception);

        while (pile.Count > 0 && vus.Count < 16)
        {
            var courant = pile.Pop();

            if (!vus.Add(courant))
            {
                continue;
            }

            yield return courant;

            if (courant is AggregateException agregee)
            {
                foreach (var interne in agregee.InnerExceptions)
                {
                    pile.Push(interne);
                }

                continue;
            }

            if (courant.InnerException is { } cause)
            {
                pile.Push(cause);
            }
        }
    }
}

namespace Framework.Core.Data;

/// <summary>
/// Un autre poste a écrit la même ligne pendant la saisie : l'écriture est refusée
/// <b>en bloc</b>, jamais appliquée à moitié. Ce n'est ni une panne réseau ni un
/// défaut de réglages — le poste qui la subit doit relire la ligne, pas insister.
/// </summary>
public sealed class ConflitEntrePostesException : Exception
{
    private const string Suite =
        "Rien n'a été écrit : rechargez la liste, relisez la valeur affichée, puis recommencez.";

    public ConflitEntrePostesException(IReadOnlyList<string> entitesEnConflit, Exception? innerException = null)
        : base(Phrase(entitesEnConflit.Count), innerException)
    {
        EntitesEnConflit = entitesEnConflit;
    }

    /// <summary>
    /// Noms des types d'entités touchés. Élément de journal, jamais de fenêtre :
    /// un nom de classe ne se montre pas à l'Exploitant.
    /// </summary>
    public IReadOnlyList<string> EntitesEnConflit { get; }

    private static string Phrase(int nombre)
        => nombre > 1
            ? $"Plusieurs lignes que vous modifiez viennent d'être changées par un autre poste. {Suite}"
            : "La ligne que vous modifiez vient d'être changée par un autre poste. " + Suite;
}

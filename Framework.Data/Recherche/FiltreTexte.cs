using System.Linq.Expressions;
using System.Reflection;
using Framework.Core.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace Framework.Data.Recherche;

/// <summary>
/// Compose le prédicat d'une recherche texte sur plusieurs colonnes.
/// </summary>
/// <remarks>
/// Deux traductions pour une seule règle :
/// <list type="bullet">
///   <item>PostgreSQL : <c>unaccent(colonne) ILIKE '%motif%'</c> — la base compare
///   sans accent et sans casse, sur l'index de la colonne quand il existe.</item>
///   <item>Autre fournisseur (EF InMemory des tests) : la même règle en mémoire via
///   <see cref="RechercheTexte.Contient"/>, pour que la suite mesure le comportement
///   réel de l'écran sans PostgreSQL.</item>
/// </list>
/// </remarks>
internal static class FiltreTexte
{
    private static readonly PropertyInfo Fonctions = typeof(EF).GetProperty(nameof(EF.Functions))!;

    private static readonly MethodInfo ILike = typeof(NpgsqlDbFunctionsExtensions)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .First(m => m.Name == nameof(NpgsqlDbFunctionsExtensions.ILike)
                    && m.GetParameters().Length == 3
                    && m.GetParameters()[2].ParameterType == typeof(string));

    private static readonly MethodInfo Unaccent = typeof(NpgsqlFullTextSearchDbFunctionsExtensions)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .First(m => m.Name == nameof(NpgsqlFullTextSearchDbFunctionsExtensions.Unaccent)
                    && m.GetParameters().Length == 2);

    private static readonly MethodInfo MethodeContient = typeof(RechercheTexte)
        .GetMethod(nameof(RechercheTexte.Contient), new[] { typeof(string), typeof(string) })!;

    public static Expression<Func<T, bool>> Contient<T>(
        IReadOnlyList<Expression<Func<T, string?>>> champs,
        string filtre,
        bool postgres)
    {
        var parametre = Expression.Parameter(typeof(T), "e");
        var motif = "%" + echapper(RechercheTexte.Normaliser(filtre)) + "%";
        Expression? corps = null;

        foreach (var champ in champs)
        {
            var valeur = (Expression)new RemplacerParametre(champ.Parameters[0], parametre).Visit(champ.Body)!;

            if (valeur.Type != typeof(string))
            {
                valeur = Expression.Convert(valeur, typeof(string));
            }

            Expression test;

            if (postgres)
            {
                // EF.Functions est un point d'entrée statique : la propriété se lit
                // sur le type, pas sur une instance.
                var fonctions = Expression.Property(null, Fonctions);
                var sansAccent = Expression.Call(Unaccent, fonctions, valeur);
                test = Expression.Call(ILike, fonctions, sansAccent, Expression.Constant(motif));
            }
            else
            {
                test = Expression.Call(MethodeContient, valeur, Expression.Constant(filtre.Trim()));
            }

            corps = corps is null ? test : Expression.OrElse(corps, test);
        }

        return Expression.Lambda<Func<T, bool>>(corps!, parametre);
    }

    /// <summary>
    /// Un « % » tapé dans la recherche doit se chercher, pas tout ramener : les
    /// jokers de <c>LIKE</c> sont neutralisés. <c>unaccent</c> n'enlève pas ce
    /// traitement, l'échappement reste celui de PostgreSQL (antislash).
    /// </summary>
    private static string echapper(string texte)
        => texte
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Remplace le paramètre d'un champ par le paramètre commun du prédicat.</summary>
    private sealed class RemplacerParametre : ExpressionVisitor
    {
        private readonly ParameterExpression _ancien;
        private readonly ParameterExpression _nouveau;

        public RemplacerParametre(ParameterExpression ancien, ParameterExpression nouveau)
        {
            _ancien = ancien;
            _nouveau = nouveau;
        }

        protected override Expression VisitParameter(ParameterExpression node)
            => ReferenceEquals(node, _ancien) ? _nouveau : base.VisitParameter(node);
    }
}

using DeviceTransfers.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;

namespace DeviceTransfers.Persistence;

/// <summary>
/// Text matching inside database queries that folds Azerbaijani letters the way SearchHelper does in memory.
/// </summary>
public static class SearchSql
{
    // The same pairs as SearchHelper.NormalizeForSearch. ILIKE takes care of the case
    private const string From = "ƏəĞğÜüŞşıİÖöÇç";
    private const string To = "EeGgUuSsiIOoCc";

    // Usable only inside a query, where it becomes translate()
    public static string Fold(string? text) => throw new NotSupportedException("SearchSql.Fold runs only inside a database query.");

    // Goes to ILike together with a pattern from Contains. Without it the provider tells PostgreSQL that the pattern
    // has no escape character, and a search for "100%" would look for a backslash
    public const string Escape = @"\";

    // A LIKE pattern that finds the folded term anywhere, with the term's own wildcards taken literally
    public static string Contains(string term) =>
        "%" + SearchHelper.NormalizeForSearch(term.Trim()).Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";

    public static void AddSearchFold(this ModelBuilder modelBuilder)
    {
        modelBuilder.HasDbFunction(typeof(SearchSql).GetMethod(nameof(Fold))!)
            .HasTranslation(args => new SqlFunctionExpression(
                "translate",
                [args[0], new SqlFragmentExpression($"'{From}'"), new SqlFragmentExpression($"'{To}'")],
                nullable: true,
                argumentsPropagateNullability: [true, false, false],
                typeof(string),
                args[0].TypeMapping));
    }
}

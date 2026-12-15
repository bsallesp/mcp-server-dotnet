using System.Text;
using System.Text.RegularExpressions;

namespace McpServer.Data;

/// <summary>
/// The only place user-supplied SQL is allowed through. The guard is a narrow
/// contract, not a SQL parser: one SELECT, no comments, no writes, allowlisted
/// tables, and a row cap applied by wrapping the statement.
/// </summary>
public static class SqlGuard
{
    /// <summary>Hard cap on returned rows. The wrapper query enforces it.</summary>
    public const int MaxRows = 50;

    /// <summary>Maximum SQL input length, to bound parsing work per tool call.</summary>
    public const int MaxSqlLength = 4096;

    private static readonly HashSet<string> AllowedTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "customers",
        "orders",
    };

    private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "insert", "update", "delete", "drop", "alter", "create", "replace", "truncate",
        "attach", "detach", "pragma", "vacuum", "into", "grant", "revoke", "exec",
        "execute", "call", "merge", "load_extension", "writefile", "readfile",
    };

    /// <summary>Words that can never be an alias, so the FROM-list scan stops on them.</summary>
    private static readonly HashSet<string> ReservedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "select", "from", "join", "on", "where", "group", "order", "having", "limit", "offset",
        "union", "except", "intersect", "inner", "left", "right", "full", "outer", "cross",
        "natural", "using", "as", "and", "or", "not", "null", "is", "in", "like", "between",
        "exists", "case", "when", "then", "else", "end", "distinct", "all", "asc", "desc",
        "window", "fetch", "first", "next", "rows", "only", "returning", "with",
    };

    private static readonly Regex TokenPattern = new(
        @"[A-Za-z_][A-Za-z0-9_$]*|[(),;]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Validates <paramref name="sql"/> and returns the statement to execute,
    /// already wrapped in a row-limited subquery.
    /// </summary>
    public static SqlGuardResult Validate(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return SqlGuardResult.Reject("SQL is required.");
        }

        var statement = sql.Trim();
        if (statement.Length > MaxSqlLength)
        {
            return SqlGuardResult.Reject($"SQL exceeds the {MaxSqlLength}-character limit.");
        }

        var masked = MaskStringLiterals(statement).Trim();

        if (masked.Contains("--", StringComparison.Ordinal) || masked.Contains("/*", StringComparison.Ordinal))
        {
            return SqlGuardResult.Reject("Comments are not allowed.");
        }

        var semicolon = masked.IndexOf(';');
        if (semicolon >= 0)
        {
            if (semicolon != masked.Length - 1)
            {
                return SqlGuardResult.Reject("Only one statement is allowed.");
            }

            statement = statement[..^1].TrimEnd();
            masked = masked[..^1].TrimEnd();
        }

        if (masked.Length == 0)
        {
            return SqlGuardResult.Reject("SQL is required.");
        }

        var tokens = TokenPattern.Matches(masked).Select(match => match.Value).ToArray();

        if (tokens.Length == 0 || !string.Equals(tokens[0], "select", StringComparison.OrdinalIgnoreCase))
        {
            return SqlGuardResult.Reject("Only SELECT statements are allowed.");
        }

        foreach (var token in tokens)
        {
            if (ForbiddenKeywords.Contains(token))
            {
                return SqlGuardResult.Reject($"Keyword '{token}' is not allowed.");
            }
        }

        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var isFrom = string.Equals(token, "from", StringComparison.OrdinalIgnoreCase);
            var isJoin = string.Equals(token, "join", StringComparison.OrdinalIgnoreCase);

            if (!isFrom && !isJoin)
            {
                continue;
            }

            var index = i + 1;
            if (index >= tokens.Length)
            {
                return SqlGuardResult.Reject("Incomplete FROM/JOIN clause.");
            }

            if (tokens[index] == "(")
            {
                return SqlGuardResult.Reject("Subqueries are not allowed.");
            }

            var reject = CheckTable(tokens[index]);
            if (reject is not null)
            {
                return SqlGuardResult.Reject(reject);
            }

            if (!isFrom)
            {
                continue;
            }

            // A FROM clause may list more tables with commas: FROM a, b, c
            index++;
            while (index < tokens.Length)
            {
                var current = tokens[index];

                if (IsIdentifier(current) && !ReservedWords.Contains(current))
                {
                    index++; // alias
                    continue;
                }

                if (current != ",")
                {
                    break;
                }

                index++;
                if (index >= tokens.Length)
                {
                    return SqlGuardResult.Reject("Incomplete FROM clause.");
                }

                if (tokens[index] == "(")
                {
                    return SqlGuardResult.Reject("Subqueries are not allowed.");
                }

                reject = CheckTable(tokens[index]);
                if (reject is not null)
                {
                    return SqlGuardResult.Reject(reject);
                }

                index++;
            }
        }

        return SqlGuardResult.Accept($"SELECT * FROM ({statement}) AS guarded LIMIT {MaxRows}");
    }

    private static string? CheckTable(string table)
    {
        if (!IsIdentifier(table))
        {
            return $"'{table}' is not a valid table reference.";
        }

        if (table.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase))
        {
            return "System tables are not allowlisted.";
        }

        return AllowedTables.Contains(table)
            ? null
            : $"Table '{table}' is not allowlisted. Allowed: customers, orders.";
    }

    private static bool IsIdentifier(string token) =>
        token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');

    /// <summary>
    /// Replaces the contents of single-quoted literals with 'x', keeping the
    /// string length and quotes so offsets still line up with the raw SQL.
    /// This keeps values such as 'DROP TABLE' from tripping the keyword scan.
    /// </summary>
    private static string MaskStringLiterals(string sql)
    {
        var builder = new StringBuilder(sql.Length);
        var inLiteral = false;

        for (var i = 0; i < sql.Length; i++)
        {
            var character = sql[i];

            if (character == '\'')
            {
                builder.Append(character);

                if (inLiteral && i + 1 < sql.Length && sql[i + 1] == '\'')
                {
                    builder.Append('\'');
                    i++;
                    continue;
                }

                inLiteral = !inLiteral;
                continue;
            }

            builder.Append(inLiteral ? 'x' : character);
        }

        return builder.ToString();
    }
}

/// <summary>Outcome of <see cref="SqlGuard.Validate"/>.</summary>
/// <param name="IsValid">True when the statement may run.</param>
/// <param name="Statement">The wrapped, row-limited statement to execute.</param>
/// <param name="Reason">Why the statement was rejected, when it was.</param>
public readonly record struct SqlGuardResult(bool IsValid, string? Statement, string? Reason)
{
    public static SqlGuardResult Reject(string reason) => new(false, null, reason);

    public static SqlGuardResult Accept(string statement) => new(true, statement, null);
}

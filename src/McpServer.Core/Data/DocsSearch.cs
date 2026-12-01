namespace McpServer.Data;

/// <summary>
/// Keyword search over the bundled markdown documentation. Deliberately naive:
/// it works for a handful of files and would not for ten thousand, which is
/// exactly the trade-off described in docs/architecture.md.
/// </summary>
public sealed class DocsSearch
{
    private const int SnippetLength = 600;

    private readonly string _root;

    /// <summary>Uses <c>MCP_DOCS_PATH</c>, then the copied <c>docs</c> folder, then the repo root.</summary>
    public DocsSearch()
        : this(DefaultRoot())
    {
    }

    /// <param name="root">Directory containing the markdown files to index.</param>
    public DocsSearch(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = root;
    }

    /// <summary>
    /// Returns the best matching snippets as markdown. Never throws: an empty or
    /// unmatched query returns a readable message the model can act on.
    /// </summary>
    public string Search(string query, int maxResults = 3)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "Provide a query, for example 'stdio transport' or 'sql allowlist'.";
        }

        var terms = query
            .Split([' ', ',', '.', ';', ':', '?', '!', '-', '/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Select(term => term.ToLowerInvariant())
            .Where(term => term.Length > 1)
            .Distinct()
            .ToArray();

        if (terms.Length == 0)
        {
            return $"No searchable terms in '{query}'.";
        }

        if (!Directory.Exists(_root))
        {
            return $"Documentation folder '{_root}' was not found.";
        }

        var matches = Directory
            .EnumerateFiles(_root, "*.md", SearchOption.AllDirectories)
            .Select(file => Score(file, terms))
            .Where(match => match.Score > 0)
            .OrderByDescending(match => match.Score)
            .ThenBy(match => match.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(maxResults, 1, 5))
            .ToArray();

        if (matches.Length == 0)
        {
            var available = Directory
                .EnumerateFiles(_root, "*.md", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(_root, file))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

            return $"No documents matched '{query}'. Available: {string.Join(", ", available)}";
        }

        return string.Join(
            Environment.NewLine + Environment.NewLine,
            matches.Select(match => $"### {match.Title}{Environment.NewLine}`{match.RelativePath}`{Environment.NewLine}{Environment.NewLine}{match.Snippet}"));
    }

    private (string RelativePath, string Title, string Snippet, int Score) Score(string file, string[] terms)
    {
        var relativePath = Path.GetRelativePath(_root, file).Replace('\\', '/');
        string content;

        try
        {
            content = File.ReadAllText(file);
        }
        catch (IOException)
        {
            return (relativePath, relativePath, string.Empty, 0);
        }

        var lowered = content.ToLowerInvariant();
        var score = 0;

        foreach (var term in terms)
        {
            score += CountOccurrences(lowered, term) * 3;

            if (relativePath.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                score += 5;
            }
        }

        if (score == 0)
        {
            return (relativePath, relativePath, string.Empty, 0);
        }

        return (relativePath, Title(content, relativePath), Snippet(content, lowered, terms), score);
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var index = haystack.IndexOf(needle, StringComparison.Ordinal);

        while (index >= 0)
        {
            count++;
            index = haystack.IndexOf(needle, index + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    private static string Title(string content, string fallback)
    {
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('#'))
            {
                var title = trimmed.TrimStart('#').Trim();
                if (title.Length > 0)
                {
                    return title;
                }
            }
        }

        return fallback;
    }

    private static string Snippet(string content, string lowered, string[] terms)
    {
        var trimmed = content.Trim();
        if (trimmed.Length <= SnippetLength)
        {
            return trimmed;
        }

        var first = lowered.IndexOf(terms[0], StringComparison.Ordinal);
        foreach (var term in terms)
        {
            var index = lowered.IndexOf(term, StringComparison.Ordinal);
            if (index >= 0 && (first < 0 || index < first))
            {
                first = index;
            }
        }

        if (first < 0)
        {
            return trimmed[..SnippetLength].TrimEnd() + "…";
        }

        var start = Math.Max(0, first - 200);

        // Start on a line boundary so the snippet never opens mid-sentence.
        var lineBreak = trimmed.LastIndexOf('\n', Math.Max(0, Math.Min(start, trimmed.Length - 1)));
        if (lineBreak >= 0)
        {
            start = lineBreak + 1;
        }

        var length = Math.Min(SnippetLength, trimmed.Length - start);
        var excerpt = trimmed.Substring(start, length).Trim();

        return (start > 0 ? "…" : string.Empty) + excerpt + (start + length < trimmed.Length ? "…" : string.Empty);
    }

    private static string DefaultRoot()
    {
        var configured = Environment.GetEnvironmentVariable("MCP_DOCS_PATH");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        for (var depth = 0; depth < 7 && candidate is not null; depth++)
        {
            var docs = Path.Combine(candidate.FullName, "docs");
            if (Directory.Exists(docs))
            {
                return docs;
            }

            candidate = candidate.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "docs");
    }
}

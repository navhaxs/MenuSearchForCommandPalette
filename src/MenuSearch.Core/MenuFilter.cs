namespace MenuSearch.Core;

public static class MenuFilter
{
    /// <summary>
    /// Empty or whitespace query: all commands in menu order. Otherwise fuzzy-matches the full path,
    /// best score first (ties keep menu order). Result is capped at <paramref name="max"/>.
    /// </summary>
    public static IReadOnlyList<MenuCommand> Apply(IReadOnlyList<MenuCommand> commands, string query, int max)
    {
        query = query.Trim();
        if (query.Length == 0)
        {
            return commands.Take(max).ToArray();
        }

        return commands
            .Select(command => (command, score: FuzzyMatcher.Score(query, command.DisplayPath)))
            .Where(x => x.score >= 0)
            .OrderByDescending(x => x.score)
            .Take(max)
            .Select(x => x.command)
            .ToArray();
    }
}

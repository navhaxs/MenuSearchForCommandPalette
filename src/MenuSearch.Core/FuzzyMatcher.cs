namespace MenuSearch.Core;

public static class FuzzyMatcher
{
    private const int CharScore = 100;
    private const int WordStartBonus = 60;
    private const int ConsecutiveBonus = 30;

    /// <summary>
    /// Case-insensitive subsequence match. Returns -1 when the query does not match, 0 for an
    /// empty query, otherwise a positive score where higher is better.
    /// </summary>
    public static int Score(string query, string text)
    {
        if (query.Length == 0)
        {
            return 0;
        }

        var score = 0;
        var textIndex = 0;
        var previousMatch = -2;

        foreach (var q in query)
        {
            var found = -1;
            for (var i = textIndex; i < text.Length; i++)
            {
                if (char.ToUpperInvariant(text[i]) == char.ToUpperInvariant(q))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                return -1;
            }

            score += CharScore;
            if (IsWordStart(text, found))
            {
                score += WordStartBonus;
            }

            if (found == previousMatch + 1)
            {
                score += ConsecutiveBonus;
            }

            previousMatch = found;
            textIndex = found + 1;
        }

        return Math.Max(1, score - text.Length);
    }

    private static bool IsWordStart(string text, int index)
        => index == 0 || !char.IsLetterOrDigit(text[index - 1]);
}

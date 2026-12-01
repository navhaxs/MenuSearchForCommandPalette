using System.Text;

namespace MenuSearch.Core;

public static class MenuText
{
    /// <summary>
    /// Splits off the shortcut after the first tab and strips '&amp;' mnemonics ('&amp;&amp;' is a literal '&amp;').
    /// </summary>
    public static string Clean(string raw, out string? shortcut)
    {
        var tab = raw.IndexOf('\t');
        shortcut = null;
        if (tab >= 0)
        {
            var hint = raw[(tab + 1)..].Trim();
            shortcut = hint.Length == 0 ? null : hint;
            raw = raw[..tab];
        }

        var text = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '&')
            {
                text.Append(raw[i]);
            }
            else if (i + 1 < raw.Length && raw[i + 1] == '&')
            {
                text.Append('&');
                i++;
            }
        }

        return text.ToString().Trim();
    }
}

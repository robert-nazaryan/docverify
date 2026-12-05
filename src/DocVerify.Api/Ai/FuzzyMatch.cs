using System.Text;

namespace DocVerify.Api.Ai;

public static class FuzzyMatch
{
    // how well `pattern` occurs somewhere inside `text`: 1 = exact substring, 0 = nothing alike.
    // computed as 1 - (edits needed to turn pattern into the closest substring of text) / pattern length.
    // case and whitespace differences are ignored.
    public static double Similarity(string pattern, string text)
    {
        var p = Normalize(pattern);
        var t = Normalize(text);
        if (p.Length == 0)
            return 0;
        if (t.Contains(p, StringComparison.Ordinal))
            return 1;

        // levenshtein where the match may start anywhere in text (first row is all zeros)
        // and end anywhere (take the min of the last row). O(p * t), fine for a quote vs one page.
        var prev = new int[t.Length + 1];
        var curr = new int[t.Length + 1];
        for (var i = 1; i <= p.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= t.Length; j++)
            {
                var cost = p[i - 1] == t[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }

        var distance = prev.Min();
        return Math.Max(0, 1 - (double)distance / p.Length);
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        var lastWasSpace = true;
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                    sb.Append(' ');
                lastWasSpace = true;
            }
            else
            {
                sb.Append(char.ToLowerInvariant(c));
                lastWasSpace = false;
            }
        }
        return sb.ToString().TrimEnd();
    }
}

namespace CorrespondenceHub.Core;

public enum DiffKind { Same, Removed, Added }

public sealed record DiffSegment(DiffKind Kind, string Text);

/// <summary>Word-level diff (old → new) for a friendly inline "what Claude changed" view.</summary>
public static class TextDiff
{
    public static IReadOnlyList<DiffSegment> Words(string oldText, string newText)
    {
        var a = Tokenize(oldText ?? "");
        var b = Tokenize(newText ?? "");
        int n = a.Count, m = b.Count;

        // Longest common subsequence (suffix DP) over word/whitespace tokens.
        var dp = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);

        var segs = new List<DiffSegment>();
        var sb = new System.Text.StringBuilder();
        DiffKind cur = DiffKind.Same;
        void Flush() { if (sb.Length > 0) { segs.Add(new DiffSegment(cur, sb.ToString())); sb.Clear(); } }
        void Emit(DiffKind k, string s) { if (k != cur) { Flush(); cur = k; } sb.Append(s); }

        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[x] == b[y]) { Emit(DiffKind.Same, a[x]); x++; y++; }
            else if (dp[x + 1, y] >= dp[x, y + 1]) { Emit(DiffKind.Removed, a[x]); x++; }
            else { Emit(DiffKind.Added, b[y]); y++; }
        }
        while (x < n) { Emit(DiffKind.Removed, a[x]); x++; }
        while (y < m) { Emit(DiffKind.Added, b[y]); y++; }
        Flush();
        return segs;
    }

    // Words and whitespace runs as separate tokens, so concatenating segments restores the text.
    private static List<string> Tokenize(string s)
    {
        var list = new List<string>();
        int i = 0;
        while (i < s.Length)
        {
            int start = i;
            bool ws = char.IsWhiteSpace(s[i]);
            while (i < s.Length && char.IsWhiteSpace(s[i]) == ws) i++;
            list.Add(s.Substring(start, i - start));
        }
        return list;
    }
}

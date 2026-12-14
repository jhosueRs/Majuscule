using System.Text;
using System.Text.RegularExpressions;

namespace TextCase;

public enum TransformKind { Upper = 0, Lower = 1, Title = 2, Sentence = 3, Invert = 4 }

public static class TransformEngine
{
    private static readonly HashSet<string> SmallWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a","an","and","as","at","but","by","for","if","in","nor","of","on","or","per","the","to","via","vs","with"
    };

    // Letters/digits with optional apostrophe suffixes (don't, O'Neil). Hyphens split words.
    private static readonly Regex WordRx = new(@"[\p{L}\p{N}]+(?:['’][\p{L}]+)*", RegexOptions.Compiled);

    public static string DisplayName(TransformKind k) => k switch
    {
        TransformKind.Upper => "UPPERCASE",
        TransformKind.Lower => "lowercase",
        TransformKind.Title => "Title Case",
        TransformKind.Sentence => "Sentence case",
        TransformKind.Invert => "InVeRt CaSe",
        _ => k.ToString()
    };

    public static string Apply(TransformKind kind, string text, bool keepSmallWordsLower = true) => kind switch
    {
        TransformKind.Upper => text.ToUpperInvariant(),
        TransformKind.Lower => text.ToLowerInvariant(),
        TransformKind.Title => Title(text, keepSmallWordsLower),
        TransformKind.Sentence => Sentence(text),
        TransformKind.Invert => Invert(text),
        _ => text
    };

    private static string Invert(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
            sb.Append(char.IsUpper(c) ? char.ToLowerInvariant(c) : char.IsLower(c) ? char.ToUpperInvariant(c) : c);
        return sb.ToString();
    }

    private static string Title(string s, bool keepSmall)
    {
        var matches = WordRx.Matches(s);
        if (matches.Count == 0) return s;

        var sb = new StringBuilder(s.Length);
        int pos = 0;
        for (int i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            sb.Append(s, pos, m.Index - pos);
            string w = m.Value.ToLowerInvariant();
            bool small = keepSmall && i > 0 && i < matches.Count - 1 && SmallWords.Contains(w);
            sb.Append(small ? w : char.ToUpperInvariant(w[0]) + w[1..]);
            pos = m.Index + m.Length;
        }
        sb.Append(s, pos, s.Length - pos);
        return sb.ToString();
    }

    private static string Sentence(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool cap = true;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsLetter(c))
            {
                sb.Append(cap ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
                cap = false;
                continue;
            }
            sb.Append(c);
            if (char.IsDigit(c)) cap = false;
            else if (c == '\n' || c == '\r') cap = true;
            else if (c is '.' or '!' or '?' or '…')
            {
                bool end = i + 1 >= s.Length;
                if (end || char.IsWhiteSpace(s[i + 1]) || s[i + 1] is '"' or '\'' or ')' or '”' or '’')
                    cap = true;
            }
        }
        return sb.ToString();
    }
}

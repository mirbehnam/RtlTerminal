using System.Text;

namespace RtlTerminal;

// Adapted from Telegram Android's DictationTranscript: final segments can echo text
// already written, and pauses/session restarts can repeat a whole phrase or its
// suffix/prefix. Keep one committed transcript and de-duplicate each new segment
// against it instead of appending the same words twice.
internal sealed class VoiceTranscript
{
    private readonly StringBuilder _committed = new();
    private static readonly HashSet<string> FunctionWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "the", "but", "so", "or", "to", "of", "in", "on", "at", "for", "with", "it", "it's",
        "that", "this", "these", "those", "then", "than", "also", "because", "which", "who", "if", "when", "while",
        "just", "like", "is", "are", "was", "were", "be", "been", "we", "you", "they", "he", "she", "my", "our",
        "your", "their", "his", "her", "not", "as", "what", "how", "why", "where", "there", "here", "now", "do",
        "does", "did", "have", "has", "had", "will", "would", "can", "could", "should", "maybe", "really", "very",
        "too"
    };

    internal string Text => _committed.ToString();

    internal void Reset() => _committed.Clear();

    // Replaces the committed text (e.g. after a streaming session wrote the
    // transcript directly), so later segments de-duplicate against what is visible.
    internal void Sync(string text)
    {
        _committed.Clear();
        _committed.Append((text ?? "").Trim());
    }

    /// <summary>Adds a final segment and returns the text to append (including its leading space, if any).</summary>
    internal string Append(string segment)
    {
        var add = DedupAgainst(_committed.ToString(), (segment ?? "").Trim());
        if (add.Length == 0) return "";
        // A single echoed word at a segment boundary is the usual pause artifact. A
        // sentence end would make a repeated word a new sentence, so keep that one.
        if (add.Length > 0)
        {
            var before = Words(_committed.ToString());
            var incoming = Words(add);
            if (before.Count > 0 && incoming.Count > 0 && before[^1] == incoming[0] &&
                !EndsSentence(_committed.ToString()))
                add = DropWords(add, 1);
        }
        if (add.Length == 0) return "";
        var joined = Join(_committed.ToString(), add);
        var delta = joined[Math.Min(_committed.Length, joined.Length)..];
        _committed.Clear();
        _committed.Append(joined);
        return delta;
    }

    // Removes from add what base already ends with: a whole echo, a repeated tail,
    // or an overlap of at least three words. Two-word repeats are kept because they
    // may be legitimate ("you know").
    private static string DedupAgainst(string baseText, string add)
    {
        if (baseText.Length == 0 || add.Length == 0) return add;
        var b = Words(baseText);
        var a = Words(add);
        if (a.Count == 0) return add;
        if (b.Count >= 2 && StartsWithWords(a, b, b.Count)) return DropWords(add, b.Count);
        if (a.Count >= 3 && a.Count <= b.Count && EndsWithWords(b, a)) return "";
        var max = Math.Min(16, Math.Min(a.Count, b.Count));
        for (var k = max; k >= 3; k--)
        {
            var match = true;
            for (var i = 0; i < k; i++)
            {
                if (b[b.Count - k + i] != a[i]) { match = false; break; }
            }
            if (match) return DropWords(add, k);
        }
        return add;
    }

    private static string Join(string a, string b)
    {
        a = (a ?? "").Trim();
        b = (b ?? "").Trim();
        if (a.Length == 0) return b;
        if (b.Length == 0) return a;
        var last = a[^1];
        var sentenceEnd = last is '.' or '?' or '!' or '…' or '؟';
        var first = b[0];
        if (sentenceEnd)
        {
            if (char.IsLower(first)) b = char.ToUpperInvariant(first) + b[1..];
        }
        else if (char.IsUpper(first))
        {
            var end = 1;
            while (end < b.Length && (char.IsLetter(b[end]) || b[end] == '\'')) end++;
            var word = b[..end].ToLowerInvariant();
            var restLower = b[1..end].ToLowerInvariant() == b[1..end];
            if (restLower && FunctionWords.Contains(word)) b = char.ToLowerInvariant(first) + b[1..];
        }
        return a + " " + b;
    }

    private static bool EndsSentence(string text)
    {
        for (var i = text.Length - 1; i >= 0; i--)
        {
            if (char.IsWhiteSpace(text[i])) continue;
            return text[i] is '.' or '?' or '!' or '…' or '؟';
        }
        return false;
    }

    private static List<string> Words(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = Normalize(word);
            if (normalized.Length > 0) result.Add(normalized);
        }
        return result;
    }

    private static string Normalize(string word)
    {
        var buffer = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (char.IsLetterOrDigit(c) || c == '\'') buffer.Append(char.ToLowerInvariant(c));
        }
        return buffer.ToString().Replace('ي', 'ی').Replace('ك', 'ک');
    }

    private static bool StartsWithWords(List<string> words, List<string> prefix, int count)
    {
        if (count <= 0 || words.Count < count || prefix.Count < count) return false;
        for (var i = 0; i < count; i++) if (words[i] != prefix[i]) return false;
        return true;
    }

    private static bool EndsWithWords(List<string> words, List<string> suffix)
    {
        if (suffix.Count > words.Count) return false;
        var offset = words.Count - suffix.Count;
        for (var i = 0; i < suffix.Count; i++) if (words[offset + i] != suffix[i]) return false;
        return true;
    }

    private static string DropWords(string text, int count)
    {
        var parts = text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var seen = 0;
        var index = 0;
        while (index < parts.Length && seen < count)
        {
            if (Normalize(parts[index]).Length > 0) seen++;
            index++;
        }
        return string.Join(' ', parts[index..]);
    }
}

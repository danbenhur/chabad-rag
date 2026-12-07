using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChabadRag.Api.Tanya;

/// <summary>
/// Step 4 — chunking. Reads the full Tanya (Sefaria JSON), cleans it, and cuts it into
/// overlapping chunks that never cross a chapter boundary.
/// Why: the LLM can't take the whole Tanya (context window), and a chunk that is too big
/// blurs its meaning; too small loses context. ~1,200 chars with 200 overlap is our start
/// point — we tune it later against the golden test set.
/// </summary>
public static partial class TanyaChunker
{
    const int MaxChars = 1200;
    const int OverlapChars = 200;

    // Sefaria key → part number, Hebrew name, word used for its units.
    static readonly (string Key, int Number, string Hebrew, string Unit)[] Parts =
    {
        ("Part I; Likkutei Amarim", 1, "ליקוטי אמרים", "פרק"),
        ("Part II; Shaar HaYichud VehaEmunah", 2, "שער היחוד והאמונה", "פרק"),
        ("Part III; Iggeret HaTeshuvah", 3, "אגרת התשובה", "פרק"),
        ("Part IV; Iggeret HaKodesh", 4, "אגרת הקודש", "סימן"),
        ("Part V; Kuntres Acharon", 5, "קונטרס אחרון", "סימן"),
    };

    // Named (non-chapter) sections: Hebrew name + short key used in chunk ids.
    static readonly Dictionary<string, (string Hebrew, string Key)> NamedSections = new()
    {
        ["Title Page"] = ("שער הספר", "title"),
        ["Approbation"] = ("הסכמות", "approbation"),
        ["Compiler's Foreword"] = ("הקדמת המלקט", "foreword"),
        ["Chinukh Katan"] = ("חינוך קטן", "chinukh"),
    };

    public static List<TanyaChunk> Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var text = doc.RootElement.GetProperty("text");
        var chunks = new List<TanyaChunk>();

        foreach (var (key, number, hebrew, unit) in Parts)
        {
            if (!text.TryGetProperty(key, out var part)) continue;
            foreach (var (section, unitKey, paragraphs) in Units(part, unit))
                chunks.AddRange(Split(number, hebrew, section, unitKey, paragraphs));
        }
        return chunks;
    }

    // A "unit" = one chapter (or a named section like the foreword) with its paragraphs.
    static IEnumerable<(string Section, string Key, List<string> Paragraphs)> Units(JsonElement part, string unit)
    {
        if (part.ValueKind == JsonValueKind.Array)
        {
            foreach (var u in Chapters(part, unit)) yield return u;
            yield break;
        }
        foreach (var prop in part.EnumerateObject())
        {
            if (prop.Name == "")
                foreach (var u in Chapters(prop.Value, unit)) yield return u;
            else
            {
                var (hebrew, key) = NamedSections.GetValueOrDefault(prop.Name, (prop.Name, prop.Name));
                yield return (hebrew, key, Paragraphs(prop.Value));
            }
        }
    }

    static IEnumerable<(string, string, List<string>)> Chapters(JsonElement chapters, string unit)
    {
        var i = 0;
        foreach (var chapter in chapters.EnumerateArray())
        {
            i++;
            yield return ($"{unit} {Gematria(i)}", i.ToString(), Paragraphs(chapter));
        }
    }

    static List<string> Paragraphs(JsonElement el)
    {
        var result = new List<string>();
        if (el.ValueKind == JsonValueKind.String)
        {
            var clean = Clean(el.GetString() ?? "");
            if (clean.Length > 0) result.Add(clean);
        }
        else if (el.ValueKind == JsonValueKind.Array)
            foreach (var child in el.EnumerateArray()) result.AddRange(Paragraphs(child));
        return result;
    }

    // Pack paragraphs into chunks of up to MaxChars; each new chunk repeats the last
    // ~OverlapChars of the previous one so an idea split across the cut isn't lost.
    static List<TanyaChunk> Split(int part, string partName, string section, string unitKey, List<string> paragraphs)
    {
        var chunks = new List<TanyaChunk>();
        var current = new StringBuilder();

        void Emit(string text) =>
            chunks.Add(new TanyaChunk($"{part}-{unitKey}-{chunks.Count + 1}", part, partName, section,
                chunks.Count + 1, text, ToPlain(text)));

        foreach (var p in paragraphs)
        {
            if (current.Length > 0 && current.Length + 1 + p.Length > MaxChars)
            {
                var done = current.ToString();
                Emit(done);
                current.Clear().Append(Tail(done));
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(p);

            // A single very long paragraph: cut it at a word boundary.
            while (current.Length > MaxChars * 3 / 2)
            {
                var s = current.ToString();
                var cut = s.LastIndexOf(' ', MaxChars);
                if (cut <= OverlapChars) cut = MaxChars;
                var head = s[..cut];
                Emit(head);
                current.Clear().Append(Tail(head)).Append(' ').Append(s[cut..].TrimStart());
            }
        }
        if (current.Length > 0) Emit(current.ToString());
        return chunks;
    }

    static string Tail(string s)
    {
        if (s.Length <= OverlapChars) return s;
        var start = s.IndexOf(' ', s.Length - OverlapChars);
        return start < 0 ? "" : s[(start + 1)..];
    }

    // Strip Sefaria's HTML (page markers, bold, small) and collapse whitespace.
    static string Clean(string html) =>
        Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();

    /// <summary>Remove nikud and cantillation so "תַּנְיָא" matches "תניא".</summary>
    public static string ToPlain(string text) =>
        Spaces().Replace(Nikud().Replace(text.Replace('־', ' '), ""), " ").Trim();

    // 1 → א, 15 → טו, 16 → טז, 53 → נג (with geresh/gershayim).
    static string Gematria(int n)
    {
        const string ones = "אבגדהוזחט", tens = "יכלמנסעפצ";
        string s = (n % 100) switch
        {
            15 => "טו",
            16 => "טז",
            _ => (n / 10 % 10 > 0 ? tens[n / 10 % 10 - 1].ToString() : "") + (n % 10 > 0 ? ones[n % 10 - 1].ToString() : ""),
        };
        return s.Length == 1 ? s + "׳" : s[..^1] + "״" + s[^1];
    }

    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex("[֑-ׇ]")] private static partial Regex Nikud();
}

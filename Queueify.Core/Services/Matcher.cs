using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Queueify.Models;

namespace Queueify.Services;

/// <summary>
/// Scores catalog results against a free-text query typed (or clicked) from a magazine, e.g.
/// "charly garcia clics modernos 1983". Word order doesn't matter, and it tolerates accents,
/// capitalization, OCR typos, "(Remastered)"-style suffixes and a year that is off by one. A live or
/// re-recorded album ("(Taylor's Version)") is another album, not an edition of the original.
/// </summary>
public static partial class Matcher
{
    /// <summary>Pulls a release year out of the query; the rest is what gets searched.</summary>
    public static (string Text, int? Year) ExtractYear(string query)
    {
        var m = YearPattern().Match(query);
        if (!m.Success) return (query.Trim(), null);
        var text = Whitespace().Replace(query.Remove(m.Index, m.Length), " ").Trim(' ', '(', ')', ',', '-');
        return (text, int.Parse(m.Value, CultureInfo.InvariantCulture));
    }

    /// <summary>Score from which a result counts as a confident match (highlighted, added with Enter).</summary>
    public const double ConfidentScore = 0.55;

    /// <summary>
    /// The first search leaves the year out. If that found nothing convincing, the number may be the
    /// title ("Prince 1999", "Bob Dylan 1966"), so it's worth searching again with it.
    /// </summary>
    public static bool ShouldRetryWithYear(string raw, IReadOnlyList<AlbumResult> results)
    {
        var (text, year) = ExtractYear(raw);
        bool confident = results.Count > 0 && results[0].Score >= ConfidentScore;
        return year != null && text.Length > 0 && !confident;
    }

    /// <summary>
    /// What to send to Spotify/Tidal: the query without its year (catalog search doesn't match years),
    /// unless the year is all there is.
    /// </summary>
    public static string SearchText(string raw)
    {
        var (text, _) = ExtractYear(raw);
        return text.Length > 0 ? text : raw.Trim();
    }

    /// <summary>
    /// Scores both services' results against what was typed and merges the same album from Spotify
    /// and Tidal into one row, best match first. A number like 1989 is read both ways, as a release
    /// year and as part of the title ("Taylor Swift 1989", "Prince 1999"), and the better reading wins.
    /// </summary>
    public static List<AlbumResult> Combine(IEnumerable<AlbumMatch> spotify, IEnumerable<AlbumMatch> tidal, string raw)
    {
        var (text, year) = ExtractYear(raw);
        var all = spotify.Concat(tidal).ToList();
        foreach (var m in all)
            m.Score = year == null ? ScoreQuery(text, null, m) : Math.Max(ScoreQuery(text, year, m), ScoreQuery(raw, null, m));

        var results = new List<AlbumResult>();
        foreach (var m in all.OrderByDescending(m => m.Score))
        {
            // A title with no letters or digits ("???") normalizes to nothing: keep what was typed, or every such album would merge.
            var titleKey = Key(m.Title) is { Length: > 0 } t ? t : m.Title.Trim().ToLowerInvariant();
            var artistKey = m.Artists.Count > 0 ? Normalize(m.Artists[0]) : "";
            var existing = results.FirstOrDefault(r => r.TitleKey == titleKey &&
                (r.ArtistKey == artistKey || r.ArtistKey.Length == 0 || artistKey.Length == 0));
            if (existing != null) existing.Absorb(m);
            else results.Add(new AlbumResult(m, titleKey, artistKey));
        }
        return results.OrderByDescending(r => r.Score).Take(12).ToList();
    }

    // Compared as written and with "live" in one wording: the second finds "en vivo" for "Live",
    // the first still forgives a typo in the words the second would have replaced.
    // Only for an album whose suffix says it is live: elsewhere "live" would fuzzy-match "Love" or "Vive",
    // and "Live Through This" is a studio album.
    public static double ScoreQuery(string query, int? year, AlbumMatch m)
    {
        var asWritten = Score(query, m.Title, year, m);
        var title = Clip(m.Title);
        bool live = Bracketed().Matches(title).Concat(AfterDash().Matches(title)).Any(s => Live().IsMatch(s.Value));
        return live ? Math.Max(asWritten, Score(Live().Replace(query, "live"), Key(title), year, m)) : asWritten;
    }

    private static double Score(string query, string albumTitle, int? year, AlbumMatch m)
    {
        var q = Tokens(query);
        if (q.Count == 0) return 0;
        var title = Tokens(albumTitle);
        var artist = Tokens(string.Join(" ", m.Artists));

        double titleCoverage = Coverage(title, q);                  // the album's name appears in the query
        double artistCoverage = Coverage(artist, q);                // the artist's name appears in the query
        double precision = Coverage(q, title.Concat(artist).ToList()); // the query has no unexplained words

        // Magazines date albums by when they reviewed them, and reissues on streaming services
        // often carry the remaster year, so the year only nudges the score, never vetoes a match.
        double yearScore = (year, m.Year) switch
        {
            (int a, int b) when Math.Abs(a - b) <= 1 => 1,
            (int a, int b) when Math.Abs(a - b) <= 3 => 0.5,
            (int, int) => 0,
            _ => 0.5,
        };
        double singlePenalty = string.Equals(m.AlbumType, "single", StringComparison.OrdinalIgnoreCase) ? 0.05 : 0;

        return Math.Clamp(0.4 * titleCoverage + 0.25 * artistCoverage + 0.25 * precision + 0.1 * yearScore - singlePenalty, 0, 1);
    }

    /// <summary>"Abbey Road (Remastered 2009)" → "Abbey Road", keeping the original capitalization.</summary>
    public static string CleanTitle(string title)
    {
        var clean = Whitespace().Replace(Suffixes(title, oneLive: false), " ").Trim();
        return clean.Length > 0 ? clean : title;
    }

    /// <summary>
    /// What makes two titles the same album: <see cref="Normalize"/>, with every wording of "live" in a
    /// suffix read as one. Not for filtering as you type, where "en vi" has to keep finding "En Vivo".
    /// </summary>
    public static string Key(string title) => Normalize(Suffixes(title, oneLive: true));

    /// <summary>Drops the edition suffixes of a title and, from a mixed one, the edition part.</summary>
    private static string Suffixes(string title, bool oneLive)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Collapsed first, so the patterns below never walk long runs of spaces.
        var s = Whitespace().Replace(Clip(title), " ");
        s = Bracketed().Replace(s, m => Suffix(m.Groups[1].Value, EditionWord()) is var kept && kept.Length > 0
            && seen.Add(Live().Replace(kept, "live"))   // "(Live) [Live Deluxe Edition]" says it once
            ? m.Value[0] + kept + m.Value[^1]
            : "");
        return AfterDash().Replace(s, m => Suffix(m.Groups[1].Value, SameRecordingWord()) is var kept && kept.Length > 0
            ? " - " + kept
            : "");

        string Suffix(string suffix, Regex edition)
        {
            if (edition.IsMatch(suffix)) suffix = RecordingPart(suffix);
            return oneLive ? Live().Replace(suffix, "live") : suffix;
        }
    }

    // Titles and filter text are untrusted and some patterns take quadratic time, so what they see is bounded:
    // above the four 500-character fields the web queue filter joins.
    private const int MaxLength = 2500;

    private static string Clip(string s) =>
        s.Length <= MaxLength ? s : s[..(char.IsHighSurrogate(s[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];

    /// <summary>
    /// What an edition suffix says about another recording, empty when nothing:
    /// "En Vivo - Edición Remasterizada 2016" → "En Vivo". Extras ("with demos", "bonus tracks")
    /// come on top of the original album, so they don't count.
    /// </summary>
    private static string RecordingPart(string suffix)
    {
        suffix = Extras().Replace(suffix, "${keep}");
        var parts = Separator().Split(suffix).Where(p => OtherRecording().IsMatch(p)).Select(p => p.Trim()).ToList();
        // A part free of edition words stays whole ("Live at Wembley" and "Live at Budokan" are two albums).
        var whole = parts.Where(p => !EditionWord().IsMatch(p)).ToList();
        return string.Join(" - ", whole.Count > 0 ? whole : OtherRecording().Matches(suffix).Select(m => m.Value));
    }

    /// <summary>Lowercase, no accents, no punctuation, no edition suffixes, no leading "the".</summary>
    public static string Normalize(string s)
    {
        s = Suffixes(s.ToLowerInvariant().Replace("&", " and "), oneLive: false);

        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }

        s = NonAlphanumeric().Replace(sb.ToString(), " ").Trim();
        if (s.StartsWith("the ", StringComparison.Ordinal)) s = s[4..];
        return s;
    }

    private static List<string> Tokens(string s) =>
        Normalize(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Share of <paramref name="needles"/> found in <paramref name="haystack"/>, allowing small typos.</summary>
    private static double Coverage(List<string> needles, List<string> haystack)
    {
        if (needles.Count == 0) return 0.5;
        return needles.Count(n => haystack.Any(h => SameWord(n, h))) / (double)needles.Count;
    }

    private static bool SameWord(string a, string b)
    {
        if (a == b) return true;
        int shortest = Math.Min(a.Length, b.Length);
        if (shortest < 4) return false;
        int allowed = Math.Max(a.Length, b.Length) >= 8 ? 2 : 1;
        return Math.Abs(a.Length - b.Length) <= allowed && Levenshtein(a, b) <= allowed;
    }

    private static int Levenshtein(string s, string t)
    {
        var prev = new int[t.Length + 1];
        var curr = new int[t.Length + 1];
        for (int j = 0; j <= t.Length; j++) prev[j] = j;

        for (int i = 1; i <= s.Length; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= t.Length; j++)
            {
                int cost = s[i - 1] == t[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }
        return prev[t.Length];
    }

    [GeneratedRegex(@"\b(19[4-9]\d|20[0-4]\d)\b")]
    private static partial Regex YearPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    // Another recording of the album, which is another album.
    [GeneratedRegex(@"\b\w+['’]s\s+version\b|\b(?:live|en vivo|en directo|en concierto|(?:acoustic|ac[uú]stic[oa]|demo|instrumental)s?|unplugged|karaoke|re-?\s?recorded|regrabad[oa]s?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherRecording();

    // The same recording in another package. "Version" alone says nothing, and a "Single Version" may
    // well be another cut, so only the listed ones count.
    private const string SameRecording =
        @"\b(?:remaster\w*|(?:super)?deluxe|edition|(?:re)?edici[oó]n|expanded|anniversary|aniversario)\b" +
        @"|\b(?:standard|album|original|international|explicit|clean|edited|extended|special|complete|digital|us|uk|\d{4})\s+version\b" +
        @"|\bversi[oó]n\s+(?:estándar|original|internacional|extendida|especial|completa|expl[ií]cita|[aá]lbum|limpia|editada)\b";

    [GeneratedRegex(SameRecording, RegexOptions.IgnoreCase)]
    private static partial Regex SameRecordingWord();

    // In brackets these mean an edition too; after a bare dash they may be the title.
    [GeneratedRegex(SameRecording + @"|\b(?:mono|stereo|bonus|reissue)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EditionWord();

    // What follows "with" or "+" after an edition word, and bonus material with the word that describes it.
    [GeneratedRegex(@"(?<keep>\b(?:remaster\w*|(?:super)?deluxe|edition|(?:re)?edici[oó]n|expanded)\b.*?)(?:\+|\b(?:with|con|plus|including|incluye)\b).*|(?:\b\w+\s+)?\bbonus\b.*", RegexOptions.IgnoreCase)]
    private static partial Regex Extras();

    [GeneratedRegex(@"\b(?:versi[oó]n\s+)?(?:live|en vivo|en directo|en concierto)\b(?:\s+version\b)?", RegexOptions.IgnoreCase)]
    private static partial Regex Live();

    [GeneratedRegex(@"\s[-–—]\s|[/,;+()\[\]]")]
    private static partial Regex Separator();

    // With one level of brackets inside ("(Remastered (2009))"), so the pair is never cut in half.
    [GeneratedRegex(@"[\(\[]((?:[^\(\)\[\]]|[\(\[][^\(\)\[\]]*[\)\]])*)[\)\]]")]
    private static partial Regex Bracketed();

    // Everything after a dash up to the next bracket; not from a dash inside brackets.
    [GeneratedRegex(@"\s-\s(?![^\(\[]*[\)\]])([^\(\)\[\]]*[^\s\(\)\[\]])")]
    private static partial Regex AfterDash();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonAlphanumeric();
}

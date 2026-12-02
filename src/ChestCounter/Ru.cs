using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChestCounter;

/// <summary>
/// Russian texts. The tool writes its texts inline as <c>L.T("français", "English", "español")</c>; rather than a fourth
/// argument at every call, Russian is a table keyed by the English text (Assets/ru.json, built into the exe):
/// "exact" holds the plain texts, "templates" those built with values ("{0} chests to go"), matched with the values
/// put back in their Russian place. A text missing from the table stays in English.
/// </summary>
public static class Ru
{
    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal);
    private static readonly List<(Regex Pattern, string Ru)> Templates = new();
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);
    private static readonly Regex Hole = new(@"\{(\d+)\}", RegexOptions.Compiled);

    static Ru()
    {
        try
        {
            using var s = typeof(Ru).Assembly.GetManifestResourceStream("ru.json");
            if (s == null)
            {
                return;
            }
            using var doc = JsonDocument.Parse(s);
            foreach (var p in doc.RootElement.GetProperty("exact").EnumerateObject())
            {
                Exact[p.Name] = p.Value.GetString() ?? p.Name;
            }
            foreach (var t in doc.RootElement.GetProperty("templates").EnumerateArray())
            {
                var en = t[0].GetString() ?? "";
                var ru = t[1].GetString() ?? en;
                // Literal parts escaped, each {n} a capture named after its number: "1 in (?<h0>.*?) per chest".
                var pattern = "^" + string.Concat(Regex.Split(en, @"(\{\d+\})").Select(part =>
                    Hole.Match(part) is { Success: true } m && m.Value == part ? $"(?<h{m.Groups[1].Value}>.*?)" : Regex.Escape(part))) + "$";
                Templates.Add((new Regex(pattern, RegexOptions.Singleline | RegexOptions.CultureInvariant), ru));
            }
        }
        catch
        {
            // no table: English is shown
        }
    }

    /// <summary>The Russian text for an English one (the English text itself when it is not in the table).</summary>
    public static string Get(string en)
    {
        if (string.IsNullOrEmpty(en))
        {
            return en;
        }
        if (Exact.TryGetValue(en, out var exact))
        {
            return exact;
        }
        if (Cache.TryGetValue(en, out var cached))
        {
            return cached;
        }
        var result = en;
        foreach (var (pattern, ru) in Templates)
        {
            var m = pattern.Match(en);
            if (m.Success)
            {
                result = Hole.Replace(ru, h => m.Groups["h" + h.Groups[1].Value] is { Success: true } g ? g.Value : h.Value);
                break;
            }
        }
        if (Cache.Count < 20_000)
        {
            Cache[en] = result;
        }
        return result;
    }

    // Russian plurals: one (1, 21, 31…), few (2-4, 22-24…), many (0, 5-20, 25-30…), keyed by the English singular.
    private static readonly Dictionary<string, (string One, string Few, string Many)> Plurals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chest"] = ("сундук", "сундука", "сундуков"),
        ["match"] = ("матч", "матча", "матчей"),
        ["treasure"] = ("сокровище", "сокровища", "сокровищ"),
        ["replay analyzed"] = ("повтор проанализирован", "повтора проанализировано", "повторов проанализировано"),
    };

    public static string Plural(int n, string enOne, string enMany)
    {
        if (!Plurals.TryGetValue(enOne, out var forms) && !Plurals.TryGetValue(enMany, out forms))
        {
            return Get(n == 1 ? enOne : enMany);
        }
        var mod10 = Math.Abs(n) % 10;
        var mod100 = Math.Abs(n) % 100;
        return mod10 == 1 && mod100 != 11 ? forms.One
            : mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? forms.Few
            : forms.Many;
    }
}

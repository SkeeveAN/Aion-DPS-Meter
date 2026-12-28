using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary>
/// How words have to be written for the Windows voices to say them in their own language. The German ones (Katja, Hedda and Stefan alike) take "Illusion" for the English word, spell "Od" out as two
/// letters and cut compounds in the wrong place ("Klingenregen"); given as "Illuhsion", "Oht" and "Klingenrehgen" they sound right. Only what the voice is given changes, never what is shown.
/// The table is assets/i18n/spoken_forms.json, per language: {"de": {"*illusion*": "illuhsion", "Od": "Oht"}}. A key is a whole word, a * says that the word may go on there; the capital letter of
/// the text is kept. A language without an entry is read as it is written.
/// </summary>
public static class SpokenForms
{
    private static IReadOnlyDictionary<string, List<(Regex Word, string Spoken)>>? _cache;

    /// <summary>The table is read again at the next text (the server delivered a new one).</summary>
    public static void Reload() => _cache = null;

    /// <summary>The text as a voice of this language (a key of the string table) is given it.</summary>
    public static string For(string text, string language)
    {
        if (!(_cache ??= Load()).TryGetValue(language, out var forms))
        {
            return text;
        }

        foreach ((Regex word, string spoken) in forms)
        {
            text = word.Replace(text, m => char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(spoken[0]) + spoken[1..] : spoken);
        }

        return text;
    }

    private static IReadOnlyDictionary<string, List<(Regex Word, string Spoken)>> Load()
    {
        var table = new Dictionary<string, List<(Regex Word, string Spoken)>>();
        try
        {
            string path = AssetStore.Path("i18n", "spoken_forms.json");
            var raw = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) : null;
            foreach ((string language, Dictionary<string, string> words) in raw ?? new())
            {
                table[language] = words.Where(w => w.Key.Trim('*').Length > 0 && w.Value.Length > 0).Select(w => (Pattern(w.Key), w.Value)).ToList();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // without the table the names are read as they are written
        }

        return table;
    }

    private static Regex Pattern(string key) =>
        new((key.StartsWith('*') ? "" : @"(?<!\p{L})") + Regex.Escape(key.Trim('*')) + (key.EndsWith('*') ? "" : @"(?!\p{L})"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}

namespace Themis.Common;

/// <summary>Detects an approximate language and script from a text sample.</summary>
public static class LanguageDetector
{
    /// <summary>Detects the dominant language/script heuristically.</summary>
    /// <param name="text">Text sample to inspect.</param>
    /// <returns>The detected language, script, and confidence.</returns>
    public static LanguageInfo Detect(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var letters = text.Where(char.IsLetter).ToArray();
        if (letters.Length == 0) return new("unknown", "unknown", 0);
        var counts = new[] { letters.Count(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'), letters.Count(c => c is >= '\u0400' and <= '\u04ff'), letters.Count(c => c is >= '\u0600' and <= '\u06ff') };
        var index = Array.IndexOf(counts, counts.Max());
        var script = index switch { 1 => "Cyrillic", 2 => "Arabic", _ => "Latin" };
        if (index == 0)
        {
            var lower = text.ToLowerInvariant();
            var language = lower.Split([' ', ',', '.', '!', '?', ';', ':'], StringSplitOptions.RemoveEmptyEntries) switch
            {
                var words when words.Any(w => w is "der" or "die" or "das" or "und" or "nicht") => "de",
                var words when words.Any(w => w is "le" or "la" or "les" or "et" or "pas") => "fr",
                var words when words.Any(w => w is "el" or "la" or "los" or "y" or "que") => "es",
                _ => "en"
            };
            return new(language, script, counts.Max() / (double)letters.Length);
        }
        return new(index switch { 1 => "ru", 2 => "ar", _ => "en" }, script, counts.Max() / (double)letters.Length);
    }
}

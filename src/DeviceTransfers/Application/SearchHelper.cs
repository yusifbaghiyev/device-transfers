namespace DeviceTransfers.Application;

public static class SearchHelper
{
    // Azerbaijani letters are folded to ASCII, so a search typed without them still matches
    private static readonly Dictionary<char, char> Replacements = new()
    {
        { 'ə', 'e' }, { 'Ə', 'e' },
        { 'ğ', 'g' }, { 'Ğ', 'g' },
        { 'ü', 'u' }, { 'Ü', 'u' },
        { 'ş', 's' }, { 'Ş', 's' },
        { 'ı', 'i' }, { 'İ', 'i' }, { 'I', 'i' },
        { 'ö', 'o' }, { 'Ö', 'o' },
        { 'ç', 'c' }, { 'Ç', 'c' }
    };

    public static string NormalizeForSearch(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        text = text.ToLowerInvariant();

        var result = new char[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            result[i] = Replacements.TryGetValue(text[i], out var replacement) ? replacement : text[i];
        }

        return new string(result);
    }
}

// How a stored text's bytes are read (B12, GAPS Part 2 row 27). A plugin's texts are in the game's code page, Windows-1252,
// and some mods store UTF-8: SS2_XPAC_Chapter3.esm's "I'm" with a curly apostrophe is 49 E2 80 99 6D, which the code page
// reads as "Iâ€™m". The rule, on every route: a text with a byte over 0x7F is UTF-8 when all of its bytes are valid UTF-8,
// else the code page. A text in the code page passes for UTF-8 only when each of its letters outside ASCII is followed by
// the right number of signs from a small set (Ã©, â€™), which no text of any plugin seen is. How the game itself shows
// such a text isn't known.
using System.Text;
using System.Text.Unicode;

namespace BethAgent.Index;

public static class StoredText
{
    /// <summary>The text's bytes hold something outside ASCII and are all valid UTF-8 (no overlong form, no surrogate).</summary>
    public static bool IsUtf8(ReadOnlySpan<byte> text) => text.IndexOfAnyInRange((byte)0x80, (byte)0xFF) >= 0 && Utf8.IsValid(text);

    /// <summary>The text, read as UTF-8 when it is that, else with the code page given.</summary>
    public static string Read(ReadOnlySpan<byte> text, Encoding page) => IsUtf8(text) ? Encoding.UTF8.GetString(text) : page.GetString(text);
}

// The encodings Mutagen and BethAgent's own byte readers read texts with: UTF-8 where a text's bytes are valid UTF-8, else
// the game's code page (BethAgent.Index StoredText, B12). One set for every route, so a card, SQL, find, a name and check
// give the same letters. In every language alike: Mutagen 0.55 itself reads a stored translated text with the code page of
// the language asked, and so gives "Samson痴 Art" for "Samson’s Art" in Japanese.
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;
using BethAgent.Index;

namespace BethAgent.Records;

public static class TextEncodings
{
    /// <summary>For a text that is never translated (an EditorID, a file name, a script's strings).</summary>
    public static IMutagenEncoding NonTranslated { get; } = new Utf8First(GameConstants.Get(GameInfo.Release).Encodings.NonTranslated);
    /// <summary>For a translated text stored in a plugin that has no strings files.</summary>
    public static IMutagenEncoding NonLocalized { get; } = new Utf8First(GameConstants.Get(GameInfo.Release).Encodings.NonLocalized);
    /// <summary>For the strings files: Mutagen's encoding of the game and language, after UTF-8.</summary>
    public static IMutagenEncodingProvider StringsFiles { get; } = new Provider();

    /// <summary>
    /// While it is held, this thread reads every text with the code page alone. For verify: it writes a record back with
    /// the code page and compares the bytes, and a text's letters don't say which way they were stored ("I’m" is 92 in one
    /// file and E2 80 99 in another). Read and written with the code page, every byte comes back as it was.
    /// </summary>
    public static IDisposable AsStored() => new Held();
    [ThreadStatic] static int _asStored;
    sealed class Held : IDisposable
    {
        bool _done;
        public Held() => _asStored++;
        public void Dispose() { if (!_done) { _done = true; _asStored--; } }
    }

    /// <summary>The bytes a text may be stored as: in the code page (when it has all its letters), and in UTF-8.</summary>
    public static IEnumerable<byte[]> Forms(string text, bool translated)
    {
        var page = ((Utf8First)(translated ? NonLocalized : NonTranslated)).Page;
        if (Bytes(page, text) is { } inPage) yield return inPage;
        bool ascii = true;
        foreach (char c in text) if (c > 0x7F) { ascii = false; break; }
        if (!ascii) yield return Encoding.UTF8.GetBytes(text);
    }

    /// <summary>The text's bytes in a code page; null when it has a letter the page hasn't.</summary>
    static byte[]? Bytes(IMutagenEncoding page, string text)
    {
        var b = new byte[page.GetByteCount(text)];
        return page.GetBytes(text, b) == b.Length && page.GetString(b) == text ? b : null;
    }

    sealed class Utf8First(IMutagenEncoding page) : IMutagenEncoding
    {
        public IMutagenEncoding Page { get; } = page;
        public string GetString(ReadOnlySpan<byte> bytes) => _asStored == 0 && StoredText.IsUtf8(bytes) ? Encoding.UTF8.GetString(bytes) : Page.GetString(bytes);
        // Written so that it reads back as the same text: in the code page, unless the page lacks a letter or its bytes
        // would pass for UTF-8
        byte[] Written(ReadOnlySpan<char> text) => Bytes(Page, text.ToString()) is { } b && !StoredText.IsUtf8(b) ? b : Encoding.UTF8.GetBytes(text.ToString());
        public int GetByteCount(ReadOnlySpan<char> text) => _asStored > 0 ? Page.GetByteCount(text) : Written(text).Length;
        public int GetBytes(ReadOnlySpan<char> text, Span<byte> into)
        {
            if (_asStored > 0) return Page.GetBytes(text, into);
            var b = Written(text); b.CopyTo(into); return b.Length;
        }
    }

    sealed class Provider : IMutagenEncodingProvider
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<(GameRelease, Language), IMutagenEncoding> Made = new();
        public IMutagenEncoding GetEncoding(GameRelease release, Language language) => Made.GetOrAdd((release, language), k => new Utf8First(MutagenEncoding.Default.GetEncoding(k.Item1, k.Item2)));
    }
}

// Inflates a compressed record's data the way the games do: the packed bytes are a zlib stream, and a stream whose
// check value at the end is wrong still holds the record (FalloutNV.esm's LAND 150FC0: the game and Mutagen read it,
// .NET's ZLibStream refuses it). Such a stream is inflated again as bare deflate, which has no check value.
using System.IO.Compression;

namespace BethAgent.Index;

public static unsafe class Inflating
{
    /// <summary>Fills <paramref name="plain"/> from the zlib stream at <paramref name="packed"/>. False when the
    /// stream doesn't hold that many bytes or isn't one.</summary>
    public static bool TryExact(byte* packed, long length, Span<byte> plain)
    {
        if (length < 2) return false;
        try
        {
            using var s = new UnmanagedMemoryStream(packed, length);
            using var z = new ZLibStream(s, CompressionMode.Decompress);
            z.ReadExactly(plain);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { }
        // The same bytes without the two-byte zlib header (deflate, no preset dictionary): only the check value is left unread
        if ((packed[0] & 0x0F) != 8 || (packed[1] & 0x20) != 0) return false;
        try
        {
            using var s = new UnmanagedMemoryStream(packed + 2, length - 2);
            using var z = new DeflateStream(s, CompressionMode.Decompress);
            z.ReadExactly(plain);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { return false; }
    }

    public static bool TryExact(ReadOnlySpan<byte> packed, Span<byte> plain)
    {
        fixed (byte* p = packed) return TryExact(p, packed.Length, plain);
    }
}

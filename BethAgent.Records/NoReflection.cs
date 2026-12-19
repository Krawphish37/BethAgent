// Stand-ins for a game without Starfield's reflection data (the BFCB component blobs): nothing is ever one, so the
// code that decodes them finds nothing. Compiled only into a build for another game (see build\GameAliases.cs);
// the Starfield build uses Mutagen's ReflectionData and ReflectionView.cs.
#if !GAME_STARFIELD
using System.Text.Json.Nodes;
using BethAgent.SchemaGen;

#if GAME_SKYRIM
namespace Mutagen.Bethesda.Skyrim
#elif GAME_FALLOUT4
namespace Mutagen.Bethesda.Fallout4
#elif GAME_FALLOUT3
namespace Mutagen.Bethesda.Fallout3
#else
namespace Mutagen.Bethesda.Oblivion
#endif
{
    internal readonly record struct ReflectionFormId(int Position);

    internal sealed class ReflectionData
    {
        public IReadOnlyList<ReflectionFormId> FormIds => Array.Empty<ReflectionFormId>();
        public static bool IsReflection(ReadOnlySpan<byte> blob) => false;
        public static ReflectionData? TryParse(ReadOnlySpan<byte> blob) => null;
        public static IReadOnlyList<ReflectionFormId> FindFormIds(ReadOnlySpan<byte> blob) => Array.Empty<ReflectionFormId>();
    }
}

namespace BethAgent.Records
{
    public static class ReflectionView
    {
        public const string ObjectName = "Reflection";
        public const string DecodedName = "Decoded";
        public static byte[]? Bytes(JsonNode? data) => null;
        public static CardField? Decoded(JsonObject reflection, Func<string, string> label, CkData ck) => null;
    }
}
#endif

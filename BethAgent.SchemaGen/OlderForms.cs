// Fields that Mutagen reads with hand-written code only for the sake of an older form of the record, from 0.55.0-rebuild.9 on:
// a record of today's form has them at the place its XML gives, as before, so they are read from the bytes like any other field;
// a record of the older form is left to Mutagen. Each row says how the older form is told (read in Mutagen's own source: Skyrim's
// LightingTemplate.cs, EffectShader.cs, DialogResponses.cs, SoundDescriptor.cs, SoundOutputModel.cs, ImageSpace.cs, Weather.cs;
// Fallout 4's Light.cs and EquipType.cs; notes of round 9, Q5, Q8 and Q9). Held against Mutagen's values on every record of the samples: build/columns-check.sh.
namespace BethAgent.SchemaGen;

/// <param name="Object">The record type.</param>
/// <param name="Field">Its field (what lies in it counts too).</param>
/// <param name="Has">The older form has this subrecord.</param>
/// <param name="Sub">The older form's subrecord of this name is <paramref name="Length"/> bytes long.</param>
/// <param name="Shorter">Or shorter than this: the field isn't in it, and Mutagen gives it another value than the one a new record starts with (the XML's valueWhenCutOff).</param>
/// <param name="Below">The older form is one of a record below this form version.</param>
/// <param name="Flags">Or it isn't older but of another kind, told by all of these flags in the record's header.</param>
public sealed record OlderForm(string Object, string Field, string? Has = null, string? Sub = null, int Length = 0, int Shorter = 0, int Below = 0, uint Flags = 0)
{
    public bool Of(string type, string path) => type == Object && path.StartsWith(Field, StringComparison.Ordinal) && (path.Length == Field.Length || path[Field.Length] is '.' or '[' or '{');
}

public static class OlderForms
{
    public static readonly IReadOnlyList<OlderForm> Here = new OlderForm[]
    {
#if GAME_SKYRIM
        new("DialogResponses", "Flags", Has: "DATA"),
        new("EffectShader", "Unknown", Below: 26), new("EffectShader", "Flags", Below: 26),
        new("ImageSpace", "Hdr", Has: "ENAM"), new("ImageSpace", "Cinematic", Has: "ENAM"), new("ImageSpace", "Tint", Has: "ENAM"),
        new("LightingTemplate", "AmbientColors", Sub: "DATA", Length: 72), new("LightingTemplate", "FogFarColor", Sub: "DATA", Length: 72), new("LightingTemplate", "FogMax", Sub: "DATA", Length: 72),
        new("LightingTemplate", "LightFadeStartDistance", Sub: "DATA", Length: 72), new("LightingTemplate", "LightFadeEndDistance", Sub: "DATA", Length: 72), new("LightingTemplate", "Unknown", Sub: "DATA", Length: 72),
        new("SoundDescriptor", "LoopAndRumble", Has: "FNAM"),
        new("SoundOutputModel", "Data", Has: "FNAM"), new("SoundOutputModel", "OutputChannels", Has: "SNAM"),
        new("Weather", "Clouds", Has: "ONAM"), new("Weather", "CloudTextures", Has: "DNAM"), new("Weather", "CloudTextures", Has: "CNAM"), new("Weather", "CloudTextures", Has: "ANAM"), new("Weather", "CloudTextures", Has: "BNAM"),
#elif GAME_FALLOUT4
        new("Light", "Constant", Sub: "DATA", Length: 48), new("Light", "Scalar", Sub: "DATA", Length: 48), new("Light", "Value", Sub: "DATA", Length: 48), new("Light", "Weight", Sub: "DATA", Length: 48),
        new("Weather", "WindTurbulance", Sub: "DATA", Shorter: 20),
        // (the slot's actor value, below 78 a number: ActorValue below)
        new("EquipType", "ConditionActorValue", Below: ActorValueLinks),
#elif GAME_OBLIVION
        // A lock of 16 bytes has another number in front of its flags (25 in Oblivion.esm)
        new("PlacedObject", "Lock.Flags", Sub: "XLOC", Length: 16), new("PlacedObject", "Lock.Unknown", Sub: "XLOC", Length: 16),
        // An item that stands for a mod's own actor value has its FormID in the place of its value (LockInformation.cs, Miscellaneous.cs)
        new("Miscellaneous", "Data", Flags: 0xC0),
#elif GAME_FALLOUT3 || GAME_FALLOUTNV
        new("Weapon", "PowerAttackAnimationOverride", Sub: "DNAM", Shorter: 168),
#endif
    };

    /// <summary>Fields today's record has and the older form hasn't. Mutagen reads the old form into today's fields and leaves these at the value a
    /// new record starts with, so nothing else says that the record holds no byte for them (notes of round 9, for-bethagent-extra.md).</summary>
    static readonly OlderForm[] NotIn =
    {
#if GAME_SKYRIM
        new("LightingTemplate", "AmbientColors.Specular", Sub: "DATA", Length: 72, Below: 34), new("LightingTemplate", "AmbientColors.Scale", Sub: "DATA", Length: 72, Below: 34),
        new("ImageSpace", "Hdr.EyeAdaptStrength", Has: "ENAM"),
        new("SoundOutputModel", "Data.Unknown", Has: "FNAM"), new("SoundOutputModel", "Data.ReverbSendPercent", Has: "FNAM"), new("SoundOutputModel", "OutputChannels.Channel0", Has: "SNAM"),
        new("SoundDescriptor", "LoopAndRumble.RumbleValues", Has: "FNAM"), new("SoundDescriptor", "LoopAndRumble.Unknown2", Has: "FNAM"),
#endif
    };

    /// <summary>Why a record holds nothing for this field: it is of the older form that lacks it. Null: it isn't.</summary>
    /// <param name="length">The length of the record's first subrecord of a name, or null when it has none.</param>
    public static string? Lacks(string type, string path, int formVersion, Func<string, int?> length)
    {
        foreach (var f in NotIn)
            if (f.Of(type, path) && (f.Below == 0 || formVersion < f.Below) && (f.Has != null ? length(f.Has) != null : length(f.Sub!) == f.Length))
                return f.Has != null ? $"it is of an older form, with {f.Has}, that has no place for this field" : $"it is of an older form, with {f.Length} bytes of {f.Sub}, that has no place for this field";
        return null;
    }

    /// <summary>A link stored as a number in the plugin that made the record, whatever plugin its highest byte says: the cell whose previs
    /// file a Fallout 4 cell uses (RVIS; the game takes the low three bytes for the file's name). Read so by Mutagen from 0.55.0-rebuild.9 on.</summary>
    public static bool OfOwner(string obj, string field)
    {
#if GAME_FALLOUT4
        return obj == "Cell" && field == "InPreVisFileOf";
#else
        return false;
#endif
    }

    /// <summary>The FormID such a link stands for in its plugin's own numbers: the record's own highest byte (<paramref name="record"/>: the FormID in its header) over the stored low three.</summary>
    public static uint InOwner(uint stored, uint record) => (stored & 0xFFFFFF) == 0 ? 0 : stored & 0xFFFFFF | record & 0xFF000000;

    /// <summary>Fallout 4's records below this form version hold an actor value as the number it had in the older games, where newer ones
    /// hold its FormID (an actor value condition's first parameter, an equip slot's ANAM): Mutagen's ActorValueNumbers.cs, from
    /// 0.55.0-rebuild.9 on.</summary>
    public const int ActorValueLinks = 78;
    /// <summary>The first of those 206 actor values in Fallout4.esm: number 0 is 0002BC.</summary>
    public const uint FirstActorValue = 0x2BC, ActorValueCount = 206;

    /// <summary>The FormID such a number stands for (Fallout4.esm is the first master of every plugin); a number no actor value had stays what it is.</summary>
    public static uint ActorValue(uint stored, int formVersion) => formVersion < ActorValueLinks && stored < ActorValueCount ? FirstActorValue + stored : stored;

    /// <summary>A number of keys that a step of its own reads into the field, so that a record may end between it and the next
    /// (Fallout 4's image space adapter: the keys of its two vignettes): the step's bytes are the field's.</summary>
    public static bool CountOf(string obj, string field) => CountStepOf(obj, field) != null;

    /// <summary>The step that reads such a field, whose place in the manifest is the field's.</summary>
    public static string? CountStepOf(string obj, string field)
    {
#if GAME_FALLOUT4
        if (obj == "ImageSpaceAdapter") return field switch { "Unknown" => "VignetteRadiusCount", "Unknown2" => "VignetteStrengthCount", _ => null };
#endif
#if GAME_FALLOUT4 || GAME_SKYRIM
        // (a second NAM0 ends the log entry: Mutagen's step only looks for that)
        if (obj == "QuestLogEntry" && field == "NextQuest") return "NextQuestParse";
#endif
        return null;
    }

    /// <summary>The steps that read those fields: nothing of their own.</summary>
    public static bool CountStep(string obj, string step) =>
        obj == "ImageSpaceAdapter" && step is "VignetteRadiusCount" or "VignetteStrengthCount" || obj == "QuestLogEntry" && step == "NextQuestParse";

    /// <summary>Whether a field with <c>binary="Custom"</c> stands in today's records at the place its XML gives, read as its kind is.</summary>
    public static bool PlainToday(string obj, string field) =>
        // (an impact's: the flag is worked out only when it is written)
        obj == "Impact" && field == "NoDecalData"
#if GAME_OBLIVION
        || obj == "LockInformation" && field is "Flags" or "Unknown" || obj == "Miscellaneous" && field == "Data" || obj == "MiscellaneousData" && field == "Value" || obj == "MapMarker" && field == "Types"
#elif GAME_FALLOUT4
        // (a list whose own code only writes it)
        || obj == "MiscItem" && field == "ComponentDisplayIndices"
#endif
        || OfOwner(obj, field) || CountOf(obj, field) || Here.Any(f => f.Object == obj && f.Field == field);
}

// What the four letters of a topic (DIAL SNAM) mean. The games go by them: they look the letters up in a list of their own and take
// the subtype and the category from there, whatever DATA says (read in the code of Fallout 4 and Starfield; GAPS S292). That list
// isn't in the files, so the pairs come from the plugins: the numbers beside each set of letters in the topics of today's form
// (version 131 in Fallout 4: 89,600 topics of 109 plugins; every topic in Starfield: 99,086), where all but a few agree. 29,622
// older topics of Fallout4.esm hold a number of an older list. Letters that aren't here aren't judged.
using System.Buffers.Binary;
using System.Text;
#if GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#elif !(GAME_SKYRIM || GAME_FALLOUT3 || GAME_OBLIVION)
using Mutagen.Bethesda.Starfield;
#endif

namespace BethAgent.Records;

public static class TopicSubtypes
{
    public sealed record Subtype(string Name, ushort Number, string CategoryName, byte Category);

#if GAME_FALLOUT4
    // letters=subtype/category
    const string Pairs = """
        ACAC=ActorCollidewithActor/Misc ACYI=AcceptYield/Combat AGRE=Agree/Favor ALIL=AlertIdle/Detection ALKL=AllyKilled/Combat ALTC=AlertToCombat/Detection ALTN=AlertToNormal/Detection
        ASKF=Retrieve/Command ASKG=Attack/Command ASSA=Assault/Combat ASSI=Assign/Command ATCK=Attack25/Combat AVTH=AvoidThreat/Combat BAEX=BarterExit/Service BASH=Bash/Combat
        BGST=SuppressiveFire/Combat BLED=BleedOut/Combat BLOC=Block/Combat BRIB=Move/Command COLO=CombatToLost/Detection COTN=CombatToNormal/Detection CRIL=CrippledLimb/Combat CUST=Custom0/Player
        DETH=Death/Combat DFDA=DetectFriendDie/Detection ENTE=Enter/Command FEXT=ExitFavorState/Favor FLAT=Follow/Command FLBK=Retreat/Combat FLEE=Flee/Combat FRJT=Reject/Command
        FVDL=Custom3/Command GBYE=Goodbye/Misc GIFF=Inspect/Command GREE=Greeting/Misc HEAL=Heal/Command HELO=Hello/Misc HIT_=Hit/Combat IDAT=SharedInfo/Misc IDLE=Idle/Misc
        IMNG=ImpatientNegative/Misc INTI=Call/Command LOIL=LostIdle/Detection LOTC=LostToCombat/Detection LOTN=LostToNormal/Detection MREF=MoralRefusal/Favor MURD=Murder/Combat
        NOTA=NormalToAlert/Detection NOTC=NormalToCombat/Detection NOTI=NoticeCorpse/Misc NOTL=NormalToLost/Detection OBCO=ObserveCombat/Misc ORAV=OrderMoveUp/Combat ORFB=OrderFallback/Combat
        ORFL=OrderFlank/Combat ORTC=OrderTakeCover/Combat PAAC=PlayerActivateActivators/Misc PACO=PlayerActivateContainer/Misc PADR=PlayerActivateDoor/Misc PATR=PlayerActivateTerminals/Misc
        PATT=PairedAttack/Combat PICC=PickpocketCombat/Combat PICN=PickpocketNC/Combat PICT=PickpocketTopic/Misc POAT=PowerAttack/Combat PRJT=PathingRefusal/Favor PURS=PursueIdleTopic/Misc
        REFU=Refuse/Favor RELE=Release/Command REPA=Repair/Service RQST=CoverMe/Combat RUMO=Rumors/Player SCCH=SceneChoice/Misc SCEN=Scene/Scene SERU=ServiceRefusal/Service SHOW=Show/Favor
        SHRE=ShowRelationships/Command STAY=Stay/Command STEA=Steal/Combat STFN=StealFromNC/Combat TAUT=Taunt/Combat THGR=ThrowGrenade/Combat TITG=TimeToGo/Misc TRAD=Trade/Favor
        TRAN=TrespassAgainstNC/Combat TRES=Trespass/Combat WFPI=WaitingForPlayerInput/Misc YIEL=Yield/Combat
        """;
#elif GAME_SKYRIM || GAME_FALLOUT3 || GAME_OBLIVION
    const string Pairs = "";
#else
    // subtype/category: the letters have the subtype's own name here (DialogTopic.SubtypeNameEnum)
    const string Pairs = """
        AcceptYield/Combat ActorCollidewithActor/Misc Agree/Favor AlertIdle/Detection AlertToCombat/Detection AlertToNormal/Detection AllyKilled/Combat Assault/Combat AssaultNC/Combat
        AvoidThreat/Combat Bash/Combat BleedOut/Combat Block/Combat BlockingHellos/Misc CombatToLost/Detection CombatToNormal/Detection CoverMe/Combat CrippledLimb/Combat Curious/Combat
        Custom/Player CustomScene/Scene Death/Combat DetectFriendDie/Detection EnemyKilled/Combat EnterBowZoomBreath/Misc EnterSprintBreath/Misc ExitBowZoomBreath/Misc ExitFavorState/Favor
        Fallback/Combat Flee/Combat ForceGreet/Player Goodbye/Misc Greeting/Misc Hello/Misc Hit/Combat Idle/Misc LeaveWaterBreath/Misc LostIdle/Detection LostToCombat/Detection
        LostToNormal/Detection MaxCarbonDioxide/Misc MeleeAttack/Combat MoralRefusal/Favor Murder/Combat MurderNC/Combat NormalToAlert/Detection NormalToCombat/Detection NormalToLost/Detection
        NoticeCorpse/Misc ObserveCombat/Misc OrderFallback/Combat OrderFlank/Combat OrderMoveUp/Combat OrderTakeCover/Combat OutofBreath/Misc PathingRefusal/Favor PickpocketCombat/Combat
        PickpocketNC/Combat PlayerCastProjectileSpell/Misc PlayerCastSelfSpell/Misc PowerAttack/Combat PursueIdleTopic/Misc RangedAttack/Combat ReactToWarn/Combat Refuse/Favor Reload/Combat
        SharedInfo/Misc ShipCrewDockingComplete/Misc ShipCrewEnemyDockingInitiated/Misc ShipCrewGravJumpCalculationComplete/Misc ShipCrewGravJumpCompleted/Misc ShipCrewLandingStart/Misc
        ShipCrewReturnToOrbit/Misc ShipCrewTakeOffInitiated/Misc ShipEnemyEngineDown/Combat ShipEnemyEngineRepaired/Combat ShipEnemyGravJumpDown/Combat ShipEnemyGravJumpRepaired/Combat
        ShipEnemyShieldsDown/Combat ShipEnemyShieldsRepaired/Combat ShipEnemyThrustersDown/Combat ShipEnemyThrustersRepaired/Combat ShipEnemyWeaponsDown/Combat ShipEnemyWeaponsRepaired/Combat
        ShipEnginesDown/Combat ShipEnginesRepaired/Combat ShipEnterCombat/Combat ShipGravDriveDown/Combat ShipGravDriveRepaired/Combat ShipLeaveCombat/Combat ShipShieldsDown/Combat
        ShipShieldsRepaired/Combat ShipShieldsZeroHealth/Combat ShipThrustersDown/Combat ShipThrustersRepaired/Combat ShipUndockingComplete/Misc ShipWeaponsDown/Combat ShipWeaponsRepaired/Combat
        Show/Favor Steal/Combat StealFromNC/Combat StealTakeback/Combat StealTakebackSuccess/Combat SuppressiveFire/Combat TakeSuppressiveFire/Combat Taunt/Combat ThreatBackdown/Combat
        ThrowGrenade/Combat Trade/Favor Trespass/Combat TrespassAgainstNC/Combat TresspassNoVisual/Combat UseMagic/Combat VehiclePassengerAimMountedWeapon/Misc VehiclePassengerEngageBoost/Misc
        VehiclePassengerEnterVehicle/Misc VehiclePassengerEnterWater/Misc VehiclePassengerHorizontalCollision/Misc VehiclePassengerKillWithCollision/Misc VehiclePassengerKillWithWeapon/Misc
        VehiclePassengerNonMovingIdle/Misc VehiclePassengerTriggerMine/Misc VehiclePassengerVerticalCollision/Misc VehiclePassengerVerticalCollisionLowVelocity/Misc WaitingForPlayerInput/Misc
        Yield/Combat
        """;
#endif

    static readonly Lazy<Dictionary<string, Subtype>> Known = new(() =>
    {
        var known = new Dictionary<string, Subtype>(StringComparer.Ordinal);
#if !(GAME_SKYRIM || GAME_FALLOUT3 || GAME_OBLIVION)
        foreach (var pair in Pairs.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] at = pair.Split('=', '/');
            string name = at[^2], letters = at[0];
#if !GAME_FALLOUT4
            if (!Enum.TryParse<DialogTopic.SubtypeNameEnum>(name, out var four)) continue;
            var b = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b, unchecked((uint)Convert.ToInt64(four)));
            letters = Encoding.Latin1.GetString(b);
#endif
            if (Enum.TryParse<DialogTopic.SubtypeEnum>(name, out var subtype) && Enum.TryParse<DialogTopic.CategoryEnum>(at[^1], out var category))
                known[letters] = new(name, (ushort)Convert.ToInt32(subtype), at[^1], (byte)Convert.ToInt32(category));
        }
#endif
        return known;
    });

    /// <summary>What the game takes from a topic's four letters, or null when that isn't known.</summary>
    public static Subtype? Of(string letters) => Known.Value.GetValueOrDefault(letters);
}

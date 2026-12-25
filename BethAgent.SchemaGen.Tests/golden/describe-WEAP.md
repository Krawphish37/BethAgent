# Weapon (WEAP)

Record type. Signature WEAP, Mutagen name Weapon, xEdit name "Weapon", defined in Major Records/Weapon.xml.
302 rows below; 256 fields, 55 of them unknown, 188 with a name from xEdit.
Links to these also accept it: IBaseObject, IBindableEquipment, IConstructibleObjectTarget, IItem, IObjectId, IPlaceableObject, IResearchResourceTarget, IStaticTarget.
Fields that can hold several kinds of object show one row. Add --all to spell every kind out, or describe the kind.

| Path | Sig | Type | xEdit name | Notes |
|---|---|---|---|---|
| MajorRecordFlagsRaw |  | Int32, 4 B | Record Flags | Mutagen's layout: in the record header, offset 8 |
| FormKey |  | FormKey, 4 B | FormID | Mutagen's layout: in the record header, offset 12 |
| VersionControl |  | UInt32, 4 B | Version Control Info 1 | Mutagen's layout: in the record header, offset 16 |
| EditorID | EDID | String | Editor ID | may be absent |
| UnknownSubrecords |  | ByteArray |  | **unknown**; may be absent; read by hand-written Mutagen code |
| UnknownSubrecordsSource |  | String |  | **unknown**; may be absent; read by hand-written Mutagen code |
| UnknownSubrecordsPlace |  | String |  | **unknown**; may be absent; read by hand-written Mutagen code |
| IsDeleted |  | Bool |  | not declared in Mutagen's XML: MajorRecord, hand-written in Mutagen; laid out in HandReadLayouts.xml's record Header; the record header's flag 0x20 (bit 5 of MajorRecordFlagsRaw): a view of MajorRecordFlagsRaw |
| IsCompressed |  | Bool |  | not declared in Mutagen's XML: MajorRecord, hand-written in Mutagen; laid out in HandReadLayouts.xml's record Header; the record header's flag 0x40000 (bit 18 of MajorRecordFlagsRaw): a view of MajorRecordFlagsRaw |
| FormVersion |  | UInt16, 2 B | Form Version | Mutagen's layout: in the record header, offset 20 |
| Version2 |  | UInt16, 2 B | Version Control Info 2 | Mutagen's layout: in the record header, offset 22 |
| StarfieldMajorRecordFlags |  | Enum StarfieldMajorRecord.StarfieldMajorRecordFlag, 4 B | Record Flags | read by hand-written Mutagen code; Mutagen's layout: in the record header, offset 8 |
| VirtualMachineAdapter | VMAD | Object VirtualMachineAdapter |  | may be absent; may continue in XXXX |
| VirtualMachineAdapter.Version | VMAD | Int16, 2 B @0 | Version | default 6 |
| VirtualMachineAdapter.ObjectFormat | VMAD | UInt16, 2 B @2 | Object Format | default 2 |
| VirtualMachineAdapter.Scripts | VMAD | List @4 | Scripts | binary=Custom |
| VirtualMachineAdapter.Scripts[*] | VMAD | Object ScriptEntry | Script |  |
| VirtualMachineAdapter.Scripts[*].Name | VMAD | String | ScriptName | stored with a 2-byte length before it; read by hand-written Mutagen code; filled by Mutagen's hand-written code (AVirtualMachineAdapter.ReadEntry) |
| VirtualMachineAdapter.Scripts[*].Flags | VMAD | Enum ScriptEntry.Flag, 1 B | Flags | read by hand-written Mutagen code; filled by Mutagen's hand-written code (AVirtualMachineAdapter.ReadEntry) |
| VirtualMachineAdapter.Scripts[*].Properties | VMAD | List | Properties | read by hand-written Mutagen code; filled by Mutagen's hand-written code (AVirtualMachineAdapter.ReadEntry) |
| VirtualMachineAdapter.Scripts[*].Properties[*] | VMAD | Object ScriptProperty | Property | one of 14 kinds of ScriptProperty: `describe ScriptProperty` lists them |
| VirtualMachineAdapter.Scripts[*].Properties[*].Name | VMAD | String | propertyName | stored with a 2-byte length before it; read by hand-written Mutagen code; filled by Mutagen's hand-written code (AVirtualMachineAdapter.ParseProperty) |
| VirtualMachineAdapter.Scripts[*].Properties[*].Flags | VMAD | Enum ScriptProperty.Flag, 1 B | Flags | default ScriptProperty.Flag.Edited; read by hand-written Mutagen code; filled by Mutagen's hand-written code (AVirtualMachineAdapter.ParseProperty) |
| ObjectBounds | OBND | Object ObjectBounds, 24 B | Object Bounds |  |
| ObjectBounds.First | OBND | P3Float, 12 B @0 | Min |  |
| ObjectBounds.Second | OBND | P3Float, 12 B @12 | Max |  |
| DirtinessScale | ODTY | Float, 4 B | Dirtiness Scale |  |
| ObjectPaletteDefaults | OPDS | Object ObjectPaletteDefaults, 80 B | Object Palette Defaults | may be absent |
| ObjectPaletteDefaults.Flags | OPDS | Enum ObjectPaletteDefaults.Flag, 4 B @0 | Flags |  |
| ObjectPaletteDefaults.SinkMeters | OPDS | Float, 4 B @4 | Sink (Meters) | unit: meters |
| ObjectPaletteDefaults.SinkVariance | OPDS | Float, 4 B @8 | Sink Variance +/- |  |
| ObjectPaletteDefaults.XYOffsetVariance | OPDS | Float, 4 B @12 | X/Y Offset Variance +/- |  |
| ObjectPaletteDefaults.FootprintSize | OPDS | Enum ObjectPaletteDefaults.FootprintSizes, 4 B @16 | Footprint (Meters) |  |
| ObjectPaletteDefaults.ScalePercent | OPDS | Float, 4 B @20 | Scale % +/- |  |
| ObjectPaletteDefaults.ScaleVariance | OPDS | Float, 4 B @24 | Scale Variance +/- |  |
| ObjectPaletteDefaults.AngleXDegrees | OPDS | Float, 4 B @28 | Angle X (Deg) | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.AngleXVariance | OPDS | Float, 4 B @32 | Angle X Variance +/- | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.AngleYDegrees | OPDS | Float, 4 B @36 | Angle Y (Deg) | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.AngleYVariance | OPDS | Float, 4 B @40 | Angle Y Variance +/- | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.AngleZDegrees | OPDS | Float, 4 B @44 | Angle Z (Deg) | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.AngleZVariance | OPDS | Float, 4 B @48 | Angle Z Variance +/- | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.SlopePercent | OPDS | Float, 4 B @52 | Slope % |  |
| ObjectPaletteDefaults.SlopePercentVariance | OPDS | Float, 4 B @56 | Slope % Variance +/- |  |
| ObjectPaletteDefaults.Density | OPDS | Float, 4 B @60 | Density |  |
| ObjectPaletteDefaults.FrequencyPercent | OPDS | Float, 4 B @64 | Frequency % |  |
| ObjectPaletteDefaults.SlopeLimit | OPDS | Float, 4 B @68 | Slope Limit | stored value multiplied by 57.2958 (radians to degrees) |
| ObjectPaletteDefaults.DistanceBelowWater | OPDS | Float, 4 B @72 | Distance Below Water |  |
| ObjectPaletteDefaults.DistanceAboveWater | OPDS | Float, 4 B @76 | Distance Above Water |  |
| Transforms | PTT2 | Object Transforms, 32 B | Transforms | may be absent |
| Transforms.Versioning | PTT2 | Enum Transforms.VersioningBreaks |  | not declared in Mutagen's XML: Mutagen adds it for <Break /> in the object's fields (its property manifest: derived="Break"); which of the object's 1 version break its data ended at (Break0, in the XML's order); the writer stops there |
| Transforms.InventoryIcon | PTT2 | FormLink → Transform, 4 B @0 | Inventory Icon Transform |  |
| Transforms.Outpost | PTT2 | FormLink → Transform, 4 B @4 | Workshop Icon Transform |  |
| Transforms.Ship | PTT2 | FormLink → Transform, 4 B @8 | Ship Builder Icon Transform |  |
| Transforms.Preview | PTT2 | FormLink → Transform, 4 B @12 | Preview Transform |  |
| Transforms.Inventory | PTT2 | FormLink → Transform, 4 B @16 | Inventory 3D Override Transform |  |
| Transforms.Workbench | PTT2 | FormLink → Transform, 4 B @20 | Workbench 3D Override Transform  |  |
| Transforms.MainGameUI | PTT2 | FormLink → Transform, 4 B @24 | Data Menu 3D Override Transform |  |
| Transforms.#break | PTT2 | Break |  | older files end here (version break) |
| Transforms.Unknown | PTT2 | FormLink → Transform, 4 B @28 | Research Menu 3D Override Transform | **unknown** |
| XALG | XALG | UInt64, 8 B |  | **unknown**; may be absent |
| Components |  | List | Base Form Components |  |
| Components[*] |  | Object AComponent | Component | one of 67 kinds of AComponent: `describe AComponent` lists them |
| Name | FULL | String | Name | may be absent; translated text (.strings) |
| Model |  | Object Model |  | may be absent |
| Model.File | MODL | AssetLink | Model | may be absent |
| Model.TextureFileHashes | MODT | ByteArray |  | may be absent; evidence: in no record of Starfield.esm |
| Model.MaterialSwaps | MOLM | List | Material Swaps | may be absent; its count (2 bytes) comes before the entries |
| Model.MaterialSwaps[*] | MOLM | FormLink → LayeredMaterialSwap, 4 B | Layered Material Swap |  |
| Model.MaterialSwaps2 | MOLM | List |  | may be absent; its count (2 bytes) comes before the entries |
| Model.MaterialSwaps2[*] | MOLM | FormLink → LayeredMaterialSwap, 4 B |  |  |
| Model.LightLayer | FLLD | UInt32, 4 B | Light Layer: 0x1 Default Light Layer, 0x2 Helmet Light, 0x4 Ship Interior, 0x8 Ship Exterior | may be absent |
| Model.Flags | XFLG | Enum Model.Flag, 1 B | Flags | may be absent |
| Model.ColorRemappingIndex | MODC | Float, 4 B | Color Remapping Index | may be absent |
| Model.FlagsVestigial | MODF | Enum Model.Flag, 1 B |  | may be absent |
| ObjectEffect | EITM | FormLink → ObjectEffect, 4 B | Effect | may be absent |
| EnchantmentAmount | EAMT | UInt16, 2 B | Capacity | may be absent |
| EquipmentType | ETYP | FormLink → EquipType, 4 B | Equipment Type | may be absent |
| BlockBashImpactDataSet | BIDS | FormLink → ImpactDataSet, 4 B | Block Bash Impact Data Set | may be absent |
| AlternateBlockMaterial | BAMT | FormLink → MaterialType, 4 B | Alternate Block Material | may be absent |
| PickupSound | PUSH | Object SoundReference, 40 B | Pickup Sound | may be absent |
| PickupSound.Start | PUSH | Guid, 16 B @0 | Start Event/Form | CK: "StartEvent" |
| PickupSound.Stop | PUSH | Guid, 16 B @16 | Stop | CK: "StopEvent" |
| PickupSound.Condition | PUSH | FormLink → ConditionRecord, 4 B @32 | Condition | CK: "Condition Form" |
| PickupSound.EventMapping | PUSH | FormLink → WWiseEventData, 4 B @36 | Start Form | CK: "Event Form" |
| DropdownSound | PDSH | Object SoundReference, 40 B | Putdown Sound | may be absent |
| DropdownSound.Start | PDSH | Guid, 16 B @0 | Start Event/Form | CK: "StartEvent" |
| DropdownSound.Stop | PDSH | Guid, 16 B @16 | Stop | CK: "StopEvent" |
| DropdownSound.Condition | PDSH | FormLink → ConditionRecord, 4 B @32 | Condition | CK: "Condition Form" |
| DropdownSound.EventMapping | PDSH | FormLink → WWiseEventData, 4 B @36 | Start Form | CK: "Event Form" |
| Keywords | KWDA | List | Keywords | may be absent; counted by KSIZ |
| Keywords[*] | KWDA | FormLink → Keyword, 4 B | Keyword |  |
| Description | DESC | String |  | may be absent; translated text (.dlstrings) |
| InstanceNaming | INRD | FormLink → InstanceNamingRules, 4 B | Instance Naming | may be absent |
| AttachParentSlots | APPR | List | Attach Parent Slots | may be absent |
| AttachParentSlots[*] | APPR | FormLink → Keyword, 4 B | Keyword |  |
| ObjectTemplates |  | List | Combination | may be absent; counted by OBTE |
| ObjectTemplates[*] |  | Object ObjectTemplate | Object Mod Template Item |  |
| ObjectTemplates[*].IsEditorOnly | OBTF | Bool, 0 B |  | true when the subrecord is present |
| ObjectTemplates[*].Name | FULL | String | Name | may be absent; translated text (.strings) |
| ObjectTemplates[*].OBTSLogic | OBTS | CustomLogic |  | may be absent; read by hand-written Mutagen code; a parsing step, not a value: no property; reads OBTS; fills LevelMin, LevelMax, ParentTemplateIndex, Default, Keywords, MinLevelForRanks, AltLevelsPerTier, Includes, Properties |
| ObjectTemplates[*].ParentTemplateIndex | OBTS | Int16, 2 B | Parent Combination Index | default -1; read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].LevelMin | OBTS | UInt16, 2 B | Level Min | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].LevelMax | OBTS | UInt16, 2 B | Level Max | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Default | OBTS | Bool, 1 B | Default | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Keywords | OBTS | List | Keywords | read by hand-written Mutagen code; its count (1 byte) comes before the entries; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Keywords[*] | OBTS | FormLink → Keyword, 4 B | Keyword #* | signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].MinLevelForRanks | OBTS | UInt8, 1 B | Min Level For Ranks | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].AltLevelsPerTier | OBTS | UInt8, 1 B | Alt Levels Per Tier | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Includes | OBTS | List | Includes | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Includes[*] | OBTS | Object ObjectTemplateInclude | Include #* | signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Includes[*].Mod | OBTS | FormLink → AObjectModification, 4 B @0 | Mod |  |
| ObjectTemplates[*].Includes[*].AttachPointIndex | OBTS | UInt8, 1 B @4 | Attach Point Index |  |
| ObjectTemplates[*].Includes[*].Optional | OBTS | Bool, 1 B @5 | Optional |  |
| ObjectTemplates[*].Includes[*].DontUseAll | OBTS | Bool, 1 B @6 | Don't Use All |  |
| ObjectTemplates[*].Properties | OBTS | List | Properties | read by hand-written Mutagen code; filled by Mutagen's hand-written code (OBTSLogic) from OBTS; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| ObjectTemplates[*].Properties[*] | OBTS | Object AObjectModProperty | Property | one of 7 kinds of AObjectModProperty: `describe AObjectModProperty` lists them; signature from xEdit's pairs (Mutagen's files name it for the hand-written code that fills the field, OBTSLogic) |
| STOP | STOP | Marker, 0 B |  | empty marker subrecord, not a value; evidence: second pass: marker only; in no record of Starfield.esm; empty marker; nothing to name |
| EmbeddedWeaponMod | NNAM | FormLink → AObjectModification, 4 B | Embedded Weapon Mod | may be absent |
| BNAM | BNAM | ByteArray |  | **unknown**; may be absent |
| SightedTransitionSeconds | WAIM | Float, 4 B @0 | Sighted Transition (Seconds) | unit: seconds |
| AimDownSightTemplate | WAIM | FormLink → Zoom, 4 B @4 | Aim Down Sight Template |  |
| AimModel | WAIM | FormLink → AimModel, 4 B @8 | Aim Model |  |
| AccuracyBonus | WAIM | Int8, 1 B @12 | Accuracy Bonus |  |
| HasScope | WAIM | Bool, 1 B @13 | Has Scope |  |
| AimAssistTemplate | WAIM | FormLink → AimAssistModel, 4 B @14 | Aim Assist Template |  |
| AimOpticalSightModel | WAIM | FormLink → AimOpticalSightMarker, 4 B @18 | Aim Optical Sight Model |  |
| MeleeAimAssistModel | WAIM | FormLink → MeleeAimAssistModel, 4 B @22 | Melee Aim Assist Model |  |
| WAIMUnknown1 | WAIM | UInt8, 1 B @26 |  | **unknown** |
| WAIMUnknown2 | WAIM | UInt8, 1 B @27 |  | **unknown** |
| EnableMarkingTargets | WAIM | Bool, 1 B @28 | Enable Marking Targets |  |
| ReticleType | WAIM | UInt32, 4 B @29 | Reticle Type |  |
| WAIMUnknown3 | WAIM | UInt8, 1 B @33 |  | **unknown** |
| WAIMUnknown4 | WAIM | UInt8, 1 B @34 |  | **unknown** |
| AmmoType | WAM2 | FormLink → Ammunition, 4 B @0 | Ammo Type |  |
| AmmoCapacity | WAM2 | UInt32, 4 B @4 | Ammo Capacity |  |
| AmmoList | WAM2 | FormLink → LeveledItem, 4 B @8 | Ammo List |  |
| OverrideProjectile | WAM2 | FormLink → Projectile, 4 B @12 | Override Projectile |  |
| OverrideShellCasing | WAM2 | FormLink → ArtObject, 4 B @16 | Override Shell Casing |  |
| ProjectilesCount | WAM2 | UInt8, 1 B @20 | Projectiles Count |  |
| NpcsUseAmmo | WAM2 | Bool, 1 B @21 | NPCs Use Ammo |  |
| WAM2Unknown1 | WAM2 | UInt8, 1 B @22 |  | **unknown** |
| WAMM | WAMM | ByteArray |  | **unknown**; may be absent; evidence: in no record of Starfield.esm |
| MeleeOrCreature | WAUD | Object SoundReference, 40 B @0 | Attack Sound |  |
| MeleeOrCreature.Start | WAUD | Guid, 16 B @0 | Start Event/Form | CK: "StartEvent" |
| MeleeOrCreature.Stop | WAUD | Guid, 16 B @16 | Stop | CK: "StopEvent" |
| MeleeOrCreature.Condition | WAUD | FormLink → ConditionRecord, 4 B @32 | Condition | CK: "Condition Form" |
| MeleeOrCreature.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @36 | Start Form | CK: "Event Form" |
| PrimedExplosive | WAUD | Object SoundReference, 40 B @40 | Throwable Primed Sound |  |
| PrimedExplosive.Start | WAUD | Guid, 16 B @40 | Start Event/Form | CK: "StartEvent" |
| PrimedExplosive.Stop | WAUD | Guid, 16 B @56 | Stop | CK: "StopEvent" |
| PrimedExplosive.Condition | WAUD | FormLink → ConditionRecord, 4 B @72 | Condition | CK: "Condition Form" |
| PrimedExplosive.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @76 | Start Form | CK: "Event Form" |
| DryFire | WAUD | Object SoundReference, 40 B @80 | Attack Fail Sound |  |
| DryFire.Start | WAUD | Guid, 16 B @80 | Start Event/Form | CK: "StartEvent" |
| DryFire.Stop | WAUD | Guid, 16 B @96 | Stop | CK: "StopEvent" |
| DryFire.Condition | WAUD | FormLink → ConditionRecord, 4 B @112 | Condition | CK: "Condition Form" |
| DryFire.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @116 | Start Form | CK: "Event Form" |
| Idle | WAUD | Object SoundReference, 40 B @120 | Idle Sound |  |
| Idle.Start | WAUD | Guid, 16 B @120 | Start Event/Form | CK: "StartEvent" |
| Idle.Stop | WAUD | Guid, 16 B @136 | Stop | CK: "StopEvent" |
| Idle.Condition | WAUD | FormLink → ConditionRecord, 4 B @152 | Condition | CK: "Condition Form" |
| Idle.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @156 | Start Form | CK: "Event Form" |
| Equip | WAUD | Object SoundReference, 40 B @160 | Equip Sound |  |
| Equip.Start | WAUD | Guid, 16 B @160 | Start Event/Form | CK: "StartEvent" |
| Equip.Stop | WAUD | Guid, 16 B @176 | Stop | CK: "StopEvent" |
| Equip.Condition | WAUD | FormLink → ConditionRecord, 4 B @192 | Condition | CK: "Condition Form" |
| Equip.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @196 | Start Form | CK: "Event Form" |
| Unequip | WAUD | Object SoundReference, 40 B @200 | Unequip Sound |  |
| Unequip.Start | WAUD | Guid, 16 B @200 | Start Event/Form | CK: "StartEvent" |
| Unequip.Stop | WAUD | Guid, 16 B @216 | Stop | CK: "StopEvent" |
| Unequip.Condition | WAUD | FormLink → ConditionRecord, 4 B @232 | Condition | CK: "Condition Form" |
| Unequip.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @236 | Start Form | CK: "Event Form" |
| FastEquip | WAUD | Object SoundReference, 40 B @240 | Fast Equip Sound |  |
| FastEquip.Start | WAUD | Guid, 16 B @240 | Start Event/Form | CK: "StartEvent" |
| FastEquip.Stop | WAUD | Guid, 16 B @256 | Stop | CK: "StopEvent" |
| FastEquip.Condition | WAUD | FormLink → ConditionRecord, 4 B @272 | Condition | CK: "Condition Form" |
| FastEquip.EventMapping | WAUD | FormLink → WWiseEventData, 4 B @276 | Start Form | CK: "Event Form" |
| SoundLevel | WAUD | Enum SoundLevel, 4 B @280 | Sound Level |  |
| WAUDUnknown2 | WAUD | Int32, 4 B @284 |  | **unknown** |
| WTURUnknown1 | WTUR | UInt8, 1 B @0 |  | **unknown** |
| WTURUnknown2 | WTUR | Float, 4 B @1 |  | **unknown** |
| WTURUnknown3 | WTUR | Float, 4 B @5 |  | **unknown** |
| WTURUnknown4 | WTUR | Float, 4 B @9 |  | **unknown** |
| WTURUnknown5 | WTUR | Float, 4 B @13 |  | **unknown** |
| WTURUnknown6 | WTUR | Float, 4 B @17 |  | **unknown** |
| WTURUnknown7 | WTUR | Float, 4 B @21 |  | **unknown** |
| WTURUnknown8 | WTUR | Float, 4 B @25 |  | **unknown** |
| ChargeFullPowerSeconds | WCHG | Float, 4 B @0 | Full Power (Seconds) | unit: seconds |
| ChargeMinPowerPerShot | WCHG | Float, 4 B @4 | Min Power Per Shot |  |
| ChargeCritBonus | WCHG | Float, 4 B @8 | Crit Charge Bonus |  |
| ChargeHoldInput | WCHG | Bool, 1 B @12 | Hold Input |  |
| ChargingAttack | WCHG | Bool, 1 B @13 | Charging Attack Enabled |  |
| AttackDamage | WDMG | Float, 4 B @0 | Base Damage |  |
| MinRange | WDMG | Float, 4 B @4 | Range - Min |  |
| MaxRange | WDMG | Float, 4 B @8 | Range - Max |  |
| OutOfRangeDamageMult | WDMG | Float, 4 B @12 | Out of Range Damage Mult |  |
| CritDamageMult | WDMG | Float, 4 B @16 | Crit Damage Mult |  |
| CriticalHitSpell | WDMG | FormLink → Spell, 4 B @20 | Crit Effect (Spell) |  |
| CritEffectOnDeathOnly | WDMG | Bool, 1 B @24 | Crit Effect on Death Only |  |
| HitBehavior | WDMG | Enum HitBehavior, 1 B @25 | Hit Behavior |  |
| Resistance | WDMG | FormLink → ActorValueInformation, 4 B @26 | Resistance |  |
| Skill | WDMG | FormLink → ActorValueInformation, 4 B @30 | Skill |  |
| WDMGUnknown4 | WDMG | Float, 4 B @34 |  | **unknown** |
| WDMGUnknown5 | WDMG | Float, 4 B @38 |  | **unknown** |
| WDMGUnknown6 | WDMG | Float, 4 B @42 |  | **unknown** |
| WDMGUnknown7 | WDMG | Float, 4 B @46 |  | **unknown** |
| WDMGUnknown8 | WDMG | Float, 4 B @50 |  | **unknown** |
| WDMGUnknown9 | WDMG | Float, 4 B @54 |  | **unknown** |
| CritChanceIncMult | WDMG | Float, 4 B @58 | Crit Chance Inc Mult |  |
| DamageTypes | DAMA | List | Damage Types | may be absent |
| DamageTypes[*] | DAMA | Object WeaponDamageType | Damage Type |  |
| DamageTypes[*].DamageType | DAMA | FormLink → DamageType, 4 B @0 | Type |  |
| DamageTypes[*].Value | DAMA | UInt32, 4 B @4 | Amount |  |
| DamageTypes[*].CurveTable | DAMA | FormLink → CurveTable, 4 B @8 | Curve Table |  |
| FiringType | WFIR | Enum Weapon.FiringTypeEnum, 1 B @0 | Firing Type |  |
| BurstCount | WFIR | UInt8, 1 B @1 | Burst count |  |
| RepeatableFire | WFIR | Bool, 1 B @2 | Repeatable Fire |  |
| AttackSeconds | WFIR | Float, 4 B @3 | Attack (Seconds) | unit: seconds |
| FireSeconds | WFIR | Float, 4 B @7 | Fire (Seconds) | unit: seconds |
| AttackDelaySeconds | WFIR | Float, 4 B @11 | Attack Delay (Seconds) | unit: seconds |
| BoltChargeSeconds | WFIR | Float, 4 B @15 | Bolt Charge (Seconds) | unit: seconds |
| BoltAction | WFIR | Bool, 1 B @19 | Bolt Action |  |
| DisableShellCaseEject | WFIR | Bool, 1 B @20 | Disable ShellCase Eject |  |
| ShotsPerSecond | WFIR | Float, 4 B @21 | Shots Per Second |  |
| WFIRUnknown7 | WFIR | Float, 4 B @25 |  | **unknown** |
| OverrideRateOfFire | WFIR | Bool, 1 B @29 | Override Rate of Fire |  |
| TriggerThresholdPrimaryTrigger | WFIR | Float, 4 B @30 | Trigger Threshold - Primary Trigger |  |
| WFIRUnknown10 | WFIR | UInt8, 1 B @34 |  | **unknown** |
| TriggerThresholdSecondStage | WFIR | Float, 4 B @35 | Trigger Threshold - Second Stage |  |
| HasStagedTrigger | WFIR | Bool, 1 B @39 | Use Staged Trigger |  |
| HasDualTrigger | WFIR | Bool, 1 B @40 | Has Dual Trigger |  |
| BurstDelaySeconds | WFIR | Float, 4 B @41 | Burst Delay (Seconds) | **unknown**; unit: seconds |
| NonPlayable | WFLG | Bool, 1 B @0 | Non-Playable |  |
| PlayerOnly | WFLG | Bool, 1 B @1 | Player Only |  |
| WFLGUnknown1 | WFLG | Bool, 1 B @2 |  | **unknown** |
| WFLGUnknown2 | WFLG | Bool, 1 B @3 |  | **unknown** |
| CannotDrop | WFLG | Bool, 1 B @4 | Can't Drop |  |
| MinorCrime | WFLG | Bool, 1 B @5 | Minor Crime |  |
| NonHostile | WFLG | Bool, 1 B @6 | Non-Hostile |  |
| WFLGUnknown3 | WFLG | Bool, 1 B @7 |  | **unknown** |
| WFLGUnknown4 | WFLG | Bool, 1 B @8 |  | **unknown** |
| WFLGUnknown5 | WFLG | Bool, 1 B @9 |  | **unknown** |
| WFLGUnknown6 | WFLG | Bool, 1 B @10 |  | **unknown** |
| WFLGUnknown7 | WFLG | Bool, 1 B @11 |  | **unknown** |
| WGENUnknown1 | WGEN | UInt32, 4 B @0 |  | **unknown** |
| BaseWeight | WGEN | Float, 4 B @4 | Base weight |  |
| BaseValue | WGEN | UInt32, 4 B @8 | Base value |  |
| BaseSpeed | WGEN | Float, 4 B @12 | Base Speed |  |
| AttackOxygenCost | WGEN | Float, 4 B @16 | Attack Oxygen Cost |  |
| WeaponBarrel | WGEN | FormLink → WeaponBarrelModel, 4 B @20 | Weapon Barrel |  |
| General | WABB | String |  | may be absent; translated text (.strings) |
| WMELUnknown1 | WMEL | UInt8, 1 B @0 |  | **unknown** |
| MeleeBashDamage | WMEL | Float, 4 B @1 | Bash Damage |  |
| MeleeReach | WMEL | Float, 4 B @5 | Reach |  |
| MeleeStagger | WMEL | Enum Stagger, 4 B @9 | Stagger |  |
| Power | QNAM | FormLink → ActorValueInformation, 4 B @0 | Power |  |
| PowerRechargeTime | QNAM | Float, 4 B @4 | Recharge time |  |
| PowerRechargeDelay | QNAM | Float, 4 B @8 | Recharge delay |  |
| ConsumeAmmo | QNAM | Bool, 1 B @12 | Consume Ammo |  |
| PowerBonus | QNAM | FormLink → ActorValueInformation, 4 B @13 | Power - Bonus |  |
| UsePower | QNAM | Bool, 1 B @17 | Use Power |  |
| QNAMUnknown1 | QNAM | UInt8, 1 B @18 |  | **unknown** |
| QNAMUnknown2 | QNAM | Float, 4 B @19 |  | **unknown** |
| QNAMUnknown3 | QNAM | UInt8, 1 B @23 |  | **unknown** |
| QNAMUnknown4 | QNAM | FormLink → CurveTable, 4 B @24 |  | **unknown** |
| QNAMUnknown5 | QNAM | Float, 4 B @28 |  | **unknown** |
| PowerConsumption | QNAM | FormLink → CurveTable, 4 B @32 | Power Consumption Multiplier Curve |  |
| WRLOUnknown1 | WRLO | Float, 4 B @0 |  | **unknown** |
| ReloadSpeed | WRLO | Float, 4 B @4 | Reload Speed | **unknown** |
| ReloadCharging | WRLO | Bool, 1 B @8 | Charging |  |
| ReloadSingle | WRLO | Bool, 1 B @9 | Single |  |
| WRUM | WRUM | ByteArray |  | **unknown**; may be absent |
| ApertureValueMin | WVAR | Float, 4 B @0 | Value - Min |  |
| ApertureValueMax | WVAR | Float, 4 B @4 | Value - Max |  |
| ApertureInputMin | WVAR | Float, 4 B @8 | Input - Min |  |
| ApertureInputMax | WVAR | Float, 4 B @12 | Input - Max |  |
| ApertureAcceleration | WVAR | Float, 4 B @16 | Acceleration |  |
| ApertureDeceleration | WVAR | Float, 4 B @20 | Deceleration |  |
| DistanceValueMin | WVAR | Float, 4 B @24 | Value - Min |  |
| DistanceValueMax | WVAR | Float, 4 B @28 | Value - Max |  |
| DistanceInputMin | WVAR | Float, 4 B @32 | Input - Min |  |
| DistanceInputMax | WVAR | Float, 4 B @36 | Input - Max |  |
| DistanceAcceleration | WVAR | Float, 4 B @40 | Acceleration |  |
| DistanceDeceleration | WVAR | Float, 4 B @44 | Deceleration |  |
| UseVariableRange | WVAR | Bool, 1 B @48 | Use Variable Range |  |
| FirstPersonModel |  | Object FirstPersonModel |  | may be absent |
| FirstPersonModel.File | MOD4 | AssetLink | 1st Person Model | may be absent |
| FirstPersonModel.LightLayer | FLLD | UInt32, 4 B | Light Layer: 0x1 Default Light Layer, 0x2 Helmet Light, 0x4 Ship Interior, 0x8 Ship Exterior | may be absent |
| FirstPersonModel.MaterialSwap | MO4S | FormLink → LayeredMaterialSwap, 4 B |  | may be absent |
| FirstPersonModel.ColorRemappingIndex | MO4C | Float, 4 B |  | may be absent |
| WVISUnknown1 | WVIS | Float, 4 B @0 |  | **unknown** |
| WVISUnknown2 | WVIS | Float, 4 B @4 |  | **unknown** |
| WVISUnknown3 | WVIS | Float, 4 B @8 |  | **unknown** |
| ImpactDataSet | WVIS | FormLink → ImpactDataSet, 4 B @12 | Impact Data Set |  |
| ColorRemappingIndex | WVIS | Float, 4 B @16 |  |  |
| ImageSpaceAdapter | WVIS | FormLink → ImageSpaceAdapter, 4 B @20 | Image Space Adapter |  |
| WTRMUnknown1 | WTRM | Float, 4 B @0 |  | **unknown** |
| WTRMUnknown2 | WTRM | UInt8, 1 B @4 |  | **unknown** |
| WTRMUnknown3 | WTRM | Float, 4 B @5 |  | **unknown** |
| WTRMUnknown4 | WTRM | Float, 4 B @9 |  | **unknown** |
| WTRMUnknown5 | WTRM | Float, 4 B @13 |  | **unknown** |
| MajorFlags |  | Enum Weapon.MajorFlag | Record Flags | not declared in Mutagen's XML: Mutagen adds it for majorFlag="true" (its property manifest: derived="majorFlag"); the record header's flags (MajorRecordFlagsRaw) as this record type names them |

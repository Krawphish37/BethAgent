# Names 1.1 loses against 1.0.7

Made by build/lost-names.py from the two versions' schema databases (Mutagen 0.55.0-plain.8 and 0.55.0-rebuild.7). A query that names a lost field
stops with an error; the names it offers are the nearest by spelling, often not the new one, so look here. A field of the same name
with another kind of value or scale, and a choice with another name or number, change an answer without an error.

Kinds of value: Enum is one name of a list, Flags a list of names, FormLink a link to a record, UInt8 to Int64 a whole number,
Float a number with decimals, P2Float and P3Float two or three of them, Bool yes or no (1 or 0), Percent a part of 1.

Some rows under "Gone" are parts whose object got another name, with the values still there under it (ArmorModel is now Model,
AdaptiveTriggerEffect is AdaptiveTriggerWfirWaimEntry, the navmesh info map's island data has new names).

## Starfield

### Renamed

| As a query names it | In | 1.0.7 | 1.1 | Kind of value, where it changed |
|---|---|---|---|---|
| `ArmorAddon.UnknownMale` | ArmorAddon | UnknownMale | Unknown | UInt8 is now UInt16 |
| `ConstructibleObject.ConstructableComponents`, `ConstructibleObject_ConstructableComponents.Value` | ConstructibleObject | ConstructableComponents | ConstructibleComponents |  |
| `DialogResponses_Responses.CreationTime`, `DialogTopic_Responses_Responses.CreationTime`, `Quest_DialogTopics_Responses_Responses.CreationTime` | DialogResponse | CreationTime | NAM9 | UInt64 is now raw bytes |
| `Impact.FootstepExplosion` | Impact | FootstepExplosion | NAM3 |  |
| `Light.Unused` | Light | Unused | Unknown | raw bytes is now UInt8 |
| `LightingTemplate.Unused2` | LightingTemplate | Unused2 | Unknown8 |  |
| `ObjectEffect.BaseEnchantment` | ObjectEffect | BaseEnchantment | Unknown7 |  |
| `ObjectEffect.CastType` | ObjectEffect | CastType | Unknown3 | Enum is now UInt8 |
| `ObjectEffect.EnchantType` | ObjectEffect | EnchantType | Unknown6 | UInt8 is now raw bytes |
| `ObjectEffect.EnchantmentAmount` | ObjectEffect | EnchantmentAmount | Unknown4 |  |
| `ObjectEffect.EnchantmentCost` | ObjectEffect | EnchantmentCost | Unknown1 |  |
| `ObjectEffect.Flags` | ObjectEffect | Flags | Unknown2 |  |
| `ObjectEffect.TargetType` | ObjectEffect | TargetType | Unknown5 | Enum is now UInt8 |
| `ObjectEffect.WornRestrictions` | ObjectEffect | WornRestrictions | Unknown8 | FormLink is now UInt32 |
| `Cell.Ownership_NoCrimeUnused`, `PlacedNpc.Ownership_NoCrimeUnused`, `PlacedBeam.Ownership_NoCrimeUnused` and 10 more | Ownership | NoCrimeUnused | Unknown2 |  |
| `PhotoModeFeature.UnknownFNAM1a` | PhotoModeFeature | UnknownFNAM1a | UnknownFNAM1 | UInt32 is now Int64 |
| `Projectile.UnknownPROD4` | Projectile | UnknownPROD4 | Type | UInt8 is now Enum |
| `Race.MorphRace` | Race | MorphRace | NAM8 |  |
| `Relationship.AssociationType` | Relationship | AssociationType | Unknown3 | FormLink is now UInt32 |
| `Relationship.Flags` | Relationship | Flags | Unknown2 | Enum is now UInt8 |
| `Relationship.Unused` | Relationship | Unused | Unknown1 |  |
| `Traversal.Unknown` | Traversal | Unknown | Unknown4 |  |

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| TrackDamageEffectData | TrackDamageEffectData | (the whole record type) |
| ArmorModification, ContainerModification, FloraModification, NpcModification, ObjectModification, SpaceshipModification and 2 more | AObjectModification | LevelTierScaledOffset, MaxRank |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | AdaptiveTriggerEffect | Unknown1, Unknown2, Unknown3, Unknown4 |
| Ammunition | Ammunition | FlagsUnused |
| - | AreVehiclesUnlockedConditionData | FirstParameter, FirstUnusedStringParameter, SecondParameter, SecondUnusedStringParameter |
| ArmorAddon | ArmorAddon | BoneScaleModifiers, BoneScaleModifiers.Female, BoneScaleModifiers.Male, UnknownFemale |
| ArmorAddon | ArmorAddonBoneScaleModifier | BoneName, ScaleDelta |
| Armor, ArmorAddon | ArmorModel | ColorRemappingIndex, File, Flags, FlagsVestigial, LightLayer, MaterialPermutations, MaterialSwaps, MaterialSwaps2, TextureFileHashes |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | BlockEditorMetaDataComponent | UnknownDouble1, UnknownDouble2 |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | BlueprintComponentItem | OldValue1, OldValue2, OldValue3, OldValueFlags |
| Cell, Worldspace | CellGrid | Unused |
| Cell, Worldspace | CellLighting | Unused |
| ConditionRecord | ConditionRecord | Components |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | DisplayCaseExclusivity | ExclusiveDisplaySlots |
| Furniture, Terminal | FurnitureMarkerParameters | EntryTypesUnused, ExitTypesUnused |
| - | GetGameplayOptionCurrentValueConditionData | FirstParameter, FirstUnusedStringParameter, SecondParameter, SecondUnusedStringParameter |
| HeadPart | HeadPart | Parts |
| LegendaryItem | LegendaryItemQualityCost | Unknown1, Unknown2, Unknown3 |
| LegendaryItem | LegendaryItemRankCost | Unknown1, Unknown2, Unknown3 |
| Light | LightGobo | Unused |
| Light, PlacedObject | LightRoundness | Unused |
| LoadScreen | LoadScreen | CameraPath, LoadingScreenNif, Rotation, Transform, Zoom |
| LoadScreen | LoadScreenRotation | Max, Min |
| LoadScreen | LoadScreenZoom | Max, Min |
| Location | LocationCellEnablePoint | Unused |
| PlacedObject, TerminalMenu | LockData | FlagsUnused |
| MagicEffect | MagicEffectTrackDamageArchetype | Association |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, Ammunition, AnimatedObject and 90 more | Model | MaterialPermutations |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, Ammunition, AnimatedObject and 90 more | ModelMaterialPermutation | Materials, Name |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, Ammunition, AnimatedObject and 90 more | ModelMaterialPermutationEntry | Extension, FileHash, FolderHash, MaterialPath, MeshPart |
| MusicType | MusicTypeData | PriorityUnused |
| NavigationMeshInfoMap | NavigationMapInfo | CellBorderSides, DynamicLinkedDoors, IslandData, Traversals |
| NavigationMeshObstacleCoverManager | NavigationMeshObstacleCoverSegment | Data, End, Start |
| NavigationMeshInfoMap | NavmeshIslandData | Max, Min, Triangles, Vertices |
| NavigationMeshInfoMap | NavmeshPathingCell | Crc |
| NavigationMeshInfoMap | NavmeshTraversal | CellOrObject, Flags, FromNavmesh, FromPosition, ToNavmesh, ToPosition, Traversal, Type, UnknownVector |
| Note | NoteSound | Sound |
| Npc | Npc | FollowerCommandPackageList, FollowerElevatorPackageList, GuardWarnOverridePackageList, ObserveDeadBodyOverridePackageList, SightDetectionPackageList, SoundDetectionPackageList |
| Npc | NpcRaceOverrideGeneral | UnknownInt16a, UnknownInt16b |
| ObjectEffect | ObjectEffect | ChargeTime |
| ObjectSwap | ObjectSwap | SwapMap |
| ObjectSwap | ObjectSwapItem | Original, Replacement |
| PERS | PERSItem | PersistentId |
| HeadPart | Part | FileName, PartType |
| PhotoModeFeature | PhotoModeFeature | UnknownFNAM1b |
| PlacedNpc | PlacedNpc | HasPlacementData, LayeredMaterialSwaps, XFLG |
| PlacedObject | PlacedObject | HasPlacementData |
| PlacedObject | PlacedObjectGoboAnimatedProperties | Unused |
| PlacedObject | PlacedObjectLightColor | Unknown1, Unknown2, Unused |
| PlacedObject | PlacedObjectLightFlicker | FlickerEffectUnused |
| PlacedObject | PlacedObjectLighting | Unused2 |
| PlacedObject | PlacedObjectProjectedDecal | Unused |
| PlacedObject | PlacedObjectShipArrival | Unknown1, Unknown2, Unknown3, Unknown4, Unknown5 |
| PlacedObject | PlacedObjectSpline | Unused |
| PlanetContentManagerTree | PlanetContentManagerTree | Components |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | PlanetModelComponentXMPM | UnknownItems |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | PlanetModelComponentXMPMItem | UnknownString, UnknownSubItems |
| Quest | QuestObjectiveTarget | FlagsUnused |
| Quest | QuestStageCompleteData | RewardCount |
| - | RadioReceiver | Frequency, NoSignalStatic, StartsActive, Volume |
| Region | Region | Map |
| Region | RegionMap | Name |
| Region | RegionSound | Keywords, Sound, Unused |
| Region | RegionSounds | Music, Sounds |
| ResearchProject | ResearchProject | ConditionsHaveNoCount |
| - | StarOrbitalData | Aphelion, ApplyOrbitalVelocity, AxialTilt, Eccentricity, GeostationaryOrbit, Incline, MajorAxis, MeanOrbit, MinorAxis, RotationalVelocity |
| - | StarfieldMod | TrackDamageEffectDatas |
| TalkingActivator | TalkingActivator | Components, DefaultLayer, Destructible, ObjectPaletteDefaults, SnapBehavior, SnapTemplate, Transforms, VirtualMachineAdapter, XALG |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | UnknownComponent | Data, TypeName |
| Activator, ActorValueModulation, AddonNode, AimOpticalSightMarker, AnimatedObject, Armor and 83 more | VolumesUnknownEnderEmptyPadded | Unused |
| Worldspace | Worldspace | LightLayers |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `Scene_Actions.EndPhase`, `Quest_Scenes_Actions.EndPhase` | ASceneAction | EndPhase | UInt16 | UInt32 |
| `Scene_Actions.StartPhase`, `Quest_Scenes_Actions.StartPhase` | ASceneAction | StartPhase | UInt16 | UInt32 |
| `AimAssistPose.AttachPoints` | AimAssistPose | AttachPoints | Object | List |
| `Npc_Components.ENAM`, `Book_Components.ENAM`, `Cell_Components.ENAM` and 94 more | AnimationGraphComponent | ENAM | Bool | String |
| - | ArmorAddon | AltSkeleton.Female | Object | String |
| - | ArmorAddon | AltSkeleton.Male | Object | String |
| `ArmorAddon.ExtraLightLayers`, `ArmorAddon_ExtraLightLayers.Value` | ArmorAddon | ExtraLightLayers | list of Enum | list of UInt32 |
| `Npc_Attacks.AttackData_Stagger`, `Race_Attacks.AttackData_Stagger` | AttackData | Stagger | FormLink | Float |
| `BendableSpline.DefaultColor` | BendableSpline | DefaultColor | P3Float | Color |
| `Biome_ProceduralObjectGeneration_Objects.Unknown1` | BiomeObject | Unknown1 | Enum | UInt32 |
| `Biome_ProceduralObjectGeneration_Objects.Unknown20` | BiomeObject | Unknown20 | Enum | UInt32 |
| `Biome_ProceduralObjectGeneration.BNAM` | BiomeProceduralObjectGeneration | BNAM | Bool | Int32 |
| `Npc_Components.UnknownByte`, `Book_Components.UnknownByte`, `Cell_Components.UnknownByte` and 94 more | BlockEditorMetaDataComponent | UnknownByte | Enum | UInt8 |
| `Npc_Components_BODSRows_BODSItems.Unknown`, `Book_Components_BODSRows_BODSItems.Unknown`, `Cell_Components_BODSRows_BODSItems.Unknown` and 94 more | BlueprintComponentBODSItem | Unknown | Enum | Int32 |
| `Cell_WaterVelocities.Unknown`, `PlacedObject_WaterVelocities.Unknown`, `Worldspace_TopCell_WaterVelocities.Unknown` and 1 more | CellWaterVelocity | Unknown | Float | Int32 |
| `Race.ChargenAndSkintones_Male_Chargen_NNAM`, `Race.ChargenAndSkintones_Female_Chargen_NNAM` | Chargen | NNAM | P3Float | raw bytes |
| `Npc_Components.MOD2`, `Book_Components.MOD2`, `Cell_Components.MOD2` and 94 more | CityMapsUsageComponent | MOD2 | String | raw bytes |
| `Class.Unknown` | Class | Unknown | UInt32 | Int32 |
| `DialogResponses.Flags_Flags`, `DialogTopic_Responses.Flags_Flags`, `Quest_DialogTopics_Responses.Flags_Flags` | DialogResponseFlags | Flags | Enum | Int16 |
| `DialogResponses.TPIC`, `DialogTopic_Responses.TPIC`, `Quest_DialogTopics_Responses.TPIC` | DialogResponses | TPIC | raw bytes | FormLink |
| `DialogResponses.SetParentQuestStage_OnBegin`, `DialogTopic_Responses.SetParentQuestStage_OnBegin`, `Quest_DialogTopics_Responses.SetParentQuestStage_OnBegin` | DialogSetParentQuestStage | OnBegin | Int16 | UInt16 |
| `DialogResponses.SetParentQuestStage_OnEnd`, `DialogTopic_Responses.SetParentQuestStage_OnEnd`, `Quest_DialogTopics_Responses.SetParentQuestStage_OnEnd` | DialogSetParentQuestStage | OnEnd | Int16 | UInt16 |
| `Door_NavmeshGeometry_DoorTriangles.Unknown`, `Static_NavmeshGeometry_DoorTriangles.Unknown`, `Activator_NavmeshGeometry_DoorTriangles.Unknown` and 5 more | DoorTriangle | Unknown | UInt32 | Int32 |
| `SoundEchoMarker_Markers.ANAM`, `SoundEchoMarker.DefaultStartMarker_ANAM` | EchoMarker | ANAM | UInt32 | raw bytes |
| `SoundEchoMarker_Markers.ENAM`, `SoundEchoMarker.DefaultStartMarker_ENAM` | EchoMarker | ENAM | Bool | raw bytes |
| `Spell_Effects.MUID`, `Ingestible_Effects.MUID`, `ObjectEffect_Effects.MUID` | Effect | MUID | UInt32 | Int32 |
| `PlacedNpc.ExternalEmittance_Unknown2`, `PlacedObject.ExternalEmittance_Unknown2` | ExternalEmittance | Unknown2 | Bool | UInt8 |
| `LeveledNpc_FilterKeywordChances.Unknown`, `LeveledItem_FilterKeywordChances.Unknown`, `LeveledBaseForm_FilterKeywordChances.Unknown` | FilterKeywordChance | Unknown | FormLink | Int32 |
| `Weapon.FirstPersonModel_LightLayer` | FirstPersonModel | LightLayer | Enum | UInt32 |
| `Flora.FNAM` | Flora | FNAM | UInt16 | raw bytes |
| `Flora.JNAM` | Flora | JNAM | UInt16 | raw bytes |
| - | GetCurrentCastingTypeConditionData | FirstParameter | Enum | Int32 |
| - | GetEquippedItemTypeConditionData | FirstParameter | Enum | Int32 |
| - | GetIsAlignmentConditionData | FirstParameter | Enum | Int32 |
| - | GetIsUsedItemEquipTypeConditionData | FirstParameter | FormLink | Enum |
| `PlacedNpc.GroupedPackIn_LNAM`, `PlacedObject.GroupedPackIn_LNAM` | GroupedPackIn | LNAM | UInt32 | raw bytes |
| - | HasBoundWeaponEquippedConditionData | FirstParameter | Enum | Int32 |
| - | HasEquippedSpellConditionData | FirstParameter | Enum | Int32 |
| - | IsInCriticalStageConditionData | FirstParameter | Enum | Int32 |
| - | IsWardStateConditionData | FirstParameter | Enum | Int32 |
| `Key_Resources.Unknown`, `MiscItem_Resources.Unknown`, `Ingestible_Resources.Unknown` | ItemResource | Unknown | FormLink | UInt32 |
| `LensFlare_Sprites.Data_Tint` | LensFlareSpriteData | Tint | P3Float | Color |
| `LeveledBaseForm_Entries.Count` | LeveledBaseFormEntry | Count | UInt16 | Int16 |
| `LeveledBaseForm_Entries.Unused2` | LeveledBaseFormEntry | Unused2 | UInt8 | Int8 |
| `LeveledItem_Entries.Unused2` | LeveledItemEntry | Unused2 | UInt8 | Int8 |
| `LeveledNpc_Entries.Count` | LeveledNpcEntry | Count | UInt16 | Int16 |
| `LeveledNpc_Entries.Unused2` | LeveledNpcEntry | Unused2 | UInt8 | Int8 |
| `LeveledPackIn_Entries.Count` | LeveledPackInEntry | Count | UInt16 | Int16 |
| `LeveledPackIn_Entries.Unused2` | LeveledPackInEntry | Unused2 | UInt8 | Int8 |
| `LeveledSpaceCell_Entries.Count` | LeveledSpaceCellEntry | Count | UInt16 | Int16 |
| `LeveledSpaceCell_Entries.Unused2` | LeveledSpaceCellEntry | Unused2 | UInt8 | Int8 |
| `LocationReferenceType.TNAM` | LocationReferenceType | TNAM | Enum | raw bytes |
| `MaterialType.HavokDisplayColor` | MaterialType | HavokDisplayColor | P3Float | Color |
| `Message.BNAM` | Message | BNAM | Int32 | UInt32 |
| `Key.Model_LightLayer`, `Book.Model_LightLayer`, `Door.Model_LightLayer` and 258 more | Model | LightLayer | Enum | UInt32 |
| `MusicTrack.MSTF` | MusicTrack | MSTF | Bool | raw bytes |
| `MusicType.UNAM` | MusicType | UNAM | UInt64 | raw bytes |
| `MusicType.VNAM` | MusicType | VNAM | UInt64 | raw bytes |
| `MusicType.Data_Priority` | MusicTypeData | Priority | UInt8 | UInt16 |
| `NavigationMeshObstacleCoverManager_SubObjects.DATAs`, `NavigationMeshObstacleCoverManager_SubObjects_DATAs.Value` | NavigationMeshObstacleManagerSubObject | DATAs | list of Object | list of raw bytes |
| `Door_NavmeshGeometry_Vertices.Unknown`, `Static_NavmeshGeometry_Vertices.Unknown`, `Activator_NavmeshGeometry_Vertices.Unknown` and 5 more | NavmeshVertex | Unknown | Bool | Int32 |
| `Npc.UnknownAIDT` | Npc | UnknownAIDT | Bool | UInt8 |
| `Npc.FLEE_UnknownInt` | NpcFLEE | UnknownInt | Float | Int32 |
| `Npc_RDSAs.UnknownInt5` | NpcRDSA | UnknownInt5 | Float | Int32 |
| `Npc.ONA2_Size` | NpcRaceOverride | Size | Enum | Object |
| `Npc.ONA2_Unknown7_UnknownUInt8` | NpcRaceOverrideUnknown7 | UnknownUInt8 | Bool | UInt8 |
| `NpcModification_Properties.Value`, `ArmorModification_Properties.Value`, `FloraModification_Properties.Value` and 10 more | ObjectModIntProperty | Value | UInt32 | Int32 |
| `NpcModification_Properties.Value2`, `ArmorModification_Properties.Value2`, `FloraModification_Properties.Value2` and 10 more | ObjectModIntProperty | Value2 | UInt32 | Int32 |
| `ObjectVisibilityManager_Objects.ObjectBounds` | ObjectVisibilityManagerItem | ObjectBounds | Object | List |
| `Npc_Components.FLTR`, `Book_Components.FLTR`, `Cell_Components.FLTR` and 191 more | ObjectWindowFilterComponent | FLTR | List | String |
| `Npc_Components.Unknown1`, `Book_Components.Unknown1`, `Cell_Components.Unknown1` and 94 more | OrbitedDataComponent | Unknown1 | Double | UInt64 |
| `Cell.Ownership_Unknown`, `PlacedNpc.Ownership_Unknown`, `PlacedBeam.Ownership_Unknown` and 10 more | Ownership | Unknown | FormLink | Int32 |
| `Perk_VirtualMachineAdapter_ScriptFragments_Fragments.Index` | PerkScriptFragment | Index | UInt32 | UInt16 |
| `PlacedObject.LightLayerData` | PlacedObject | LightLayerData | Enum | UInt32 |
| `PlacedObject.Lighting_Unknown2` | PlacedObjectLighting | Unknown2 | Bool | UInt8 |
| `PlacedObject.ProjectedDecal_UnknownInt` | PlacedObjectProjectedDecal | UnknownInt | Bool | UInt8 |
| `PlacedObject.VolumeData_Unknown19` | PlacedObjectVolumeData | Unknown19 | Bool | Int8 |
| `PlacedObject.VolumeData_Unknown3` | PlacedObjectVolumeData | Unknown3 | UInt32 | Int32 |
| `PlanetContentManagerBranchNode.ChildSelection` | PlanetContentManagerBranchNode | ChildSelection | Enum | Int32 |
| `Npc_Components.NAM4`, `Book_Components.NAM4`, `Cell_Components.NAM4` and 94 more | PlanetContentManagerContentPropertiesComponent | NAM4 | Color | raw bytes |
| `Npc_Components.NAM5`, `Book_Components.NAM5`, `Cell_Components.NAM5` and 94 more | PlanetContentManagerContentPropertiesComponent | NAM5 | FormLink | UInt32 |
| `Npc_Components.UNAM`, `Book_Components.UNAM`, `Cell_Components.UNAM` and 94 more | PlanetContentManagerContentPropertiesComponent | UNAM | FormLink | UInt32 |
| `Npc_Components.ZNAM`, `Book_Components.ZNAM`, `Cell_Components.ZNAM` and 94 more | PlanetContentManagerContentPropertiesComponent | ZNAM | Float | UInt32 |
| `PlanetContentManagerTree.NAM1` | PlanetContentManagerTree | NAM1 | Enum | raw bytes |
| `PlanetContentManagerTree.NAM2` | PlanetContentManagerTree | NAM2 | Enum | raw bytes |
| `PlanetContentManagerTree.NAM5` | PlanetContentManagerTree | NAM5 | Bool | raw bytes |
| `Planet.Details_RandomSeed` | PlanetDetails | RandomSeed | UInt32 | Int32 |
| `Planet.Details_Unknown1` | PlanetDetails | Unknown1 | String | Int32 |
| `Npc_Components_XMPM_UnknownItems_UnknownSubItems.FileHash`, `Book_Components_XMPM_UnknownItems_UnknownSubItems.FileHash`, `Cell_Components_XMPM_UnknownItems_UnknownSubItems.FileHash` and 94 more | PlanetModelComponentXMPMSubItem | FileHash | UInt32 | Int32 |
| `Npc_Components_XMPM_UnknownItems_UnknownSubItems.FolderHash`, `Book_Components_XMPM_UnknownItems_UnknownSubItems.FolderHash`, `Cell_Components_XMPM_UnknownItems_UnknownSubItems.FolderHash` and 94 more | PlanetModelComponentXMPMSubItem | FolderHash | UInt32 | Int32 |
| `Scene_Actions.ATTR`, `Quest_Scenes_Actions.ATTR` | PlayerDialogueSceneAction | ATTR | UInt32 | raw bytes |
| `Projectile.UnknownPROD1` | Projectile | UnknownPROD1 | FormLink | UInt32 |
| `Quest_VirtualMachineAdapter_Fragments.Stage` | QuestScriptFragment | Stage | UInt32 | UInt16 |
| `Quest_VirtualMachineAdapter_Fragments.StageIndex` | QuestScriptFragment | StageIndex | UInt32 | Int32 |
| `Relationship.Rank` | Relationship | Rank | Enum | UInt16 |
| `Key_Destructible_Resistances.Unknown`, `Npc_Destructible_Resistances.Unknown`, `Book_Destructible_Resistances.Unknown` and 108 more | ResistanceDestructible | Unknown | FormLink | UInt32 |
| `Scene.BOLV`, `Quest_Scenes.BOLV` | Scene | BOLV | Bool | raw bytes |
| `Scene.JNAM`, `Quest_Scenes.JNAM` | Scene | JNAM | UInt32 | raw bytes |
| `Scene.SCPI`, `Quest_Scenes.SCPI` | Scene | SCPI | UInt16 | raw bytes |
| `Scene.SPRK`, `Quest_Scenes.SPRK` | Scene | SPRK | UInt16 | raw bytes |
| `Scene.SPRW`, `Quest_Scenes.SPRW` | Scene | SPRW | UInt32 | raw bytes |
| `Scene_Actors.ID`, `Quest_Scenes_Actors.ID` | SceneActor | ID | UInt32 | Int32 |
| `Scene_Phases.SPMV`, `Quest_Scenes_Phases.SPMV` | ScenePhase | SPMV | Bool | raw bytes |
| `Scene_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Index`, `Quest_Scenes_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Index`, `DialogResponses_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Index` and 2 more | ScenePhaseFragment | Index | UInt32 | UInt8 |
| `Scene_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Unknown`, `Quest_Scenes_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Unknown`, `DialogResponses_VirtualMachineAdapter_ScriptFragments_PhaseFragments.Unknown` and 2 more | ScenePhaseFragment | Unknown | UInt8 | UInt32 |
| `Scene.SetParentQuestStage_OnBegin`, `Quest_Scenes.SetParentQuestStage_OnBegin`, `Scene_Phases.PhaseSetParentQuestStage_OnBegin` and 1 more | SceneSetParentQuestStage | OnBegin | Int16 | UInt16 |
| `Scene.SetParentQuestStage_OnEnd`, `Quest_Scenes.SetParentQuestStage_OnEnd`, `Scene_Phases.PhaseSetParentQuestStage_OnEnd` and 1 more | SceneSetParentQuestStage | OnEnd | Int16 | UInt16 |
| `Terminal_VirtualMachineAdapter_ScriptFragments_Fragments.FragmentIndex`, `TerminalMenu_VirtualMachineAdapter_ScriptFragments_Fragments.FragmentIndex` | ScriptFragmentIndexed | FragmentIndex | UInt32 | UInt16 |
| `Npc_Components.ESSF`, `Book_Components.ESSF`, `Cell_Components.ESSF` and 94 more | SpaceshipEquipmentComponent | ESSF | Bool | raw bytes |
| `StarfieldModHeader.CHGL` | StarfieldModHeader | CHGL | UInt32 | raw bytes |
| `StaticCollection_Parts.Unknown` | StaticPart | Unknown | FormLink | Int32 |
| `SurfaceBlock.NAM2` | SurfaceBlock | NAM2 | P2Int32 | Int64 |
| `SurfaceBlock.NAM3` | SurfaceBlock | NAM3 | P2Int32 | Object |
| `SurfaceTree.CNAM` | SurfaceTree | CNAM | UInt32 | raw bytes |
| `SurfaceTree.DNAM` | SurfaceTree | DNAM | UInt32 | raw bytes |
| `Terminal.FNPR`, `Terminal_FNPR.Value` | Terminal | FNPR | List | raw bytes |
| `Terminal.GNAM` | Terminal | GNAM | UInt16 | raw bytes |
| `Terminal.JNAM` | Terminal | JNAM | UInt16 | raw bytes |
| `Terminal.PNAM` | Terminal | PNAM | Color | raw bytes |
| `TextureSet.ODTY` | TextureSet | ODTY | Float | raw bytes |
| `Scene_Actions.CNAM`, `Quest_Scenes_Actions.CNAM` | TimelineSceneAction | CNAM | FormLink | Int32 |
| `Weapon.BNAM` | Weapon | BNAM | Bool | raw bytes |
| `Weapon.QNAMUnknown1` | Weapon | QNAMUnknown1 | Bool | UInt8 |
| `Weapon.QNAMUnknown3` | Weapon | QNAMUnknown3 | Bool | UInt8 |
| `Weapon.WAIMUnknown1` | Weapon | WAIMUnknown1 | Bool | UInt8 |
| `Weapon.WAIMUnknown2` | Weapon | WAIMUnknown2 | Bool | UInt8 |
| `Weapon.WAIMUnknown3` | Weapon | WAIMUnknown3 | Bool | UInt8 |
| `Weapon.WAIMUnknown4` | Weapon | WAIMUnknown4 | Bool | UInt8 |
| `Weapon.WAUDUnknown2` | Weapon | WAUDUnknown2 | Enum | Int32 |
| `Weapon.WFIRUnknown10` | Weapon | WFIRUnknown10 | Bool | UInt8 |
| `Weapon.WTRMUnknown2` | Weapon | WTRMUnknown2 | Bool | UInt8 |
| `Weapon.WTURUnknown1` | Weapon | WTURUnknown1 | Bool | UInt8 |
| `Weather.CLDC` | Weather | CLDC | FormLink | raw bytes |
| `Npc_Components.PNAM`, `Book_Components.PNAM`, `Cell_Components.PNAM` and 94 more | WorldSpaceOverlayComponent | PNAM | Int32 | raw bytes |
| `Npc_Components.SNAM`, `Book_Components.SNAM`, `Cell_Components.SNAM` and 94 more | WorldSpaceOverlayComponent | SNAM | Int32 | raw bytes |

### Same name, the number on another scale

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `BodyPartData_Parts.HealthPercent` | BodyPart | HealthPercent | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.ToHitChance` | BodyPart | ToHitChance | a part of 1: the stored number over 100 | the stored number |
| `Terminal_MarkerParameters.RotationZ`, `Furniture_MarkerParameters.RotationZ` | FurnitureMarkerParameters | RotationZ | in radians, as stored | in degrees (stored in radians) |
| `Light.GoboData_AnimatedWaveRotation` | LightGobo | AnimatedWaveRotation | in radians, as stored | in degrees (stored in radians) |
| `Light.GoboData_StaticRotation` | LightGobo | StaticRotation | in radians, as stored | in degrees (stored in radians) |
| - | MovementRotationData | Run | in radians, as stored | in degrees (stored in radians) |
| - | MovementRotationData | Walk | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleXDegrees`, `Npc.ObjectPaletteDefaults_AngleXDegrees`, `Door.ObjectPaletteDefaults_AngleXDegrees` and 124 more | ObjectPaletteDefaults | AngleXDegrees | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleXVariance`, `Npc.ObjectPaletteDefaults_AngleXVariance`, `Door.ObjectPaletteDefaults_AngleXVariance` and 124 more | ObjectPaletteDefaults | AngleXVariance | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleYDegrees`, `Npc.ObjectPaletteDefaults_AngleYDegrees`, `Door.ObjectPaletteDefaults_AngleYDegrees` and 124 more | ObjectPaletteDefaults | AngleYDegrees | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleYVariance`, `Npc.ObjectPaletteDefaults_AngleYVariance`, `Door.ObjectPaletteDefaults_AngleYVariance` and 124 more | ObjectPaletteDefaults | AngleYVariance | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleZDegrees`, `Npc.ObjectPaletteDefaults_AngleZDegrees`, `Door.ObjectPaletteDefaults_AngleZDegrees` and 124 more | ObjectPaletteDefaults | AngleZDegrees | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_AngleZVariance`, `Npc.ObjectPaletteDefaults_AngleZVariance`, `Door.ObjectPaletteDefaults_AngleZVariance` and 124 more | ObjectPaletteDefaults | AngleZVariance | in radians, as stored | in degrees (stored in radians) |
| `Key.ObjectPaletteDefaults_SlopeLimit`, `Npc.ObjectPaletteDefaults_SlopeLimit`, `Door.ObjectPaletteDefaults_SlopeLimit` and 124 more | ObjectPaletteDefaults | SlopeLimit | in radians, as stored | in degrees (stored in radians) |
| `Planet.OrbitalData_PerihelionAngle` | OrbitalData | PerihelionAngle | in radians, as stored | in degrees (stored in radians) |
| `Planet.OrbitalData_StartAngle` | OrbitalData | StartAngle | in radians, as stored | in degrees (stored in radians) |
| `PlacedNpc.Health` | PlacedNpc | Health | the stored number | a part of 1 |
| `PlacedObject.HealthPercent` | PlacedObject | HealthPercent | the stored number | a part of 1 |
| `Weather.TransDelta` | Weather | TransDelta | the stored number times 4 | the stored number times 0.25 over 255 |
| `Weather.WindDirection` | Weather | WindDirection | the stored number over 360 | the stored number times 360 over 255 |
| `Weather.WindDirectionRange` | Weather | WindDirectionRange | the stored number over 180 | the stored number times 180 over 255 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `NpcModification.MajorFlags`, `ArmorModification.MajorFlags`, `FloraModification.MajorFlags` and 5 more | AObjectModification.MajorFlag |  | LegendaryMod: 8 -> 16, ModCollection: 64 -> 128 |
| `Perk_Ranks_Effects.EntryPoint` | APerkEntryPointEffect.EntryType | ModShipLinearAcceleration |  |
| `Quest_Aliases.Flags`, `Quest_Aliases_Collection.ReferenceAlias_Flags` | AQuestAlias.Flag | Consumable, CurrentAliasPlanet, CurrentAliasSystem, MatchingRefFromCrowd, QuestObjectCargo, SearchShipLocations |  |
| `Scene_Actions.Flags`, `Quest_Scenes_Actions.Flags` | ASceneAction.Flag | AnimationOnlyMovement, DisableCameraSpeakerTarget (now CameraSpeakerTarget), RunOnEndOfPhase |  |
| `ActionRecord.MajorFlags` | ActionRecord.MajorFlag |  | Restricted: 32768 -> 524288 |
| `ActorValueInformation.Flags` | ActorValueInformation.Flag | Unused13, Unused16, Unused25, Unused28, Unused6, ValueLessThanOne (now HasMinAndMax) |  |
| `ActorValueModulation.TextureType` | ActorValueModulation.TextureTypeEnum |  | AO: 8 -> 16, Conditions: 32 -> 64, Emissive: 64 -> 128, Metal: 16 -> 32, Normal: 4 -> 8, Opacity: 2 -> 4, Rough: 1 -> 2 |
| - | Alignment | the whole list: Evil, Good, Neutral, VeryEvil, VeryGood |  |
| `Armor.MajorFlags` | Armor.MajorFlag | Shield |  |
| `Npc_Components.DAT2DataTypeState`, `Book_Components.DAT2DataTypeState`, `Cell_Components.DAT2DataTypeState` and 94 more | BlockEditorMetaDataComponent.DAT2DataType | Break0, Break1 | Absent: 4 -> 1 |
| `Npc_Components.UnknownByte`, `Book_Components.UnknownByte`, `Cell_Components.UnknownByte` and 94 more | BlockEditorMetaDataComponent.SourceTypeOption | the whole list: Block, Planet |  |
| `Npc_Components_BODSRows_BODSItems.Unknown`, `Book_Components_BODSRows_BODSItems.Unknown`, `Cell_Components_BODSRows_BODSItems.Unknown` and 94 more | BlueprintComponentBODSItem.ColorFlag | the whole list: Color1, Color2, Color3 |  |
| `BoneModifier.Data_Axis` | BoneModifierAxis | the whole list: X, Y, Z |  |
| `CameraPath.Zoom` | CameraPath.Flags | IgnoreOrder |  |
| - | CastSource | Instant, Left, Right |  |
| `Cell.Grid_Flags`, `Worldspace.TopCell_Grid_Flags`, `Worldspace_SubCells_Items_Items.Grid_Flags` | CellGrid.Flag | HideQuad1 (now Quad1), HideQuad2 (now Quad2), HideQuad3 (now Quad3), HideQuad4 (now Quad4), NoCollisionQuad1, NoCollisionQuad2, NoCollisionQuad3, NoCollisionQuad4 |  |
| `ColorRecord.MajorFlags` | ColorRecord.MajorFlag |  | NonPlayable: 4 -> 2 |
| - | Condition.Function | AreVehiclesUnlocked (now Function966), GetGameplayOptionCurrentValue (now Function961) |  |
| `Scene_Conditions.Data_RunOnType`, `Hazard_Conditions.Data_RunOnType`, `Faction_Conditions.Data_RunOnType` and 364 more | Condition.RunOnType |  | CommandTarget: 9 -> 8, EventCameraRef: 10 -> 9, MyKiller: 11 -> 10 |
| `Container.MajorFlags` | Container.MajorFlag |  | NavMeshIgnoreErosion: 536870912 -> 268435456 |
| - | CrimeType | Attack, EscapeJail, Murder, None, Pickpocket, Piracy, Steal, Trespass |  |
| - | CriticalStage | the whole list: DisintegrateEnd, DisintegrateStart, FreezeEnd, FreezeStart, GooEnd, GooStart, None |  |
| - | DamageCauseType | Decapitation, Drowning, Falling, None, ObjectImpact, Other, Poison, ShipDestroyed, Trap, VehicleImpact |  |
| `Key_Destructible_Stages.DSTDDataTypeState`, `Npc_Destructible_Stages.DSTDDataTypeState`, `Book_Destructible_Stages.DSTDDataTypeState` and 108 more | DestructionStage.DSTDDataType | the whole list: Break0 |  |
| `DialogResponses.Flags_Flags`, `DialogTopic_Responses.Flags_Flags`, `Quest_DialogTopics_Responses.Flags_Flags` | DialogResponses.Flag | the whole list: AudioOutputOverride, CanMoveWhileGreeting, DoNotGrayOut, EndRunningScene, HasCapture, NeedsReview, NoLipFile, PlayerAddress, Random, RandomEnd, RequiresPlayerActivation, SayOnce, StartSceneOnEnd |  |
| `Door.MajorFlags` | Door.MajorFlag | HasDistantLOD (now DoNotOpenInCombatSearch) |  |
| `Quest_Aliases.FindMatchingRefNearAlias_Type`, `Quest_Aliases_Collection.ReferenceAlias_FindMatchingRefNearAlias_Type` | FindMatchingRefNearAlias.TypeEnum | LinkedExteriorCell, LinkedInteriorCell, SameModule |  |
| `Terminal.MarkerFlags`, `Furniture.MarkerFlags` | FurnitureMarkerFlags | AllowClothSim, DisablePhysics |  |
| `Key.MajorFlags` | Key.MajorFlag |  | NonPlayable: 4 -> 2 |
| `Keyword.MajorFlags` | Keyword.MajorFlag |  | Restricted: 524288 -> 32768 |
| `PlacedNpc.LevelModifier`, `PlacedObject.LevelModifier`, `Quest_Aliases.CreateReferenceToObject_Level` and 1 more | Level | None |  |
| `LeveledBaseForm.MajorFlags` | LeveledBaseForm.MajorFlag | the whole list: CalculateAll |  |
| `Light.Flags` | Light.Flag |  | DisableDistanceAttenuation: 128 -> 64, DisableSpecular: 64 -> 32, ExternallyControlled: 8192 -> 4096, FocusSpotlightBeam: 1024 -> 512, IsDirectSpotlight: 256 -> 128, OffByDefault: 32 -> 16, UsePbrValue: 512 -> 256 |
| `LightingTemplate.DATADataTypeState` | LightingTemplate.DATADataType | the whole list: Break0 |  |
| `MagicEffect.Archetype_Type` | MagicEffectArchetype.TypeEnum | CapacityValueModifier, DropResources, TrackDamage |  |
| `MagicEffect_Sounds.Type` | MagicEffectSound.SoundType | CastLoop, DrawSheathe, Ready |  |
| `NavigationMeshInfoMap_MapInfos.CellBorderSides` | NavigationMapInfo.CellBorderSide | the whole list: East, North, South, West |  |
| - | Note.Types | Sound |  |
| `Key.ObjectPaletteDefaults_Flags`, `Npc.ObjectPaletteDefaults_Flags`, `Door.ObjectPaletteDefaults_Flags` and 125 more | ObjectPaletteDefaults.Flag | Unknown16 |  |
| `Package_ProcedureTree.Root_Flags` | PackageRoot.Flag | RunUntilAllChildrenComplete |  |
| `HeadPart_Parts.PartType` | Part.PartTypeEnum | the whole list: ChargenMorph, RaceMorph, Tri |  |
| `PlacedObject.Primitive_Type` | PlacedPrimitive.TypeEnum | Cylinder |  |
| `Npc.Pronoun` | Pronoun | Unselected (now Unspecified) |  |
| `Quest_Stages.Flags` | QuestStage.Flag | ReadyToDisplayOnUi, StartQuestTimer |  |
| `Region.MajorFlags` | Region.MajorFlag | the whole list: BorderRegion |  |
| `Region.Map_DataType`, `Region.Sounds_DataType`, `Region.Weather_DataType` | RegionData.RegionDataType | Map |  |
| `Relationship.Flags` | Relationship.Flag | the whole list: Secret |  |
| `Relationship.Rank` | Relationship.RankType | the whole list: Acquaintance, Ally, Archnemesis, Confidant, Enemy, Foe, Friend, Lover, Rival |  |
| `Resource.Rarity` | Resource.RarityEnum | Everywhere (now UniqueToH20) |  |
| `Scene.VNAMDataTypeState`, `Quest_Scenes.VNAMDataTypeState` | Scene.VNAMDataType | the whole list: Break0 |  |
| `Scene_Actors.BehaviorFlags`, `Quest_Scenes_Actors.BehaviorFlags` | SceneActor.BehaviorFlag | ReactionRadiusEnd, ReactionRadiusPause |  |
| `Scene_Actors.Flags`, `Quest_Scenes_Actors.Flags` | SceneActor.Flag | CanBeRemoved, NoPlayerDialogue, TimelineCameras, TimelineHeadtracking | NoCommandState: 16 -> 8, RunOnlyScenePackages: 8 -> 4 |
| `Scene_Phases.Flags`, `Quest_Scenes_Phases.Flags` | ScenePhase.Flag | FxActionsDoAllOnce |  |
| `Race.Size`, `Npc.ONA2_Size` | Size | None |  |
| `Race_Subgraphs.Role` | Subgraph.SubgraphRole | FurnitureGeneration, LinkingOnly (now Idle), MTGeneration, WeaponGeneration |  |
| - | WardState | the whole list: Absorb, Break, None |  |
| `Water.Flags` | Water.Flag | BlendNormals, EnableFlowmap |  |

## Skyrim

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| Location | EnableParentReference | Grid |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `DialogView.TNAMs`, `DialogView_TNAMs.Value` | DialogView | TNAMs | list of raw bytes | list of FormLink |
| `EncounterZone.Rank` | EncounterZone | Rank | UInt8 | Int8 |
| `NavigationMesh.ONAM`, `Cell_NavigationMeshes.ONAM`, `Worldspace_TopCell_NavigationMeshes.ONAM` and 1 more | NavigationMesh | ONAM | raw bytes | List |
| `NavigationMeshInfoMap.NVSI` | NavigationMeshInfoMap | NVSI | raw bytes | List |
| `Package_Data.Data` | PackageDataBool | Data | Bool | UInt8 |
| `Package_Data.TPIC` | PackageDataTopic | TPIC | raw bytes | FormLink |
| `Package.OnEnd_QNAM`, `Package.OnBegin_QNAM`, `Package.OnChange_QNAM` | PackageEvent | QNAM | raw bytes | FormLink |
| `PlacedObject.Primitive_Color` | PlacedPrimitive | Color | Color | P3Float |
| `Npc.PlayerSkills_Health` | PlayerSkills | Health | UInt16 | Int16 |
| `Npc.PlayerSkills_Magicka` | PlayerSkills | Magicka | UInt16 | Int16 |
| `Npc.PlayerSkills_Stamina` | PlayerSkills | Stamina | UInt16 | Int16 |
| `Quest_Stages_LogEntries.QNAM` | QuestLogEntry | QNAM | raw bytes | FormLink |
| `Scene.Unused_QNAM`, `Scene.Unused2_QNAM`, `Scene_Phases.Unused_QNAM` and 2 more | ScenePhaseUnusedData | QNAM | raw bytes | FormLink |
| `Scene.Unused_SCRO`, `Scene.Unused2_SCRO`, `Scene_Phases.Unused_SCRO` and 2 more | ScenePhaseUnusedData | SCRO | raw bytes | FormLink |
| `SoundDescriptor.String` | SoundDescriptor | String | String | UInt32 |

### Same name, the number on another scale

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `MovementType.RotateInPlaceRun` | MovementType | RotateInPlaceRun | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RotateInPlaceWalk` | MovementType | RotateInPlaceWalk | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RotateWhileMovingRun` | MovementType | RotateWhileMovingRun | in radians, as stored | in degrees (stored in radians) |
| `ReverbParameters.DensityPercent` | ReverbParameters | DensityPercent | a part of 1: the stored byte over 255 | the stored number |
| `ReverbParameters.DiffusionPercent` | ReverbParameters | DiffusionPercent | a part of 1: the stored byte over 255 | the stored number |
| `SoundOutputModel.Data_ReverbSendPercent` | SoundOutputData | ReverbSendPercent | a part of 1: the stored byte over 255 | the stored number |
| `Weather.TransDelta` | Weather | TransDelta | the stored number times 4 | the stored number times 0.25 over 255 |
| `Weather.WindDirection` | Weather | WindDirection | the stored number over 360 | the stored number times 360 over 255 |
| `Weather.WindDirectionRange` | Weather | WindDirectionRange | the stored number over 180 | the stored number times 180 over 255 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `DualCastData.InheritScale` | DualCastData.InheritScaleType |  | Explosion: 2 -> 4, HitEffectArt: 0 -> 1, Projectile: 1 -> 2 |
| - | FurnitureEntryType |  | Behind: 2 -> 131072, Front: 1 -> 65536, Left: 8 -> 524288, Right: 4 -> 262144 |
| `PlacedObject.Lock_Flags` | LockData.Flag |  | LeveledLock: 1 -> 4 |
| `Package_Data.Target_Type`, `Package_Data.Location_Target_Type`, `Faction.VendorLocation_Target_Type` | TargetObjectType | AllCombatWearable, Creatures, Npcs | Alchemy: 17 -> 14, AllWearable: 20 -> 17, Ammo: 13 -> 12, AnyActorEffects: 24 -> 21, AnyActors: 28 -> 25, AnyWeapons: 12 -> 11, Clothing: 4 -> 16, Containers: 5 -> 4, Doors: 6 -> 5, Flora: 10 -> 9, Food: 18 -> 15, Furniture: 11 -> 10, Ingredients: 7 -> 6, Keys: 16 -> 13, Lights: 8 -> 7, MeleeWeapons: 22 -> 19, Misc: 9 -> 8, NoWeapons: 23 -> 18, RangedWeapons: 21 -> 20, SelfActorEffects: 27 -> 24, TargetActorEffects: 25 -> 22, TouchActorEffects: 26 -> 23 |
| `Weather_Sounds.Type` | WeatherSound.TypeEnum |  | Default: 1 -> 0, Precipitation: 2 -> 1, Thunder: 8 -> 3, Wind: 4 -> 2 |

## Fallout 4

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| Location | EnableParentReference | Grid |
| PlacedObject | PlacedObject | PowerGridConnections |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `EncounterZone.Rank` | EncounterZone | Rank | UInt8 | Int8 |
| `GodRays.AirColor` | GodRays | AirColor | Color | P3Float |
| `GodRays.BackColor` | GodRays | BackColor | Color | P3Float |
| `GodRays.ForwardColor` | GodRays | ForwardColor | Color | P3Float |
| `LensFlare_Sprites.Data_Tint` | LensFlareSpriteData | Tint | Color | P3Float |
| `Npc.NoSlowApproach` | Npc | NoSlowApproach | Bool | UInt8 |
| `Npc.TextureLighting` | Npc | TextureLighting | Color | Object |
| `NpcModification_Properties.Value`, `ArmorModification_Properties.Value`, `ObjectModification_Properties.Value` and 6 more | ObjectModIntProperty | Value | UInt32 | Int32 |
| `NpcModification_Properties.Value2`, `ArmorModification_Properties.Value2`, `ObjectModification_Properties.Value2` and 6 more | ObjectModIntProperty | Value2 | UInt32 | Int32 |
| `PlacedObject.Primitive_Color` | PlacedPrimitive | Color | Color | P3Float |
| `ReferenceGroup.PNAM` | ReferenceGroup | PNAM | raw bytes | FormLink |
| `Scene_Actors.ID`, `Quest_Scenes_Actors.ID` | SceneActor | ID | UInt32 | Int32 |
| `Worldspace.DefaultLevelData_NorthwestCellCoords` | WorldDefaultLevelData | NorthwestCellCoords | P2UInt8 | P2Int16 |

### Same name, the number on another scale

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `BodyPartData_Parts.ExplosionChance` | BodyPart | ExplosionChance | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.GoreEffectsLocalRotateX` | BodyPart | GoreEffectsLocalRotateX | in radians, as stored | in degrees (stored in radians) |
| `BodyPartData_Parts.GoreEffectsLocalRotateY` | BodyPart | GoreEffectsLocalRotateY | in radians, as stored | in degrees (stored in radians) |
| `BodyPartData_Parts.HealthPercent` | BodyPart | HealthPercent | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.NonLethalDismembermentChance` | BodyPart | NonLethalDismembermentChance | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.ToHitChance` | BodyPart | ToHitChance | a part of 1: the stored number over 100 | the stored number |
| `Terminal_MarkerParameters.RotationZ`, `Furniture_MarkerParameters.RotationZ` | FurnitureMarkerParameters | RotationZ | in radians, as stored | in degrees (stored in radians) |
| `LeveledItem_Entries.Data_ChanceNone` | LeveledItemEntryData | ChanceNone | a part of 1: the stored number over 100 | the stored number |
| `LeveledNpc_Entries.Data_ChanceNone` | LeveledNpcEntryData | ChanceNone | a part of 1: the stored number over 100 | the stored number |
| `Race_MovementDataOverrides.MovementData_Yaw_Run`, `Race_MovementDataOverrides.MovementData_Roll_Run`, `Race_MovementDataOverrides.MovementData_Pitch_Run` | MovementRotationData | Run | in radians, as stored | in degrees (stored in radians) |
| `Race_MovementDataOverrides.MovementData_Yaw_Walk`, `Race_MovementDataOverrides.MovementData_Roll_Walk`, `Race_MovementDataOverrides.MovementData_Pitch_Walk` | MovementRotationData | Walk | in radians, as stored | in degrees (stored in radians) |
| `MovementType.PitchRun` | MovementType | PitchRun | in radians, as stored | in degrees (stored in radians) |
| `MovementType.PitchSprint` | MovementType | PitchSprint | in radians, as stored | in degrees (stored in radians) |
| `MovementType.PitchStanding` | MovementType | PitchStanding | in radians, as stored | in degrees (stored in radians) |
| `MovementType.PitchWalk` | MovementType | PitchWalk | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RollRun` | MovementType | RollRun | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RollSprint` | MovementType | RollSprint | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RollStanding` | MovementType | RollStanding | in radians, as stored | in degrees (stored in radians) |
| `MovementType.RollWalk` | MovementType | RollWalk | in radians, as stored | in degrees (stored in radians) |
| `MovementType.YawRun` | MovementType | YawRun | in radians, as stored | in degrees (stored in radians) |
| `MovementType.YawSprint` | MovementType | YawSprint | in radians, as stored | in degrees (stored in radians) |
| `MovementType.YawStanding` | MovementType | YawStanding | in radians, as stored | in degrees (stored in radians) |
| `MovementType.YawWalk` | MovementType | YawWalk | in radians, as stored | in degrees (stored in radians) |
| `ReverbParameters.DensityPercent` | ReverbParameters | DensityPercent | a part of 1: the stored number over 100 | the stored number |
| `ReverbParameters.DiffusionPercent` | ReverbParameters | DiffusionPercent | a part of 1: the stored number over 100 | the stored number |
| `SoundOutputModel.Data_ReverbSendPercent` | SoundOutputData | ReverbSendPercent | a part of 1: the stored number over 100 | the stored number |
| `Weather.TransDelta` | Weather | TransDelta | the stored number times 4 | the stored number times 0.25 over 255 |
| `Weather.WindDirection` | Weather | WindDirection | the stored number over 360 | the stored number times 360 over 255 |
| `Weather.WindDirectionRange` | Weather | WindDirectionRange | the stored number over 180 | the stored number times 180 over 255 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `NpcModification.MajorFlags`, `ArmorModification.MajorFlags`, `ObjectModification.MajorFlags` and 2 more | AObjectModification.MajorFlag |  | LegendaryMod: 8 -> 16, ModCollection: 64 -> 128 |
| `ColorRecord.MajorFlags` | ColorRecord.MajorFlag |  | NonPlayable: 2 -> 4 |
| `HeadPart.Flags` | HeadPart.Flag |  | UsesBodyTexture: 64 -> 32 |
| `Keyword.MajorFlags` | Keyword.MajorFlag |  | Restricted: 524288 -> 32768 |
| `PlacedObject.Lock_Flags` | LockData.Flag |  | LeveledLock: 1 -> 4 |
| `MiscItem.MajorFlags` | MiscItem.MajorFlag |  | CalcFromComponents: 11 -> 2048, PackInUseOnly: 13 -> 8192 |
| `MovementType.SPEDDataTypeState` | MovementType.SPEDDataType | Break2 |  |
| `Weather_Sounds.Type` | WeatherSound.TypeEnum |  | Default: 1 -> 0, Precipitation: 2 -> 1, Thunder: 8 -> 3, Wind: 4 -> 2 |

## New Vegas

### Renamed

| As a query names it | In | 1.0.7 | 1.1 | Kind of value, where it changed |
|---|---|---|---|---|
| `MagicEffect.Unused2` | MagicEffect | Unused2 | Unknown |  |

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| CameraPath, DialogResponses, DialogTopic, IdleAnimation, Ingestible, Ingredient and 8 more | Condition | ReferenceUnused |
| Creature | CreatureData | Unused |
| PlacedBeam, PlacedCreature, PlacedGrenade, PlacedMissile, PlacedNpc, PlacedObject | RagdollData | Unused |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `PlacedNpc.ActivateParents_ParentActivateOnly`, `PlacedBeam.ActivateParents_ParentActivateOnly`, `PlacedObject.ActivateParents_ParentActivateOnly` and 3 more | ActivateParents | ParentActivateOnly | Bool | UInt8 |
| `Creature.Data_Health` | CreatureData | Health | Int16 | Int32 |
| `Key.Destructible_Data_VATSTargetable`, `Npc.Destructible_Data_VATSTargetable`, `Book.Destructible_Data_VATSTargetable` and 18 more | DestructibleData | VATSTargetable | Bool | UInt8 |
| `MagicEffect.CounterEffects`, `MagicEffect_CounterEffects.Value` | MagicEffect | CounterEffects | list of FormLink | list of RecordType |
| `PlacedObject.Primitive_Color` | PlacedPrimitive | Color | Color | P3Float |
| `Quest_Objectives_Targets.CompassMarkerIgnoresLocks` | QuestObjectiveTarget | CompassMarkerIgnoresLocks | Bool | UInt8 |
| `Worldspace_ImpactSwapData.MaterialType` | WorldspaceImpactSwap | MaterialType | Enum | UInt32 |

### Same name, the number on another scale

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `BodyPartData_Parts.ExplosionChance` | BodyPart | ExplosionChance | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.HealthPercent` | BodyPart | HealthPercent | a part of 1: the stored byte over 255 | the stored number |
| `BodyPartData_Parts.ToHitChance` | BodyPart | ToHitChance | a part of 1: the stored number over 100 | the stored number |
| `CombatStyle.StandardManeuverDecisionDodgeChance` | CombatStyle | StandardManeuverDecisionDodgeChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardManeuverDecisionLeftRightChance` | CombatStyle | StandardManeuverDecisionLeftRightChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionAcrobaticDodgeChance` | CombatStyle | StandardMeleeDecisionAcrobaticDodgeChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionAttackChance` | CombatStyle | StandardMeleeDecisionAttackChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionBlockChance` | CombatStyle | StandardMeleeDecisionBlockChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionPowerAttackChance` | CombatStyle | StandardMeleeDecisionPowerAttackChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionRushingAttackChance` | CombatStyle | StandardMeleeDecisionRushingAttackChance | a part of 1: the stored byte over 255 | the stored number |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `Perk_Conditions.Flags`, `Quest_Conditions.Flags`, `Recipe_Conditions.Flags` and 14 more | Condition.Flag | UseAliases (now RunOnTarget) |  |
| `Package.Flags_Flags` | Package.UseItemAtFlag |  | SitDown: 4 -> 2 |
| `Weather_Sounds.Type` | WeatherSound.TypeEnum |  | Default: 1 -> 0, Precipitation: 2 -> 1, Thunder: 8 -> 3, Wind: 4 -> 2 |
| `Worldspace_ImpactSwapData.MaterialType` | Worldspace.WorldImpactMaterialType | the whole list: ConcBroken, ConcSolid, Dirt, Grass, MetalHollow, MetalSheet, MetalSolid, Sand, Water, Wood |  |

## Fallout 3

### Renamed

| As a query names it | In | 1.0.7 | 1.1 | Kind of value, where it changed |
|---|---|---|---|---|
| `MagicEffect.Unused2` | MagicEffect | Unused2 | Unknown |  |

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| CameraPath, DialogResponses, DialogTopic, IdleAnimation, Ingestible, Ingredient and 8 more | Condition | ReferenceUnused |
| Creature | CreatureData | Unused |
| PlacedBeam, PlacedCreature, PlacedGrenade, PlacedMissile, PlacedNpc, PlacedObject | RagdollData | Unused |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `PlacedNpc.ActivateParents_ParentActivateOnly`, `PlacedBeam.ActivateParents_ParentActivateOnly`, `PlacedObject.ActivateParents_ParentActivateOnly` and 3 more | ActivateParents | ParentActivateOnly | Bool | UInt8 |
| `Creature.Data_Health` | CreatureData | Health | Int16 | Int32 |
| `Key.Destructible_Data_VATSTargetable`, `Npc.Destructible_Data_VATSTargetable`, `Book.Destructible_Data_VATSTargetable` and 18 more | DestructibleData | VATSTargetable | Bool | UInt8 |
| `MagicEffect.CounterEffects`, `MagicEffect_CounterEffects.Value` | MagicEffect | CounterEffects | list of FormLink | list of RecordType |
| `PlacedObject.Primitive_Color` | PlacedPrimitive | Color | Color | P3Float |
| `Quest_Objectives_Targets.CompassMarkerIgnoresLocks` | QuestObjectiveTarget | CompassMarkerIgnoresLocks | Bool | UInt8 |
| `Worldspace_ImpactSwapData.MaterialType` | WorldspaceImpactSwap | MaterialType | Enum | UInt32 |

### Same name, the number on another scale

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `BodyPartData_Parts.ExplosionChance` | BodyPart | ExplosionChance | a part of 1: the stored number over 100 | the stored number |
| `BodyPartData_Parts.HealthPercent` | BodyPart | HealthPercent | a part of 1: the stored byte over 255 | the stored number |
| `BodyPartData_Parts.ToHitChance` | BodyPart | ToHitChance | a part of 1: the stored number over 100 | the stored number |
| `CombatStyle.StandardManeuverDecisionDodgeChance` | CombatStyle | StandardManeuverDecisionDodgeChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardManeuverDecisionLeftRightChance` | CombatStyle | StandardManeuverDecisionLeftRightChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionAcrobaticDodgeChance` | CombatStyle | StandardMeleeDecisionAcrobaticDodgeChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionAttackChance` | CombatStyle | StandardMeleeDecisionAttackChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionBlockChance` | CombatStyle | StandardMeleeDecisionBlockChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionPowerAttackChance` | CombatStyle | StandardMeleeDecisionPowerAttackChance | a part of 1: the stored byte over 255 | the stored number |
| `CombatStyle.StandardMeleeDecisionRushingAttackChance` | CombatStyle | StandardMeleeDecisionRushingAttackChance | a part of 1: the stored byte over 255 | the stored number |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `Perk_Conditions.Flags`, `Quest_Conditions.Flags`, `Recipe_Conditions.Flags` and 14 more | Condition.Flag | UseAliases (now RunOnTarget) |  |
| `Package.Flags_Flags` | Package.UseItemAtFlag |  | SitDown: 4 -> 2 |
| `Weather_Sounds.Type` | WeatherSound.TypeEnum |  | Default: 1 -> 0, Precipitation: 2 -> 1, Thunder: 8 -> 3, Wind: 4 -> 2 |
| `Worldspace_ImpactSwapData.MaterialType` | Worldspace.WorldImpactMaterialType | the whole list: ConcBroken, ConcSolid, Dirt, Grass, MetalHollow, MetalSheet, MetalSolid, Sand, Water, Wood |  |

## Oblivion

### Gone

| Record types | In | 1.0.7 |
|---|---|---|
| MagicEffect | MagicEffectData | Unused2 |

### Same name, another kind of value

| As a query names it | In | Field | 1.0.7 | 1.1 |
|---|---|---|---|---|
| `Container_Items.Count` | ContainerItem | Count | UInt32 | Int32 |
| `Spell_Effects.Data_MagicEffect`, `Potion_Effects.Data_MagicEffect`, `Ingredient_Effects.Data_MagicEffect` and 2 more | EffectData | MagicEffect | FormLink | RecordType |
| `PathGrid_InterCellConnections.PointID`, `Cell_PathGrid_InterCellConnections.PointID`, `Worldspace_TopCell_PathGrid_InterCellConnections.PointID` and 1 more | InterCellPoint | PointID | Int32 | Int16 |
| `MagicEffect.CounterEffects`, `MagicEffect_CounterEffects.Value` | MagicEffect | CounterEffects | list of FormLink | list of RecordType |
| `PlacedNpc.XPCIFluff` | PlacedNpc | XPCIFluff | raw bytes | FormLink |
| `PlacedObject.XPCIFluff` | PlacedObject | XPCIFluff | raw bytes | FormLink |
| `PathGrid_PointToReferenceMappings.Points`, `Cell_PathGrid_PointToReferenceMappings.Points`, `PathGrid_PointToReferenceMappings_Points.Value` and 5 more | PointToReferenceMapping | Points | list of Int16 | list of Int32 |
| `Spell_Effects.ScriptEffect_Data_VisualEffect`, `Potion_Effects.ScriptEffect_Data_VisualEffect`, `Ingredient_Effects.ScriptEffect_Data_VisualEffect` and 2 more | ScriptEffectData | VisualEffect | FormLink | RecordType |

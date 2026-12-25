# Names 1.1.2 loses against 1.1.1

Made by build/lost-names.py from the two versions' schema databases (Mutagen 0.55.0-rebuild.7 and 0.55.0-rebuild.10). A query that names a lost field
stops with an error; the names it offers are the nearest by spelling, often not the new one, so look here. A field of the same name
with another kind of value or scale, and a choice with another name or number, change an answer without an error.

Kinds of value: Enum is one name of a list, Flags a list of names, FormLink a link to a record, UInt8 to Int64 a whole number,
Float a number with decimals, P2Float and P3Float two or three of them, Bool yes or no (1 or 0), Percent a part of 1.

Some rows under "Gone" are parts whose object got another name, with the values still there under it (ArmorModel is now Model,
AdaptiveTriggerEffect is AdaptiveTriggerWfirWaimEntry, the navmesh info map's island data has new names).

## Same name, another meaning (all games)

Written by hand: nothing in an answer warns of these. In each the old reading was wrong.

| Game | Field | What is different |
|---|---|---|
| Starfield | `Scene.Flags` | `Interruptable`, `PreventPlayerExitDialogue`, `DisableDialogueCamera` and `NoFollowerIdleChatter` were one bit too high: other scenes answer |
| Starfield, Fallout 4 | `DialogResponses.SubtitlePriority` | Every name moved by one: Low 0, Normal 1, High 2 (Starfield), Force 3 |
| Starfield | `LockData.Flag` | `LeveledLock` is 4 (was 1, which is `Locked`) |
| Starfield | `Radius` of a package's or a vendor's location | 184 radii are stored as whole numbers: 1000, where a tiny decimal was read. `RadiusStoredAsInteger` says which |
| Starfield | `MeleeAimAssistModel` | `InnerConeAngleDegrees` and `OuterConeAngleDegrees` changed places |
| Starfield, Fallout 4 | `NavmeshCoverTriangleMap.Cover` | Holds the number that was `Triangle`; the old `Cover` is `TriangleEdge` |
| Skyrim, Fallout 4, Starfield | `Cell.MaxHeightData.HeightMap` | x and y changed places |
| Skyrim, Fallout 4 | `FootstepSet`, its five lists | Dealt out from the other end, each the other way round |
| Skyrim, Fallout 4 | `ImageSpaceAdapter.DepthOfFieldFlag` | `BlurRadiusBit0` and `BlurRadiusBit2` changed places |
| Skyrim | `FurnitureEntryType.Up` | 0x100000 (was 0x10) |
| Skyrim | `EffectShader.SceneGraphEmitDepthLimit` | Two bytes, not four: 0 where it was 1055195136 |
| Fallout 4 | `TerminalMenuItem.Types.DisplayImage` | 16 (was 9) |
| Fallout 4 (some in Starfield too) | Record header flags `NonOccluder`, `PackInUseOnly`, `AroundOrigin`, `HighResFirstPersonOnly` | Other bits |
| Fallout 3, New Vegas | `Package.ObjectType` | `WeaponsNone` 21, `WeaponsRanged` 23, `ActorsAny` 28; `RemainNearReferenceToGuard` is 0x4 |

## Starfield

### Renamed

| As a query names it | In | 1.1.1 | 1.1.2 | Kind of value, where it changed |
|---|---|---|---|---|
| `Light.FlickerPeriod` | Light | FlickerPeriod | FlickerFrequency |  |
| `Npc_ObjectTemplates.AddonIndex`, `Armor_ObjectTemplates.AddonIndex`, `Flora_ObjectTemplates.AddonIndex` and 2 more | ObjectTemplate | AddonIndex | ParentTemplateIndex |  |
| `PlacedNpc.IsActivationPoint` | PlacedNpc | IsActivationPoint | IsAttachPoint |  |
| `PlacedObject.IsActivationPoint` | PlacedObject | IsActivationPoint | IsAttachPoint |  |

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| Location | LocationCellEnablePoint | Actor, Ref |
| NavigationMeshInfoMap | NavigationMapInfo | MergedTo, PreferredMerges |
| Activator, Cell, Door, GenericBaseForm, NavigationMesh, Static and 1 more | NavmeshCoverTriangleMap | Cover, Triangle |
| Activator, Cell, Door, GenericBaseForm, NavigationMesh, Static and 1 more | NavmeshGeometry | GridMaxDistance |
| Package | PackageBranch | FlagsOverrideUnused |
| Quest | Quest | UnusedConditions |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `Package_Data.Data` | PackageDataInt | Data | UInt32 | Int32 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `DialogResponses.SubtitlePriority`, `DialogTopic_Responses.SubtitlePriority`, `Quest_DialogTopics_Responses.SubtitlePriority` | DialogResponses.SubtitlePriorityLevel |  | Force: 4 -> 3, High: 3 -> 2, Low: 1 -> 0, Normal: 2 -> 1 |
| `Terminal.MarkerFlags`, `Furniture.MarkerFlags` | FurnitureMarkerFlags | HasModel (now IsSitFurniture) |  |
| `PlacedObject.Lock_Flags`, `TerminalMenu_MenuItems.Lock_Flags` | LockData.Flag |  | LeveledLock: 1 -> 4 |
| `Door_NavmeshGeometry_Triangles.Flags`, `Static_NavmeshGeometry_Triangles.Flags`, `Activator_NavmeshGeometry_Triangles.Flags` and 5 more | NavmeshTriangle.Flag | Preferred (now Unknown6) |  |
| `Package.Flags`, `Package_ProcedureTree.FlagsOverride_SetFlags`, `Package_ProcedureTree.FlagsOverride_ClearFlags` and 2 more | Package.Flag | WearSleepOutfit (now WeaponDrawnReady) |  |
| `Scene.Flags`, `Quest_Scenes.Flags` | Scene.Flag | RepeatConditionsWhileTrue, StopOnQuestEnd (now StopQuestOnEnd) | DisableDialogueCamera: 2048 -> 1024, Interruptable: 16 -> 8, NoFollowerIdleChatter: 4096 -> 2048, PreventPlayerExitDialogue: 64 -> 32 |
| `Transform.MajorFlags` | Transform.MajorFlag |  | AroundOrigin: 32768 -> 65536 |
| `Weapon.MajorFlags` | Weapon.MajorFlag |  | HighResFirstPersonOnly: 536870912 -> 1073741824 |

## Skyrim

### Renamed

| As a query names it | In | 1.1.1 | 1.1.2 | Kind of value, where it changed |
|---|---|---|---|---|
| `DialogResponses.DATA`, `DialogTopic_Responses.DATA` | DialogResponses | DATA | OlderFlags | raw bytes is now CustomLogic |
| `ImageSpace.ENAM` | ImageSpace | ENAM | OlderForm | raw bytes is now CustomLogic |
| `Light.FlickerPeriod` | Light | FlickerPeriod | FlickerFrequency |  |
| `SoundDescriptor.String` | SoundDescriptor | String | Unknown |  |
| `SoundOutputModel.FNAM` | SoundOutputModel | FNAM | OlderData | raw bytes is now CustomLogic |
| `SoundOutputModel.SNAM` | SoundOutputModel | SNAM | OlderOutputChannels | raw bytes is now CustomLogic |
| `Water.OpenSound` | Water | OpenSound | Sound |  |
| `Weapon.Unused` | Weapon | Unused | EmbeddedWeaponNode |  |

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| PlacedObject | Bounding | RotationQ1, RotationQ2, RotationQ3, RotationQ4 |
| Cell, Worldspace | CellWaterVelocity | Offset |
| Location | EnableParentReference | Actor, Ref |
| FootstepSet | FootstepSet | RunForwardAlternateFootsteps, WalkForwardAlternateFootsteps, WalkForwardAlternateFootsteps2 |
| NavigationMeshInfoMap | NavigationMapInfo | MergedTo, PreferredMerges, PreferredMergesFlag |
| Cell, NavigationMesh, Worldspace | NavigationMeshData | MaxDistanceX, MaxDistanceY |
| Package | PackageBranch | FlagsOverrideUnused |
| Water | Water | UnusedNoisemaps |
| PlacedObject | WaterVelocity | Offset |
| Weather | Weather | ANAM, BNAM, CNAM, DNAM, ONAM |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `Cell.LNAM`, `Worldspace.TopCell_LNAM`, `Worldspace_SubCells_Items_Items.LNAM` | Cell | LNAM | raw bytes | Enum |
| `EffectShader.SceneGraphEmitDepthLimit` | EffectShader | SceneGraphEmitDepthLimit | UInt32 | UInt16 |
| `Landscape.VertexNormals`, `Cell.Landscape_VertexNormals`, `Landscape_VertexNormals.Value` and 5 more | Landscape | VertexNormals | list of P3UInt8 | list of P3Int8 |
| `Landscape_Layers.Header_LayerNumber`, `Cell_Landscape_Layers.Header_LayerNumber`, `Worldspace_TopCell_Landscape_Layers.Header_LayerNumber` and 1 more | LayerHeader | LayerNumber | UInt16 | Int16 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `IdleAnimation.Flags` | IdleAnimation.Flag | Parent (now Loose) |  |
| `ImageSpaceAdapter.DepthOfFieldFlags` | ImageSpaceAdapter.DepthOfFieldFlag |  | BlurRadiusBit0: 8192 -> 2048, BlurRadiusBit2: 2048 -> 8192 |
| `Landscape.Flags`, `Cell.Landscape_Flags`, `Worldspace.TopCell_Landscape_Flags` and 1 more | Landscape.Flag | MPCD (now Unknown10) |  |
| `Npc.Configuration_Flags` | NpcConfiguration.Flag | UseTemplate (now HasOwnSounds) |  |
| `PlacedObject.Primitive_Type` | PlacedPrimitive.TypeEnum | PortalBox (now Plane) |  |
| `Weather.Flags` | Weather.Flag | SkyStaticsAlwaysVisible (now AuroraAlwaysVisible) |  |

## Fallout 4

### Renamed

| As a query names it | In | 1.1.1 | 1.1.2 | Kind of value, where it changed |
|---|---|---|---|---|
| `Cell.PhysicsReferences`, `Cell_PhysicsReferences.Value`, `Worldspace.TopCell_PhysicsReferences` and 3 more | Cell | PhysicsReferences | PreVisReferences |  |
| `DialogResponses.INTV`, `DialogTopic_Responses.INTV`, `Quest_DialogTopics_Responses.INTV` | DialogResponses | INTV | StartScenePhaseIndex | raw bytes is now UInt32 |
| `Light.FlickerPeriod` | Light | FlickerPeriod | FlickerFrequency |  |
| `PlacedObject.IsActivationPoint` | PlacedObject | IsActivationPoint | IsAttachPoint |  |
| `Water.OpenSound` | Water | OpenSound | Sound |  |

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| PlacedObject | Bounding | RotationQ1, RotationQ2, RotationQ3, RotationQ4 |
| Cell, Worldspace | CellWaterVelocity | Offset |
| Location | EnableParentReference | Actor, Ref |
| NavigationMeshInfoMap | NavigationMapInfo | MergedTo, PreferredMerges |
| Activator, Cell, Furniture, NavigationMesh, Static, Worldspace | NavmeshCoverTriangleMap | Cover, Triangle |
| Activator, Cell, Furniture, NavigationMesh, Static, Worldspace | NavmeshGeometry | GridMaxDistance |
| Armor, Furniture, Npc, Weapon | ObjectTemplate | AddonIndex |
| Package | PackageBranch | FlagsOverrideUnused |
| PlacedObject | PlacedObject | LocationRefType |
| Quest | Quest | UnusedConditions |
| PlacedObject | WaterVelocity | Offset |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `NpcModification.Priority`, `ArmorModification.Priority`, `ObjectModification.Priority` and 2 more | AObjectModification | Priority | UInt8 | Int8 |
| `Landscape.VertexNormals`, `Cell.Landscape_VertexNormals`, `Landscape_VertexNormals.Value` and 5 more | Landscape | VertexNormals | list of P3UInt8 | list of P3Int8 |
| `Landscape_Layers.Header_LayerNumber`, `Cell_Landscape_Layers.Header_LayerNumber`, `Worldspace_TopCell_Landscape_Layers.Header_LayerNumber` and 1 more | LayerHeader | LayerNumber | UInt16 | Int16 |
| `Static.NavmeshGeometry_GridArrays`, `Activator.NavmeshGeometry_GridArrays`, `Furniture.NavmeshGeometry_GridArrays` and 4 more | NavmeshGeometry | GridArrays | Object | List |
| `Package_Data.Data` | PackageDataInt | Data | UInt32 | Int32 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `Activator.MajorFlags` | Activator.MajorFlag |  | NonOccluder: 4 -> 16, PackInUseOnly: 4096 -> 8192 |
| `DialogResponses.SubtitlePriority`, `DialogTopic_Responses.SubtitlePriority`, `Quest_DialogTopics_Responses.SubtitlePriority` | DialogResponses.SubtitlePriorityLevel |  | Force: 4 -> 3, Low: 1 -> 0, Normal: 2 -> 1 |
| `DialogTopic.Subtype`, `Quest_DialogTopics.Subtype` | DialogTopic.SubtypeEnum | Custom17 (now Scene) |  |
| `Furniture.Flags` | Furniture.Flag | HasModel (now IsSitFurniture) |  |
| `IdleAnimation.Flags` | IdleAnimation.Flag | Parent (now Loose) |  |
| `ImageSpaceAdapter.DepthOfFieldFlags` | ImageSpaceAdapter.DepthOfFieldFlag |  | BlurRadiusBit0: 32 -> 8, BlurRadiusBit2: 8 -> 32 |
| `Static_NavmeshGeometry_Triangles.Flags`, `Activator_NavmeshGeometry_Triangles.Flags`, `Furniture_NavmeshGeometry_Triangles.Flags` and 4 more | NavmeshTriangle.Flag | Preferred (now Unknown6) |  |
| `PlacedObject.MapMarker_Type` | PlacedObjectMapMarker.Types | MechanistLairRaidersettlementVassalsettlementPotentialVassalsettlement (now MechanistLair) |  |
| `Scene.Flags`, `Quest_Scenes.Flags` | Scene.Flag | StopOnQuestEnd (now StopQuestOnEnd) |  |
| `StaticCollection.MajorFlags` | StaticCollection.MajorFlag |  | NonOccluder: 4 -> 16 |
| `Terminal.Flags` | Terminal.Flag | HasModel (now IsSitFurniture) |  |
| `Terminal_MenuItems.Type` | TerminalMenuItem.Types |  | DisplayImage: 9 -> 16 |
| `Transform.MajorFlags` | Transform.MajorFlag |  | AroundOrigin: 32768 -> 65536 |
| `Weapon.MajorFlags` | Weapon.MajorFlag |  | HighResFirstPersonOnly: 536870912 -> 1073741824 |
| `Weather.Flags` | Weather.Flag | SkyStaticsAlwaysVisible (now AuroraAlwaysVisible) |  |

## New Vegas

### Renamed

| As a query names it | In | 1.1.1 | 1.1.2 | Kind of value, where it changed |
|---|---|---|---|---|
| `Weapon.SoundMod1Shoot2D` | Weapon | SoundMod1Shoot2D | SoundSilencedShoot2D |  |
| `Weapon.SoundMod1Shoot3D` | Weapon | SoundMod1Shoot3D | SoundSilencedShoot3D |  |

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| PlacedObject | Bounding | RotationQ1, RotationQ2, RotationQ3, RotationQ4 |
| Cell, NavigationMesh, Worldspace | NavmeshGrid | MaxDistanceX, MaxDistanceY |
| DialogResponses, DialogTopic, Package, Perk, PlacedBeam, PlacedCreature and 7 more | ScriptMetaSummary | VariableCount |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `Furniture.MarkerFlags` | Furniture | MarkerFlags | raw bytes | Enum |
| `Landscape.VertexNormals`, `Cell.Landscape_VertexNormals`, `Landscape_VertexNormals.Value` and 5 more | Landscape | VertexNormals | list of P3UInt8 | list of P3Int8 |
| `Landscape_Layers.Header_LayerNumber`, `Cell_Landscape_Layers.Header_LayerNumber`, `Worldspace_TopCell_Landscape_Layers.Header_LayerNumber` and 1 more | LayerHeader | LayerNumber | UInt16 | Int16 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `Perk_Effects.EntryPoint` | APerkEntryPointEffect.EntryType | ModifyAimingMoveSpeed (now ModifySpreadWhileMoving), Reserved (now ModifyHeavyWeaponWeight) |  |
| `Package.Flags_Flags` | Package.GuardFlag |  | RemainNearReferenceToGuard: 8 -> 4 |
| `Package.Target_Target_ObjectType`, `Package.Target2_Target_ObjectType`, `Package.Location_Location_ObjectType` and 2 more | Package.ObjectType |  | ActorsAny: 29 -> 28, WeaponsNone: 23 -> 21, WeaponsRanged: 21 -> 23 |
| `PlacedObject.Primitive_PrimitiveType` | PlacedPrimitive.TypeEnum | PortalBox (now Plane) |  |
| `Quest.QuestData_Flags` | Quest.Flag | DefaultScriptProcessingDelay (now StartsEnabled) |  |

## Fallout 3

### Renamed

| As a query names it | In | 1.1.1 | 1.1.2 | Kind of value, where it changed |
|---|---|---|---|---|
| `Weapon.SoundMod1Shoot2D` | Weapon | SoundMod1Shoot2D | SoundSilencedShoot2D |  |
| `Weapon.SoundMod1Shoot3D` | Weapon | SoundMod1Shoot3D | SoundSilencedShoot3D |  |

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| PlacedObject | Bounding | RotationQ1, RotationQ2, RotationQ3, RotationQ4 |
| Cell, NavigationMesh, Worldspace | NavmeshGrid | MaxDistanceX, MaxDistanceY |
| DialogResponses, DialogTopic, Package, Perk, PlacedBeam, PlacedCreature and 7 more | ScriptMetaSummary | VariableCount |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `Furniture.MarkerFlags` | Furniture | MarkerFlags | raw bytes | Enum |
| `Landscape.VertexNormals`, `Cell.Landscape_VertexNormals`, `Landscape_VertexNormals.Value` and 5 more | Landscape | VertexNormals | list of P3UInt8 | list of P3Int8 |
| `Landscape_Layers.Header_LayerNumber`, `Cell_Landscape_Layers.Header_LayerNumber`, `Worldspace_TopCell_Landscape_Layers.Header_LayerNumber` and 1 more | LayerHeader | LayerNumber | UInt16 | Int16 |

### Choices and flags

| As a query names it | List | Names gone (shown as a number, or under the new name) | Names moved to another number |
|---|---|---|---|
| `Perk_Effects.EntryPoint` | APerkEntryPointEffect.EntryType | ModifyAimingMoveSpeed (now ModifySpreadWhileMoving), Reserved (now ModifyHeavyWeaponWeight) |  |
| `Package.Flags_Flags` | Package.GuardFlag |  | RemainNearReferenceToGuard: 8 -> 4 |
| `Package.Target_Target_ObjectType`, `Package.Target2_Target_ObjectType`, `Package.Location_Location_ObjectType` and 2 more | Package.ObjectType |  | ActorsAny: 29 -> 28, WeaponsNone: 23 -> 21, WeaponsRanged: 21 -> 23 |
| `PlacedObject.Primitive_PrimitiveType` | PlacedPrimitive.TypeEnum | PortalBox (now Plane) |  |
| `Quest.QuestData_Flags` | Quest.Flag | DefaultScriptProcessingDelay (now StartsEnabled) |  |

## Oblivion

### Gone

| Record types | In | 1.1.1 |
|---|---|---|
| PlacedObject | PlacedObject | Unknown |
| Region | RegionObject | RadiusWrtPercent |
| DialogItem, DialogTopic, Quest, Script | ScriptMetaSummary | VariableCount |

### Same name, another kind of value

| As a query names it | In | Field | 1.1.1 | 1.1.2 |
|---|---|---|---|---|
| `Furniture.MarkerFlags` | Furniture | MarkerFlags | Int32 | UInt32 |
| `Landscape_Layers.Header_LayerNumber`, `Cell_Landscape_Layers.Header_LayerNumber`, `Worldspace_TopCell_Landscape_Layers.Header_LayerNumber` and 1 more | LayerHeader | LayerNumber | UInt16 | Int16 |
| `PlacedObject.SpeedTreeSeed` | PlacedObject | SpeedTreeSeed | UInt8 | UInt32 |
| `Region.Grasses_Grasses`, `Region_Grasses_Grasses.Value` | RegionGrasses | Grasses | list of FormLink | list of Object |

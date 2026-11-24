# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[semantic versioning](https://semver.org/).

## [0.1.0] - Unreleased

First extraction from a shipping game. Private; the API may still change before 1.0.

### Added
- `GameSettings` & Settings Pause Page (`Runtime/GameSettings.cs`, `PauseSubscreen.cs`, `SoundHub.cs`, `InputBindings.cs`, `Tests/Editor/GameSettingsTests.cs`): added `GameSettings` / `GameSettingsData` for atomic JSON persistence of `SoundHub` volume/mute levels and `InputBindings` snapshots (`Capture`, `Apply`, `Save`, `LoadAndApply`, `ResetToDefaults`); extended `PauseSubscreen` with `SettingsPage = 2` (default 3 pages); added `SoundHub.ToggleMute()` and `InputBindings.TryRebindFromNextKey()` with keyboard/gamepad capture and cancel-key handling; added EditMode tests in `GameSettingsTests` and `PauseSubscreenTests`.
- `SoundHub` area music & audio settings (`Runtime/SoundHub.cs`): added `MasterVolume`, `SfxVolume`, `MusicVolume`, `MusicDuck`, `Muted`, `EffectiveSfxVolume`, `EffectiveMusicVolume`, `ResetAudioSettings()`, looping area-music playback (`PlayMusic` with active-track deduplication, `StopMusic`, `StepMusic` fade stepping, `CurrentMusicId`, `MusicCount`, `ResetMusicCounts`), and procedural `AmbientLoop` fallback clip synthesis.
- `InputBindings` (`Runtime/InputBindings.cs`): `IInputSource` / `UnityInputSource`, `InputActionBinding`, `InputBindingSnapshot`, and `InputBindings` supporting keyboard remapping, standard gamepad buttons and analog axes with edge tracking, `GetMoveVector` with stick fallback, JSON serialization (`ToJson`/`LoadFromJson`), `TryCaptureNextKey`, and dynamic HUD key formatting (`FormatKey`, `GetLabel`, `GetCombinedLabel`, `GetMoveLabel`).
- `RoomDefBase.sideView`, `RoomDefBase.Ladder` (`'='`), `CameraRig` side-view pitch switching (`SideViewPitch = 90f`, `Snap`/`SlideTo(..., bool sideView)` with rotation easing), and `RoomFlood` side-view reachability (`FloodSideView` modeling `-Z` gravity, `=` ladders, and Spring Boots hopping).
- `WarpSong` (`Runtime/WarpSong.cs`): `ISongTrigger`, `SongTriggerUtility.TriggerNearby`, `WarpPoint`, and `WarpRegistry` (`RegisterFromWorlds`, `Discover`, `DiscoverInRoom`, `TryGetNextDiscovered`, `RestoreDiscovered`) for instrument triggers and warp-point discovery/cycling across worlds, plus EditMode tests (`WarpSongTests`).
- `PauseSubscreen`: open/close pause state with wrapping inventory and map pages. The game freezes time and draws the screen.
- `ConditionEvaluator` / `ConditionVocabulary`: boolean item-gating expressions (`sword | (seeds & boots)`, `gloves:2`, `!flippers`, `f.flag`, verbs).
- `Inventory` with a game-supplied `IItemCatalog`: integer item ids, caps, story flags, per-world counters, visited-room tracking (`VisitRoom`, `IsRoomVisited`, `VisitedCount`, `VisitedEntries`), `HasDungeonItem`, and `DungeonMapState` / `DungeonCellState` / `DungeonRoomMarkers` for map and compass grid overlays.
- `RoomGrid`, `TileSet`, `RoomDefBase`, `WorldDefBase`: character-grid rooms, doorway rules, world validation.
- `RoomFlood` and `IFloodRules`: reachability flood fill across rooms, doors, stairs and extra moves.
- `Door` with `IDoorHost`: locked, boss and shutter doors; the game supplies keys, sounds and models.
- `IRoomRequirement`, `PuzzleTriggerBase`, `IHookTarget`, `HookPostBase`, and `RoomPuzzle.AllRequirementsMet`: reusable room-shutter puzzle triggers (torches, eye switches) and grapple/hookshot anchor posts.
- `IPitWalker`, `PitLogic`, `PitZoneBase`, `ISwimmer`, `WaterLogic`, `WaterZoneBase`, `IDigTarget`, `DigSpotBase`, and `ToolObstacleBase` in `Hazards.cs`: reusable pit fall/respawn checks, swim/dive zones, persistent diggable ground tiles, and tool-cleared obstacles.
- `DamageKind`, `ILiftable`, `IBreakableObstacle`, `IDamageReceiver`, `BreakableObstacleBase`, and `ThrownObstacleBase` in `Breakable.cs`: reusable tile obstacle / lift-and-throw / tool-requirement state machine and physics flight trajectory.
- `LootContainerBase`, `ShopCounterBase`, `BarkSpeakerBase`, and `MilestoneAltarBase` in `Interaction.cs`: reusable persistent chests, currency-gated shop counters, cycling bark speakers, and threshold reward altars.
- `NpcDef`, `DialogueSession`, `IDialogueHost`: a small conditional dialogue graph with structured effects.
- `SaveFile`, `Persistent`, `IPersistenceHost`, `IPersistentRestorable`: atomic JSON save slot and "this object's change is saved" markers.
- `CameraRig` / `CameraRigSettings`: room-to-room camera slide with configurable pitch, FOV and distance.
- `SoundHub`: sound hooks with play counts, bank lookup and placeholder fallback.
- `AnimDriver`: name-based Animator driver.
- Editor inspectors for room (`RoomDefBaseEditor`) and world (`WorldDefBaseEditor`) assets with interactive world-grid visualization, `WorldValidationUtility` (`DoorwayMismatch`, `WorldValidationReport`, `LogLinkedWorlds`), and `Tools/Relic Engine/Validate Selected World`; EditMode tests for conditions, rooms, flood fill, dialogue, saves, and hazards.

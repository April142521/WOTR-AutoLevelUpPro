# AutoLevelUpPro (WOTR) — Project Handoff Document

> Use this file at the start of any fresh conversation (`@HANDOFF.md`) to immediately restore full project context, build/publish commands, and verified Owlcat WOTR v2.7.0x engine rules.

## 1. Project Identity & Locations
- **Game**: *Pathfinder: Wrath of the Righteous* (`v2.7.0x`, Base Game + DLC1–DLC6)
- **Mod**: `AutoLevelUpPro` (Unity Mod Manager `0.27.0+` / tested on `0.34.2` + Harmony)
- **Current Version**: `v1.1.3` (all 42 built-in builds audited for 0 non-container duplicate GUIDs; `build.ps1 -DataOnly` supported for offline JSON-only repackaging)
- **Workspace Source**: `d:\gemini\mods\pathfinder-wotr\AutoLevelUpPro\`
- **Release Archives**: `d:\gemini\mods\pathfinder-wotr\archives\AutoLevelUpPro_WOTR_<version>.zip`
- **Local Game Install**: `D:\Steam\steamapps\common\Pathfinder Second Adventure`
  - Managed DLLs: `...\Wrath_Data\Managed\Assembly-CSharp.dll` (+ `Owlcat.Runtime.Core.dll`, `0Harmony.dll`, `UnityModManager\UnityModManager.dll`, etc.)
  - Blueprints Archive: `...\blueprints.zip` (256.91 MB Zip64 — **MUST use `7z`**, NOT .NET `ZipFile`)
  - Localization: `...\Wrath_Data\StreamingAssets\Localization\enGB.json` & `zhCN.json`
  - Installed Mod Folder: `...\Mods\AutoLevelUpPro\`
- **Artwork**: `d:\gemini\media\autoleveluppro-pathfinder\` (`wotr_cover_1920x1080.jpg`, `wotr_banner_1300x372.jpg`)
- **Offline Reference Data**: `d:\gemini\refs\pathfinder-wotr\` (`cRPG_Bro_Companion_Builds.xlsx`, `cRPG_Bro_MC_Builds.xlsx`, `aaathl-guide\Wotr\Wotr-BD-Tm8\`, `Wotr-Buff.md`, `Wotr-Bug-Statistics.md`)
- **GitHub Repo**: `https://github.com/April142521/WOTR-AutoLevelUpPro` (account `April142521`)
- **GitHub Pages Web Builder**: `https://april142521.github.io/WOTR-AutoLevelUpPro/`
- **Nexus Mods Page**: `https://www.nexusmods.com/pathfinderwrathoftherighteous/mods/1328` (account `142521asd`, title: `AutoLevelUpPro - Auto Level-Up and Auto-Equip (DLC1-DLC6)`)

## 2. Build & Publish Toolchain Rules (CRITICAL)
1. **Compiler (`C# 5 ONLY`)**: `d:\gemini\mods\pathfinder-wotr\AutoLevelUpPro\build.ps1` compiles `src\*.cs` with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`.
   - **NO C# 6+ syntax**: NO `?.`, `$"..."`, `nameof`, `out var`, `is Type x`, expression-bodied members (`=>`), or tuples.
   - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File "d:\gemini\mods\pathfinder-wotr\AutoLevelUpPro\build.ps1"`
   - Automatically compiles `AutoLevelUpPro.dll`, installs to `D:\Steam\steamapps\common\Pathfinder Second Adventure\Mods\AutoLevelUpPro\` (preserving `Settings.json` & `Builds\imported_builds.json`), reads `Version` from `Info.json`, creates UMM-structured ZIP `d:\gemini\mods\pathfinder-wotr\archives\AutoLevelUpPro_WOTR_<version>.zip`, and verifies with `7z t`.
2. **NO `git.exe` installed**: Push commits to GitHub using **`gh api graphql`** `createCommitOnBranch` with UTF-8 no-BOM JSON payload files, and publish releases via `gh release create vX.Y.Z <zip> --repo April142521/WOTR-AutoLevelUpPro --notes-file <md>`.
3. **Windows PowerShell 5.1**: Do NOT use `&&` / `||`; use `;` and check `$LASTEXITCODE`. Put one-off Node/PS scripts in `.cjs` / `.ps1` files instead of double-quoted inline strings containing `$`.
4. **Workspace Rule (`d:\gemini\AGENTS.md`)**: NEVER write loose files or `.zip` archives into `d:\gemini` root.

## 3. Architecture Map
### C# Sources (`src/`)
- `Models.cs`: `ModSettings` (persisted `Settings.json` — background toggles, `SilentRespecSkipLevelUpUI`, `AntiSoftlockDeadlockBreaker`, `SelectedPcBuildId`, `SelectedCompanionBuildIds`, `SelectedPetBuildIds`, `DefaultPetPreset`, `ExcludedUnitGuids`, Auto-Equip toggles `EquipIncludeMainCharacter`/`EquipIncludeBench`/`EquipFillEmptyOnly`/`EquipAssumePartyBuffs`/`EquipSecondaryWeaponSet`), `BuildProfile`, `LevelStepPlan`, `BuildsDatabase`, bilingual `UiText`.
- `Main.cs`: UMM entry point, HiDPI-adaptive EN/ZH IMGUI (`Auto` / `中文` / `EN`) with Sections 1–8 (Automation & Safety, MC Mythic Presets, 14-Companion A/B Dual Presets, Default Pet Role, Custom Build Import/Export & Active Bindings, Party/Bench Roster + 1-Click Max/Batch Silent Respec/Single Equip/Export BD, PF1e Smart Auto-Equip + Undo + Diagnostics, Scrollable & Exportable Auto-Level Logs).
- `Patches.cs`: Harmony patches for ToyBox/Mod class anti-softlock deadlock breaker, Silent Respec Level-Up UI suppression (`SkipLevelUpUiUnitKey` + `LevelUpController` / `CharGenVM` guard), and XP/Mythic gain background sweep triggers.
- `BuildMatcher.cs`: Resolves Custom Imported Overrides (priority 0) > PC/Companion (A/B + Lich + Galfrey + Evil Arueshalae)/Pet/Class Fallback builds; language-independent `AssetGuid` matching via `Builds/en_feature_guids.json` + `Builds/zh_feature_guids.json`; safe `SafeTryGetBlueprint` (`BlueprintGuid.Parse`); 3-depth nested `BlueprintFeatureSelection` auto-peek (`FindMatchingContainerItem`); `ParametrizedFeature` (`@Param`) matching with EN/ZH aliases.
- `BuildImportExport.cs`: In-game 1-click unit progression exporter (`UnitProgressionData.ClassesOrder`, `Classes`, `Selections` class-level->char-level mapping, `Features` `FeatureParam` matching, `Stats`, `Spellbooks`), `ALUP1:` GZip+URL-safe Base64 share code encoder/decoder (byte-compatible with `docs/index.html` `CompressionStream`), EN/ZH plain-text parser (archetype-only shorthand auto-resolving parent class, PF1e comma-suffix spell rejoining, `Feat(Param)` normalization), Dry-Run validator with Levenshtein fuzzy suggestions, and `ImportedBuildsManager` (`Builds/imported_builds.json`).
- `LevelUpEngine.cs`: Dual-track Lv.1–20 + MR 1–10 auto-leveler, campaign-paced Normal/Mythic interleaving (`MythicUnlockCharLevel = {0,6,11,12,12,14,16,17,18,19,20}` shared by both 1-click and background `OnUpdate`), 60s per-unit background fail cooldown, Silent Respec (single + batch skip-MC), Lv.0->20 Animal Companion leveling, Spellbook selection, Broken Trickster `Undetectable` raw-alignment workaround, and direct HUD level-up arrow refresh.
- `AutoEquipEngine.cs`: PF1e Smart Auto-Equip Engine with connected-component **Hungarian (`Kuhn-Munkres`)** maximum-weight global assignment, **Active Heroes -> Active Pets -> Bench Heroes -> Bench Pets** priority, separate `EquippedMaxByStatDesc` vs `BuffFloorByStatDesc` `ModifierDescriptor` non-stacking marginal gain, Ring1/Ring2 duplicate-blueprint guard, ASF > 0 hard gate, Unarmored Defense vs Armor Focus + Mithral rule, Weapon Focus/Training/Finesse/TWF/Double-Weapon/Shield Bash/Natural/CasterStaff synergy, Pet Barding isolation, ToyBox "Ignore Restrictions" immunity, Polymorph skip, 1-click lossless Undo, and read-only `ExportDiagnosticReport` (`Builds/AutoLevelUpPro_Diagnostics.txt`).

### Data Files (`Builds/`)
- `builds.json`: 42 builds (**6 PC + 20 Preset A cRPG Bro Classic + 14 Preset B aaathl DLC6 Unfair + 2 Pet builds**; 0 unresolved tokens, 0 Mythic/timing audit issues).
- `en_feature_guids.json`: 5,123 English feature/spell/class/archetype names -> `AssetGuid[]`.
- `zh_feature_guids.json`: 6,811 Simplified Chinese feature/spell/class/archetype names + 174 community aliases -> `AssetGuid[]`.
- `item_db.json`: 3,535 base + DLC1–DLC6 equippable items with exact `Stat:ModifierDescriptor:Value`, Spell DC/Pen, extra weapon damage, semantic tags, and `Wotr-Bug-Statistics.md` avoidance flags.
- `gear_profiles.json`: 35 companion/preset/pet gear profiles.
- `docs/`: Static GitHub Pages web app (`index.html`, `wotr_planner_data.json`, `wotr_planner_presets.json`) — bilingual visual Lv.1–20 + MR 1–10 editor, 42 built-in starter templates, bi-directional `ALUP1:` codec, and AI guide converter prompt.

## 4. Verified Owlcat WOTR v2.7.0x Engine Gotchas (DO NOT REGRESS!)
1. **`BlueprintItemEquipmentSimple` Inheritance**: ALL 10 non-armor accessory blueprints (`Ring`, `Belt`, `Head`, `Neck`, `Shoulders`, `Wrist`, `Gloves`, `Feet`, `Glasses`, `Shirt`) inherit from `BlueprintItemEquipmentSimple`! NEVER filter `bp is BlueprintItemEquipmentSimple`; only exclude `bp is BlueprintItemEquipmentUsable` and exact `bp.GetType() == typeof(BlueprintItemEquipmentSimple)`.
2. **Broken Trickster (`残缺诡术师`, `692b59ae0433471aa675b5b1b80db863`) `Undetectable` Alignment Bug**: Sets `unit.Alignment.Undetectable = true` (can persist even after unequipping), making `ValueVisible` return `TrueNeutral` while `ValueRaw` stays `LawfulGood`. Always check `ValueRaw` against `PrerequisiteAlignment` and `EquipmentRestrictionAlignment` when `Undetectable` is active.
3. **3-Depth Nested `BlueprintFeatureSelection` Auto-Peek & `ExtraFeatMythicFeat` Guard**: Many feats live inside parent selections (`ExoticWeaponProficiencySelection`, `ArmorFocusSelection`, `ArmorFocusMythicSelection`, `FavoriteMetamagicSelection`, `CombatTrick`, `RangerStyleSelection2/6/10`, `SkillFocusSelection`, `ExtraDomain`, `ExtraMythicAbilityMythicFeat`, `Familiar`). Auto-peek up to depth 3 while **explicitly blocking** auto-peek into `ExtraFeatMythicFeat` (`e10c4f18a6c8b4342afe6954bde0587b`). Skip bare selection containers in catch-up scans (`1..N-1`).
4. **Mythic ODD/EVEN Slot Law & Campaign Interleaving**: Odd MR (1/3/5/7/9) = Mythic Ability only; Even MR (2/4/6/8/10) = Mythic Feat / `ExtraMythicAbility`. Always use shared `ShouldDoMythicNext` so MR1 fires at Lv.6 (Daeran Nature mystery -> Lv.7 Wolf, Sosiel Animal domain -> Lv.7 Boon Companion).
5. **Non-Lawful Monk Archetypes (`DrunkenMasterArchetype`)**: `arch.MeetsPrerequisites(unit.Descriptor, state, out hasPrereqAlignment)` returns `hasPrereqAlignment == true`; call `SelectClass(planned, true, true)` + `AddArchetype(planned, plannedArch)` with rollback on failure.
6. **Selection Slot Priority (`GetSelectionPriority`)**: `0` = `BlueprintParametrizedFeature`, `1` = narrow class/child selections (`SlayerTalent` -> `Rapid Shot` unlocks same-level `Manyshot`), `2` = `BasicFeatSelection`/`FighterFeatSelection`/`MythicFeatSelection`, `3` = `FinesseTrainingSelection` (runs AFTER `BasicFeatSelection` so Woljif Lv.11 takes `SawtoothSabreProficiency` then `FinesseTrainingSawtoothSabre`).
7. **Animal Companion INT 2 -> 3**: Pet builds MUST allocate Lv.4 `Stat: "Intelligence"` to unlock `Outflank`, `Tandem Trip`, `Shatter Defenses`, and `Crane Style`.
8. **Hidden `TwoWeaponFightingDamagePenalty` Base Fact**: Every unit in WOTR has a hidden system feature containing `"twoweaponfighting"`! Always match exact `TwoWeaponFighting` / `TwoWeaponFightingImproved` / `TwoWeaponFightingGreater` / `twoweaponfightingmythic`.
9. **Bench `UnitPartWeaponTraining` & `CapitalPartyMode`**: Always detect Weapon Training from BOTH `UnitPartWeaponTraining.GetMaxWeaponRank() > 0` AND `Progression.Features` (`weapontraining` excluding `selection`). In Drezen (`CapitalPartyMode == true`), `Player.Party` only holds the MC while town companions live in `RemoteCompanions`.
10. **Armor Focus + Mithral vs Unarmored Defense vs Archmage Armor**:
    - `ArmorFocus` + `MythicArmorFocus` overrides `ArchmageArmor` (NEVER strip armor); `IsMithral()` treats Heavy Armor as Medium and Medium as Light for Armor Focus.
    - `MonkACBonus`/`ScaledFist`/`InstinctualWarrior`/`CannyDefense`/`Shifter` (`HasUnarmoredDefense`) MUST remain 100% naked (even Haramaki breaks Monk AC).
    - Pure arcane casters with `ArchmageArmor` and WITHOUT `HasUnarmoredDefense` MAY wear 0% ASF enchanted Haramakis (e.g. `Haramaki of Divine Guidance`) ONLY when secondary bonuses score strongly positive.
11. **Item `Shared.stringkey` & Owlcat `{g|...}{/g}` Markup**: DLC1–DLC6 `.jbp` localization keys live in `Shared.stringkey` (not `m_Key`), and item descriptions embed `{g|Encyclopedia:...}{/g}` tags — strip `{[^}]*}` before offline regex tagging.
12. **ToyBox Immunity & Polymorph Guard**: Never trust `slot.CanInsertItem()` alone; explicitly verify `BlueprintItemEquipment` subclass + all 7 `EquipmentRestriction*` components + `UnitDescriptor.Proficiencies.Contains(...)`, and always skip `u.Body.IsPolymorphed` units.
13. **`ResourcesLibrary.TryGetBlueprint<T>(string)` Hard-Cast Trap**: Owlcat's generic `TryGetBlueprint<T>(string)` performs a hard cast `(T)` and throws `InvalidCastException` when a shared display name (e.g. `"Witch"`) maps to multiple blueprint types (`BlueprintFeature` + `BlueprintCharacterClass`). Always use `BuildMatcher.SafeTryGetBlueprint(guid) as TargetType` (`ResourcesLibrary.TryGetBlueprint(BlueprintGuid.Parse(...))`).
14. **`WeaponFighterGroupFlags.None == 1` (NOT `0`!)**: Owlcat defined `WeaponFighterGroupFlags.None = 1 << 0` (`0x1`), NOT `0`! Always initialize bitmasks to `(WeaponFighterGroupFlags)0`, strip `& ~WeaponFighterGroupFlags.None`, and compare against `(WeaponFighterGroupFlags)0`.

## 5. Release History
- **`v1.1.3`**: Build preset data cleanup (reported by Nexus user `iPak` + full 42-build duplicate audit): removed duplicate non-stackable picks across `pc_trickster_slayer`, `wenduag_b_aaathl`, `woljif_b_aaathl`, `daeran_b_aaathl`, `galfrey_a_crpgbro` (and paired `Extra Mythic Ability` + `Last Stand` on MR.10), and `pet_dps_bully`; clarified `camellia_a_crpgbro` description for intentional Lv.19 TWF via Loremaster Rogue Secret; synced `docs/wotr_planner_presets.json` and added `build.ps1 -DataOnly`.
- **`v1.1.2`**: Upgraded Weapon Focus Plus soft compatibility to dynamically read the user's own local `WeaponFocusPlus/groups.json` when installed (supporting custom user groups, with zero third-party code/assets), falling back to native `WeaponFighterGroupFlags`, and fixed Owlcat's `WeaponFighterGroupFlags.None == 1` bitflag quirk caught in live testing.
- **`v1.1.1`**: Soft compatibility with *Weapon Focus Plus* in Smart Auto-Equip (`EquipWeaponGroupFocusMode`: `Auto / On / Off`, UMM auto-detection, zero third-party code/dependencies, using base-game native `WeaponFighterGroupFlags` / `BlueprintItemWeapon.FighterGroup` for +105 group synergy vs +110 exact match; logged in Diagnostics).
- **`v1.1.0`**: Custom Build Import / Export (`ALUP1:` GZip+Base64 share codes, 1-click in-game Export BD, EN/ZH plain-text parser with archetype-only shorthand & fuzzy typo suggestions, persistent `Builds/imported_builds.json` overrides, 6,811-key `zh_feature_guids.json`, and GitHub Pages bilingual Visual Build Editor + AI Guide Converter).
- **`v1.0.0`** (Initial Public Release): Full Phase 1–3 complete & verified in-game on WOTR `v2.7.0x` (DLC1–DLC6).

# AutoLevelUpPro — Pathfinder: Wrath of the Righteous (v2.7+ / DLC1–DLC6)

**Smart Auto Level-Up (Lv.1–20 + Mythic Ranks 1–10 + Spellbooks + Animal Companions) + PF1e Smart Auto-Equip Engine** for *Pathfinder: Wrath of the Righteous* (UMM + Harmony).

- **Author**: Miyaz (GitHub: `April142521` / Nexus: `142521asd`)
- **Game Version**: WOTR `v2.6+` / `v2.7.0x` (Base Game + DLC1–DLC6)
- **Language**: Full Bilingual UI (`Auto` / `中文` / `English`), 100% GUID-indexed so all game locales work identically.

---

## Core Features (`v1.0.0`)

### 1. Smart Auto Level-Up (Zero-Respec Respecting Base Levels)
- **Dual Companion Presets (A/B Switchable per Companion)**:
  - **Preset A (cRPG Bro Classic — 20 builds)**: Pure/light-multiclass lore-friendly builds covering all 14 main companions, Evil Arueshalae, Queen/Lich Galfrey, and all 4 Lich undead companions (Staunton, Delamere, Ciar, Kestoglyr).
  - **Preset B (aaathl DLC6 Unfair Meta — 14 builds)**: Unfair-difficulty optimized multiclass builds for all 14 main companions.
  - **6 Flagship PC Mythic Builds**: Angel Merged Oracle, Lich Merged Sorcerer Gish, Sword Saint Fauchard, Trickster Spawn Slayer, Demon Shifter, Legend 2H Fighter — plus Auto Class Fallback.
  - **2 Animal Companion Builds**: DPS (`Bully` — Outflank, Tandem Trip, Shatter Defenses) & Tank (`Bulwark` — Dodge, Crane Style/Wing/Riposte), with automatic Lv.4 Intelligence `2 -> 3` unlock.
- **Campaign-Paced Normal / Mythic Interleaving**: Interleaves Mythic Ranks 1–10 at exact campaign unlock levels (e.g., MR1 at Lv.6 so Daeran gets `Second Mystery: Nature` before Lv.7 Wolf and Sosiel gets `Impossible Domain: Animal` before Lv.7 Boon Companion) in both 1-click and background auto-level modes.
- **Silent Respec (Skip Level-Up UI)**: Respec single or all companions (skipping MC) back to base level without opening the Level-Up UI popup, preserving 100% of XP and Mythic XP — compatible with Hilor & ToyBox.
- **Owlcat Engine Guardrails**: 3-depth nested `BlueprintFeatureSelection` auto-peek, non-Lawful Monk archetype support (`Drunken Master`), Broken Trickster `Undetectable` raw-alignment immunity, and ToyBox/Mod class anti-softlock deadlock breaker.

### 2. PF1e Smart Auto-Equip Engine (Global Hungarian Optimal)
- **Hungarian (Kuhn-Munkres) Connected-Component Global Solver**: Maximizes total party gear value across all 12 non-weapon slots + Weapon Sets, with strict priority: **Active 6 Heroes -> Active Pets -> Bench Heroes -> Bench Pets**.
- **PF1e Non-Stacking `ModifierDescriptor` Marginal Gain**: Tracks `Enhancement`, `Deflection`, `NaturalArmorEnhancement`, `Resistance`, `Morale`, `Sacred`, `Profane`, `Insight`, `Luck`, `Competence`, `Alchemical`, `Armor`, and `Shield` separately from stackable bonuses (`Dodge`, `Racial`, `NaturalArmor`, `UntypedStackable`), with optional *Assume Standard Party Buffs* (Mage Armor / Barkskin / Shield of Faith) and duplicate-ring prevention on the same unit.
- **PF1e Hard Guardrails**:
  - **Arcane Spell Failure (ASF > 0) Hard Gate** (respects Bard/Skald/Magus/Bloodrager/Signifer/Mithral/Haramaki).
  - **Unarmored Defense ("Pyjama Tank") vs Armor Focus**: Monk/Scaled Fist/Instinctual Warrior/Shifter/Sword Saint stay strictly naked; `Armor Focus + Mythic Armor Focus` builds never get stripped by `Archmage Armor` and properly score Mithral Heavy Armor as Medium.
  - **Weapon Synergy**: Honors `Weapon Focus`, `Improved Critical`, `Weapon Training` (+ `Gloves of Dueling` / `Fencer's Gift`), `Weapon Finesse`, `TWF` light offhands & Gnome Hooked Hammer double weapons, `Shield Bash`, Archery/Throwing Axes, Caster Staves, and Ulbrig natural-attack safety.
  - **Pet / Barding Isolation**: Restricts `*Barding` strictly to proficient Animal Companions and skips disabled/polymorphed slots.
  - **Known Bug-Item Avoidance**: Automatically avoids broken/self-damaging items (e.g., broken `Zaoris's Beauty` ring, `Cloak of Blood Scent` on Instinctual Warriors, self-burning gloves) using offline `Builds/item_db.json` (3,500+ base + DLC1–6 items).
  - **ToyBox "Ignore Equipment Restrictions" Immunity**: Explicitly validates all 7 `EquipmentRestriction*` components & proficiencies before equipping.
- **1-Click Undo & Read-Only Diagnostics**: Instant lossless Undo snapshot + 1-click read-only `Builds/AutoLevelUpPro_Diagnostics.txt` export.

---

## Installation
1. Install [Unity Mod Manager (UMM)](https://www.nexusmods.com/site/mods/21) for *Pathfinder: Wrath of the Righteous*.
2. Drop `AutoLevelUpPro_WOTR_1.0.0.zip` into UMM's **Mods** tab (or extract `AutoLevelUpPro/` into `<GameDir>\Mods\`).
3. Launch the game and press `Ctrl + F10` to open the AutoLevelUpPro panel.

## Hot-Reloadable JSON Configs
- `Builds/builds.json` — All 42 Lv.1–20 + MR 1–10 build plans
- `Builds/gear_profiles.json` — Companion & Pet gear role priorities
- `Builds/item_db.json` — Offline PF1e item metadata (3,500+ items, Base + DLC1–6)

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Items.Shields;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.GameModes;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Alignments;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using UnityModManagerNet;

namespace AutoLevelUpPro
{
    public class ItemDbEntry
    {
        public string s; // Slot name
        public int e;    // Enchantment bonus
        public List<string> b; // Stat bonuses "Stat:Descriptor:Value"
        public List<string> t; // Semantic tags
        public int dc;   // Spell DC bonus
        public int sp;   // Spell Pen / CL bonus
        public float ed; // Avg extra weapon damage
        public int p;    // Precomputed special power bonus/penalty
    }

    public class ItemDbFile
    {
        public string Version;
        public int ItemCount;
        public Dictionary<string, ItemDbEntry> Items = new Dictionary<string, ItemDbEntry>(StringComparer.OrdinalIgnoreCase);
    }

    public class GearProfile
    {
        public int RolePriority = 80;
        public string ArmorMode = "Auto";
        public string WeaponStyle = "Auto";
        public List<string> WeaponCategories = new List<string>();
        public Dictionary<string, float> StatWeights = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public List<string> DesiredTags = new List<string>();
    }

    public class GearProfilesFile
    {
        public string Version;
        public Dictionary<string, GearProfile> Profiles = new Dictionary<string, GearProfile>(StringComparer.OrdinalIgnoreCase);
    }

    public static class AutoEquipEngine
    {
        private class SlotSnapshot
        {
            public ItemSlot Slot;
            public ItemEntity OriginalItem;
        }

        private class ParsedStatBonus
        {
            public StatType Stat;
            public ModifierDescriptor Descriptor;
            public int Value;
        }

        public class UnitDescriptorState
        {
            // Key: ((int)Stat << 12) | (int)Descriptor -> highest non-stacking bonus active on this unit
            public Dictionary<int, int> EquippedMaxByStatDesc = new Dictionary<int, int>();
            public Dictionary<int, int> BuffFloorByStatDesc = new Dictionary<int, int>();
            public HashSet<string> EquippedRingGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public static int MakeKey(StatType stat, ModifierDescriptor desc)
            {
                return (((int)stat) << 12) | ((int)desc & 0xFFF);
            }

            public int GetEquipped(StatType stat, ModifierDescriptor desc)
            {
                int val;
                if (EquippedMaxByStatDesc.TryGetValue(MakeKey(stat, desc), out val)) return val;
                return 0;
            }

            public int GetBuffFloor(StatType stat, ModifierDescriptor desc)
            {
                int val;
                if (BuffFloorByStatDesc.TryGetValue(MakeKey(stat, desc), out val)) return val;
                return 0;
            }

            public int GetCurrent(StatType stat, ModifierDescriptor desc)
            {
                return Math.Max(GetEquipped(stat, desc), GetBuffFloor(stat, desc));
            }

            public void Record(StatType stat, ModifierDescriptor desc, int val, bool isBuffFloor)
            {
                if (val <= 0) return;
                if (ModifierDescriptorHelper.IsStackable(desc)) return;
                int key = MakeKey(stat, desc);
                Dictionary<int, int> target = isBuffFloor ? BuffFloorByStatDesc : EquippedMaxByStatDesc;
                int cur;
                if (!target.TryGetValue(key, out cur) || val > cur)
                {
                    target[key] = val;
                }
            }
        }

        public class UnitCapabilities
        {
            public UnitEntityData Unit;
            public BuildProfile MatchedBuild;
            public GearProfile Profile;
            public int RolePriority;
            public bool IsPet;
            public bool IsPolymorphed;
            public bool HasArcaneSpellbook;
            public bool HasSpontaneousSpellbook;
            public bool HasDivineSpellbook;
            public bool IsPureCaster;
            public bool IsHybridCaster;
            public StatType PrimaryCastingStat;
            public bool HasUnarmoredDefense; // Monk / ScaledFist / Instinctual / CannyDefense / Shifter AC
            public bool HasInstinctualRage;
            public bool HasArchmageArmor;
            public bool HasArmorFocusLight;
            public bool HasArmorFocusMedium;
            public bool HasArmorFocusHeavy;
            public bool HasMythicArmorFocus;
            public bool WantsNoArmor;
            public string ResolvedArmorMode; // Unarmored, Light, Medium, Heavy, Barding
            public string ResolvedWeaponStyle; // TwoHanded, OneHandShield, DualWield, ThrowingDual, Archery, CasterStaff, Natural, Unarmed
            public bool HasWeaponFinesse;
            public bool HasTwoWeaponFighting;
            public bool HasEffortlessDualWielding;
            public bool HasShieldBash;
            public bool HasWeaponTraining;
            public bool HasSneakAttack;
            public bool HasRage;
            public bool HasSmite;
            public bool HasStudiedTarget;
            public bool HasFavoredEnemy;
            public bool HasChannelEnergy;
            public bool HasHex;
            public bool HasMount;
            public bool UsesDexToHit;
            public int DexMod;
            public int StrMod;
            public int ConMod;
            public int IntMod;
            public int WisMod;
            public int ChaMod;
            public HashSet<WeaponCategory> FocusedWeapons = new HashSet<WeaponCategory>();
            public HashSet<WeaponCategory> PreferredCategories = new HashSet<WeaponCategory>();
            public HashSet<WeaponCategory> FocusedGroupCategories = new HashSet<WeaponCategory>();
            public HashSet<WeaponCategory> PreferredGroupCategories = new HashSet<WeaponCategory>();
            public WeaponFighterGroupFlags FocusedWeaponGroups = (WeaponFighterGroupFlags)0;
            public WeaponFighterGroupFlags PreferredWeaponGroups = (WeaponFighterGroupFlags)0;
            public HashSet<SpellSchool> FocusedSchools = new HashSet<SpellSchool>();
            public Dictionary<StatType, float> StatWeights = new Dictionary<StatType, float>();
            public HashSet<string> DesiredTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<ArmorProficiencyGroup> ArcaneArmorProfs = new HashSet<ArmorProficiencyGroup>();
            public float AsfArmorAdd;
            public float AsfArmorMult = 1f;
            public float AsfShieldAdd;
            public float AsfShieldMult = 1f;
            public UnitDescriptorState DescState = new UnitDescriptorState();
        }

        private class EquipCandidate
        {
            public UnitCapabilities Caps;
            public ItemSlot Slot;
            public ItemEntity Item;
            public float Score;
            public int RolePriority;
        }

        private static string _modPath = "";
        private static ItemDbFile _itemDb = new ItemDbFile();
        private static GearProfilesFile _gearDb = new GearProfilesFile();
        private static readonly List<string> _recentLogs = new List<string>();
        private static List<SlotSnapshot> _lastUndoSnapshot;

        public static string LastLoadStatus { get; private set; }
        public static List<string> RecentLogs { get { return _recentLogs; } }
        public static bool CanUndo { get { return _lastUndoSnapshot != null && _lastUndoSnapshot.Count > 0; } }

        private static readonly Dictionary<WeaponCategory, WeaponFighterGroupFlags> NativeCategoryFighterGroups =
            new Dictionary<WeaponCategory, WeaponFighterGroupFlags>
            {
                { WeaponCategory.Bardiche, WeaponFighterGroupFlags.Axes | WeaponFighterGroupFlags.Polearms },
                { WeaponCategory.BastardSword, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Battleaxe, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.Bite, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Bomb, WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Claw, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Club, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.Dagger, WeaponFighterGroupFlags.BladesLight | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Dart, WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.DoubleAxe, WeaponFighterGroupFlags.Axes | WeaponFighterGroupFlags.Double },
                { WeaponCategory.DoubleSword, WeaponFighterGroupFlags.BladesHeavy | WeaponFighterGroupFlags.Double },
                { WeaponCategory.DuelingSword, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.DwarvenWaraxe, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.EarthBreaker, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.ElvenCurvedBlade, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Estoc, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Falcata, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Falchion, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Fauchard, WeaponFighterGroupFlags.Polearms },
                { WeaponCategory.Flail, WeaponFighterGroupFlags.Flails | WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.Glaive, WeaponFighterGroupFlags.Polearms },
                { WeaponCategory.Gore, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Greataxe, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.Greatclub, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.Greatsword, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Handaxe, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.HeavyCrossbow, WeaponFighterGroupFlags.Crossbows },
                { WeaponCategory.HeavyFlail, WeaponFighterGroupFlags.Flails | WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.HeavyMace, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.HeavyPick, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.Hoof, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.HookedHammer, WeaponFighterGroupFlags.Double },
                { WeaponCategory.Javelin, WeaponFighterGroupFlags.Spears | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Kama, WeaponFighterGroupFlags.BladesLight | WeaponFighterGroupFlags.Monk },
                { WeaponCategory.Kukri, WeaponFighterGroupFlags.BladesLight },
                { WeaponCategory.LightCrossbow, WeaponFighterGroupFlags.Crossbows },
                { WeaponCategory.LightHammer, WeaponFighterGroupFlags.Hammers | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.LightMace, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.LightPick, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.Longbow, WeaponFighterGroupFlags.Bows },
                { WeaponCategory.Longspear, WeaponFighterGroupFlags.Spears },
                { WeaponCategory.Longsword, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Nunchaku, WeaponFighterGroupFlags.Flails | WeaponFighterGroupFlags.Monk },
                { WeaponCategory.OtherNaturalWeapons, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.PunchingDagger, WeaponFighterGroupFlags.Close },
                { WeaponCategory.Quarterstaff, WeaponFighterGroupFlags.Double | WeaponFighterGroupFlags.Monk },
                { WeaponCategory.Rapier, WeaponFighterGroupFlags.BladesLight },
                { WeaponCategory.Sai, WeaponFighterGroupFlags.Monk },
                { WeaponCategory.SawtoothSabre, WeaponFighterGroupFlags.BladesHeavy | WeaponFighterGroupFlags.BladesLight },
                { WeaponCategory.Scimitar, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Scythe, WeaponFighterGroupFlags.BladesHeavy },
                { WeaponCategory.Shortbow, WeaponFighterGroupFlags.Bows },
                { WeaponCategory.Shortspear, WeaponFighterGroupFlags.Spears | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Shortsword, WeaponFighterGroupFlags.BladesLight },
                { WeaponCategory.Sickle, WeaponFighterGroupFlags.BladesLight },
                { WeaponCategory.Slam, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.SlingStaff, WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Spear, WeaponFighterGroupFlags.Spears },
                { WeaponCategory.Spike, WeaponFighterGroupFlags.Natural | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.SpikedHeavyShield, WeaponFighterGroupFlags.Close },
                { WeaponCategory.SpikedLightShield, WeaponFighterGroupFlags.Close },
                { WeaponCategory.Starknife, WeaponFighterGroupFlags.BladesLight | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Sting, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Tail, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Talon, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.Tentacle, WeaponFighterGroupFlags.Natural },
                { WeaponCategory.ThrowingAxe, WeaponFighterGroupFlags.Axes | WeaponFighterGroupFlags.Thrown },
                { WeaponCategory.Tongi, WeaponFighterGroupFlags.Axes },
                { WeaponCategory.Trident, WeaponFighterGroupFlags.Polearms | WeaponFighterGroupFlags.Spears },
                { WeaponCategory.UnarmedStrike, WeaponFighterGroupFlags.Monk | WeaponFighterGroupFlags.Natural | WeaponFighterGroupFlags.Close },
                { WeaponCategory.Urgrosh, WeaponFighterGroupFlags.Double | WeaponFighterGroupFlags.Spears },
                { WeaponCategory.Warhammer, WeaponFighterGroupFlags.Hammers },
                { WeaponCategory.WeaponHeavyShield, WeaponFighterGroupFlags.Close },
                { WeaponCategory.WeaponLightShield, WeaponFighterGroupFlags.Close },
                { WeaponCategory.Wing, WeaponFighterGroupFlags.Natural }
            };

        private static Dictionary<WeaponCategory, HashSet<WeaponCategory>> _wfpGroupPeers = null;
        private static bool _wfpGroupsChecked = false;

        private static UnityModManager.ModEntry FindWeaponFocusPlusEntry()
        {
            try
            {
                if (UnityModManager.modEntries == null) return null;
                for (int i = 0; i < UnityModManager.modEntries.Count; i++)
                {
                    UnityModManager.ModEntry entry = UnityModManager.modEntries[i];
                    if (entry == null || !entry.Enabled || !entry.Active || entry.Info == null) continue;
                    string id = entry.Info.Id ?? "";
                    string name = entry.Info.DisplayName ?? "";
                    if (id.IndexOf("WeaponFocusPlus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Weapon Focus Plus", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return entry;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool IsWeaponFocusPlusDetected()
        {
            return FindWeaponFocusPlusEntry() != null;
        }

        private static Dictionary<WeaponCategory, HashSet<WeaponCategory>> GetLocalWfpGroupPeers()
        {
            if (_wfpGroupsChecked) return _wfpGroupPeers;
            _wfpGroupsChecked = true;
            _wfpGroupPeers = null;

            try
            {
                UnityModManager.ModEntry wfp = FindWeaponFocusPlusEntry();
                if (wfp == null || string.IsNullOrEmpty(wfp.Path)) return null;
                string gpath = Path.Combine(wfp.Path, "groups.json");
                if (!File.Exists(gpath)) return null;

                string json = File.ReadAllText(gpath, Encoding.UTF8);
                Dictionary<string, List<string>> rawGroups = JsonConvert.DeserializeObject<Dictionary<string, List<string>>>(json);
                if (rawGroups == null || rawGroups.Count == 0) return null;

                Dictionary<WeaponCategory, HashSet<WeaponCategory>> peers = new Dictionary<WeaponCategory, HashSet<WeaponCategory>>();
                foreach (KeyValuePair<string, List<string>> kv in rawGroups)
                {
                    if (kv.Value == null || kv.Value.Count == 0) continue;
                    List<WeaponCategory> parsed = new List<WeaponCategory>();
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        if (string.IsNullOrEmpty(kv.Value[i])) continue;
                        try
                        {
                            WeaponCategory wc = (WeaponCategory)Enum.Parse(typeof(WeaponCategory), kv.Value[i].Trim(), true);
                            parsed.Add(wc);
                        }
                        catch { }
                    }
                    for (int i = 0; i < parsed.Count; i++)
                    {
                        HashSet<WeaponCategory> set;
                        if (!peers.TryGetValue(parsed[i], out set))
                        {
                            set = new HashSet<WeaponCategory>();
                            peers[parsed[i]] = set;
                        }
                        for (int j = 0; j < parsed.Count; j++)
                        {
                            set.Add(parsed[j]);
                        }
                    }
                }

                if (peers.Count > 0)
                {
                    _wfpGroupPeers = peers;
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("[AutoEquip] Optional local groups.json read skipped: " + ex.Message);
                }
            }
            return _wfpGroupPeers;
        }

        public static bool IsWeaponGroupFocusActive()
        {
            string mode = (Main.Settings != null && !string.IsNullOrEmpty(Main.Settings.EquipWeaponGroupFocusMode))
                ? Main.Settings.EquipWeaponGroupFocusMode
                : "Auto";
            if (string.Equals(mode, "On", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase)) return false;
            return IsWeaponFocusPlusDetected();
        }

        private static WeaponFighterGroupFlags GetNativeFighterGroups(WeaponCategory cat)
        {
            WeaponFighterGroupFlags flags;
            if (NativeCategoryFighterGroups.TryGetValue(cat, out flags))
            {
                return flags & ~WeaponFighterGroupFlags.None;
            }
            return (WeaponFighterGroupFlags)0;
        }

        public static void Initialize(string modPath)
        {
            _modPath = modPath ?? "";
            ReloadDatabases();
        }

        public static void ClearLogs()
        {
            _recentLogs.Clear();
        }

        private static void AddLog(string msg)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg;
            _recentLogs.Insert(0, line);
            if (_recentLogs.Count > 400)
            {
                _recentLogs.RemoveRange(400, _recentLogs.Count - 400);
            }
            if (Main.ModEntry != null)
            {
                Main.ModEntry.Logger.Log("[AutoEquip] " + msg);
            }
        }

        public static void ReloadDatabases()
        {
            _wfpGroupsChecked = false;
            _wfpGroupPeers = null;
            _itemDb = new ItemDbFile();
            _gearDb = new GearProfilesFile();
            int itemsLoaded = 0;
            int profilesLoaded = 0;

            try
            {
                string itemPath = Path.Combine(Path.Combine(_modPath, "Builds"), "item_db.json");
                if (File.Exists(itemPath))
                {
                    string json = File.ReadAllText(itemPath, Encoding.UTF8);
                    ItemDbFile parsed = JsonConvert.DeserializeObject<ItemDbFile>(json);
                    if (parsed != null && parsed.Items != null)
                    {
                        _itemDb = new ItemDbFile();
                        _itemDb.Version = parsed.Version;
                        _itemDb.Items = new Dictionary<string, ItemDbEntry>(parsed.Items, StringComparer.OrdinalIgnoreCase);
                        itemsLoaded = _itemDb.Items.Count;
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null) Main.ModEntry.Logger.Warning("[AutoEquip] item_db.json load error: " + ex.Message);
            }

            try
            {
                string gearPath = Path.Combine(Path.Combine(_modPath, "Builds"), "gear_profiles.json");
                if (File.Exists(gearPath))
                {
                    string json = File.ReadAllText(gearPath, Encoding.UTF8);
                    GearProfilesFile parsed = JsonConvert.DeserializeObject<GearProfilesFile>(json);
                    if (parsed != null && parsed.Profiles != null)
                    {
                        _gearDb = new GearProfilesFile();
                        _gearDb.Version = parsed.Version;
                        _gearDb.Profiles = new Dictionary<string, GearProfile>(parsed.Profiles, StringComparer.OrdinalIgnoreCase);
                        profilesLoaded = _gearDb.Profiles.Count;
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null) Main.ModEntry.Logger.Warning("[AutoEquip] gear_profiles.json load error: " + ex.Message);
            }

            LastLoadStatus = string.Format("ItemDB: {0} items | GearProfiles: {1}", itemsLoaded, profilesLoaded);
            if (Main.ModEntry != null) Main.ModEntry.Logger.Log("[AutoEquip] " + LastLoadStatus);
        }

        // =========================================================================
        // 1. SAFETY & ELIGIBILITY GUARDRAILS
        // =========================================================================
        public static bool IsSafeToEquip(out string errEn, out string errZh)
        {
            errEn = "";
            errZh = "";
            try
            {
                if (!Game.HasInstance || Game.Instance.Player == null)
                {
                    errEn = "Please load a save game first.";
                    errZh = "请先读取存档。";
                    return false;
                }
                GameModeType mode = Game.Instance.CurrentMode;
                if (mode != GameModeType.Default && mode != GameModeType.GlobalMap)
                {
                    errEn = "Cannot auto-equip during dialogue, cutscene, or loading.";
                    errZh = "对话、过场或加载界面中无法自动分装。";
                    return false;
                }
                if (Game.Instance.Player.IsInCombat)
                {
                    errEn = "Cannot auto-equip while in combat.";
                    errZh = "战斗中禁止自动分装，请在脱战后操作。";
                    return false;
                }
                if (Game.Instance.Player.MainCharacter.Value == null)
                {
                    errEn = "Main character not available.";
                    errZh = "当前主角尚未加载。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                errEn = "Safety check error: " + ex.Message;
                errZh = "安全校验异常：" + ex.Message;
                return false;
            }
        }

        public static bool IsEligibleForAutoEquip(UnitEntityData u, bool includeMc)
        {
            if (u == null || u.Descriptor == null || u.Body == null) return false;
            if (!LevelUpEngine.IsRealManageableUnit(u)) return false;
            if (!includeMc && LevelUpEngine.IsRealMainCharacter(u)) return false;
            string key = LevelUpEngine.GetUnitIdentifierKey(u);
            if (Main.Settings != null && Main.Settings.IsUnitExcluded(key)) return false;
            if (u.Descriptor.HasOwnInventory) return false;
            if (u.Body.IsPolymorphed)
            {
                AddLog(string.Format("Skipped {0}: unit is currently polymorphed (unsafe to swap gear).", u.CharacterName));
                return false;
            }
            return true;
        }

        // Explicit ToyBox "Ignore Restrictions" Immunity!
        // Validates Blueprint subclass + all 7 EquipmentRestriction components + Proficiency + Identified.
        public static bool CanUnitLegallyEquipItem(UnitEntityData unit, ItemSlot slot, ItemEntity item)
        {
            if (unit == null || unit.Descriptor == null || slot == null || item == null) return false;
            if (slot.Disabled || slot.Lock) return false;
            if (item.IsNonRemovable || item.IsPartOfAnotherItem) return false;
            if (!item.IsIdentified) return false;

            BlueprintItem bp = item.Blueprint;
            if (bp == null) return false;
            BlueprintItemEquipment bpEq = bp as BlueprintItemEquipment;
            if (bpEq == null) return false;

            // 1. Strict slot blueprint type validation
            if (!MatchesSlotBlueprintType(slot, bpEq)) return false;

            // 2. Explicit check of all EquipmentRestriction components (immune to ToyBox bypass!)
            BlueprintComponent[] comps = bp.ComponentsArray;
            if (comps != null)
            {
                for (int i = 0; i < comps.Length; i++)
                {
                    BlueprintComponent c = comps[i];
                    if (c == null) continue;

                    EquipmentRestrictionCannotEquip cannot = c as EquipmentRestrictionCannotEquip;
                    if (cannot != null) return false;

                    EquipmentRestrictionMainPlayer onlyMc = c as EquipmentRestrictionMainPlayer;
                    if (onlyMc != null && !LevelUpEngine.IsRealMainCharacter(unit)) return false;

                    EquipmentRestrictionSpecialUnit specUnit = c as EquipmentRestrictionSpecialUnit;
                    if (specUnit != null)
                    {
                        if (specUnit.Blueprint != null && unit.Blueprint != specUnit.Blueprint) return false;
                    }

                    EquipmentRestrictionClass clsRes = c as EquipmentRestrictionClass;
                    if (clsRes != null && clsRes.Class != null)
                    {
                        bool hasCls = unit.Descriptor.Progression != null && unit.Descriptor.Progression.GetClassLevel(clsRes.Class) > 0;
                        if (clsRes.Not ? hasCls : !hasCls) return false;
                    }

                    EquipmentRestrictionHasAnyClassFromList anyCls = c as EquipmentRestrictionHasAnyClassFromList;
                    if (anyCls != null)
                    {
                        bool matchedAny = false;
                        if (unit.Descriptor.Progression != null && anyCls.Classes.Length > 0)
                        {
                            foreach (BlueprintCharacterClass bc in anyCls.Classes)
                            {
                                if (bc != null && unit.Descriptor.Progression.GetClassLevel(bc) > 0)
                                {
                                    matchedAny = true;
                                    break;
                                }
                            }
                        }
                        if (anyCls.Not ? matchedAny : !matchedAny) return false;
                    }

                    EquipmentRestrictionAlignment alignRes = c as EquipmentRestrictionAlignment;
                    if (alignRes != null && unit.Descriptor.Alignment != null)
                    {
                        // Use ValueRaw so Broken Trickster Undetectable doesn't falsely reject Paladin/Monk items!
                        if (!RawAlignmentMatchesMask(unit.Descriptor.Alignment.ValueRaw, alignRes.Alignment))
                        {
                            return false;
                        }
                    }

                    EquipmentRestrictionStat statRes = c as EquipmentRestrictionStat;
                    if (statRes != null && unit.Stats != null)
                    {
                        ModifiableValue mv = unit.Stats.GetStat(statRes.Stat);
                        if (mv == null || mv.ModifiedValue < statRes.MinValue) return false;
                    }
                }
            }

            // 3. Explicit Proficiency checks (ToyBox bypass immunity!)
            BlueprintItemArmor bpArmor = bp as BlueprintItemArmor;
            if (bpArmor != null)
            {
                ArmorProficiencyGroup pg = bpArmor.ProficiencyGroup;
                bool isBarding = pg == ArmorProficiencyGroup.LightBarding || pg == ArmorProficiencyGroup.MediumBarding || pg == ArmorProficiencyGroup.HeavyBarding;
                if (unit.IsPet && !isBarding) return false;
                if (!unit.IsPet && isBarding) return false;
                if (pg != ArmorProficiencyGroup.None && !unit.Descriptor.Proficiencies.Contains(pg)) return false;
            }

            BlueprintItemShield bpShield = bp as BlueprintItemShield;
            if (bpShield != null)
            {
                if (unit.IsPet) return false;
                if (bpShield.ArmorComponent != null)
                {
                    ArmorProficiencyGroup pg = bpShield.ArmorComponent.ProficiencyGroup;
                    if (pg != ArmorProficiencyGroup.None && !unit.Descriptor.Proficiencies.Contains(pg)) return false;
                }
            }

            BlueprintItemWeapon bpWeapon = bp as BlueprintItemWeapon;
            if (bpWeapon != null)
            {
                if (unit.IsPet) return false;
                if (bpWeapon.IsNatural || bpWeapon.IsUnarmed) return false;
                if (!unit.Descriptor.Proficiencies.Contains(bpWeapon.Category)) return false;
            }

            // 4. Final engine slot check
            try
            {
                if (!slot.IsItemSupported(item)) return false;
                if (!slot.CanInsertItem(item, false)) return false;
            }
            catch
            {
                return false;
            }

            return true;
        }

        private static bool RawAlignmentMatchesMask(Alignment raw, AlignmentMaskType mask)
        {
            if (mask == AlignmentMaskType.Any || mask == AlignmentMaskType.None) return true;
            switch (raw)
            {
                case Alignment.LawfulGood: return (mask & AlignmentMaskType.LawfulGood) != 0;
                case Alignment.NeutralGood: return (mask & AlignmentMaskType.NeutralGood) != 0;
                case Alignment.ChaoticGood: return (mask & AlignmentMaskType.ChaoticGood) != 0;
                case Alignment.LawfulNeutral: return (mask & AlignmentMaskType.LawfulNeutral) != 0;
                case Alignment.TrueNeutral: return (mask & AlignmentMaskType.TrueNeutral) != 0;
                case Alignment.ChaoticNeutral: return (mask & AlignmentMaskType.ChaoticNeutral) != 0;
                case Alignment.LawfulEvil: return (mask & AlignmentMaskType.LawfulEvil) != 0;
                case Alignment.NeutralEvil: return (mask & AlignmentMaskType.NeutralEvil) != 0;
                case Alignment.ChaoticEvil: return (mask & AlignmentMaskType.ChaoticEvil) != 0;
                default: return true;
            }
        }

        private static bool MatchesSlotBlueprintType(ItemSlot slot, BlueprintItemEquipment bp)
        {
            if (slot is ArmorSlot) return bp is BlueprintItemArmor;
            if (slot is HandSlot) return (bp is BlueprintItemWeapon) || (bp is BlueprintItemShield);
            if (slot is EquipmentSlot<BlueprintItemEquipmentBelt>) return bp is BlueprintItemEquipmentBelt;
            if (slot is EquipmentSlot<BlueprintItemEquipmentFeet>) return bp is BlueprintItemEquipmentFeet;
            if (slot is EquipmentSlot<BlueprintItemEquipmentGlasses>) return bp is BlueprintItemEquipmentGlasses;
            if (slot is EquipmentSlot<BlueprintItemEquipmentGloves>) return bp is BlueprintItemEquipmentGloves;
            if (slot is EquipmentSlot<BlueprintItemEquipmentHead>) return bp is BlueprintItemEquipmentHead;
            if (slot is EquipmentSlot<BlueprintItemEquipmentNeck>) return bp is BlueprintItemEquipmentNeck;
            if (slot is EquipmentSlot<BlueprintItemEquipmentRing>) return bp is BlueprintItemEquipmentRing;
            if (slot is EquipmentSlot<BlueprintItemEquipmentShirt>) return bp is BlueprintItemEquipmentShirt;
            if (slot is EquipmentSlot<BlueprintItemEquipmentShoulders>) return bp is BlueprintItemEquipmentShoulders;
            if (slot is EquipmentSlot<BlueprintItemEquipmentWrist>) return bp is BlueprintItemEquipmentWrist;
            return false;
        }

        // =========================================================================
        // 2. UNIT CAPABILITIES & PF1e RULE ANALYSIS
        // =========================================================================
        public static UnitCapabilities BuildUnitCapabilities(UnitEntityData u)
        {
            UnitCapabilities c = new UnitCapabilities();
            c.Unit = u;
            c.IsPet = u.IsPet;
            c.IsPolymorphed = u.Body != null && u.Body.IsPolymorphed;
            c.MatchedBuild = BuildMatcher.ResolveBuildForUnit(u);

            if (c.MatchedBuild != null && !string.IsNullOrEmpty(c.MatchedBuild.Id) && _gearDb != null && _gearDb.Profiles != null)
            {
                GearProfile gp;
                if (_gearDb.Profiles.TryGetValue(c.MatchedBuild.Id, out gp))
                {
                    c.Profile = gp;
                }
            }

            c.RolePriority = c.Profile != null ? c.Profile.RolePriority : (LevelUpEngine.IsRealMainCharacter(u) ? 100 : (u.IsPet ? 65 : 82));
            if (LevelUpEngine.IsRealMainCharacter(u)) c.RolePriority = Math.Max(c.RolePriority, 100);

            // Base stat modifiers
            c.StrMod = GetAttrMod(u, StatType.Strength);
            c.DexMod = GetAttrMod(u, StatType.Dexterity);
            c.ConMod = GetAttrMod(u, StatType.Constitution);
            c.IntMod = GetAttrMod(u, StatType.Intelligence);
            c.WisMod = GetAttrMod(u, StatType.Wisdom);
            c.ChaMod = GetAttrMod(u, StatType.Charisma);

            // Spellbooks analysis
            int maxCasterLv = 0;
            int maxSpellLv = 0;
            c.PrimaryCastingStat = StatType.Unknown;
            if (u.Descriptor.Spellbooks != null)
            {
                foreach (Spellbook sb in u.Descriptor.Spellbooks)
                {
                    if (sb == null || sb.Blueprint == null || sb.Blueprint.IsMythic) continue;
                    int cl = sb.CasterLevel;
                    if (cl <= 0) continue;
                    if (sb.Blueprint.IsArcane) c.HasArcaneSpellbook = true;
                    else c.HasDivineSpellbook = true;
                    if (sb.Blueprint.Spontaneous) c.HasSpontaneousSpellbook = true;
                    if (sb.MaxSpellLevel > maxSpellLv) maxSpellLv = sb.MaxSpellLevel;
                    if (cl > maxCasterLv)
                    {
                        maxCasterLv = cl;
                        c.PrimaryCastingStat = sb.Blueprint.CastingAttribute;
                    }
                }
            }

            int totalLv = u.Progression != null ? Math.Max(1, u.Progression.CharacterLevel) : 1;
            int bab = u.Stats != null && u.Stats.BaseAttackBonus != null ? u.Stats.BaseAttackBonus.BaseValue : 0;
            bool profileIsCasterStaff = c.Profile != null && string.Equals(c.Profile.WeaponStyle, "CasterStaff", StringComparison.OrdinalIgnoreCase);
            c.IsPureCaster = !c.IsPet && (profileIsCasterStaff || (maxCasterLv >= (int)(totalLv * 0.7f) && (bab <= (int)(totalLv * 0.65f) || maxSpellLv >= 8)));
            c.IsHybridCaster = !c.IsPet && !c.IsPureCaster && maxCasterLv >= (int)(totalLv * 0.45f);

            // Inspect learned features & facts (feats, class features, ASF reductions, weapon focus, school focus)
            bool hasWeaponTrainingPart = false;
            try
            {
                UnitPartWeaponTraining wt = u.Get<UnitPartWeaponTraining>();
                if (wt != null && wt.GetMaxWeaponRank() > 0) hasWeaponTrainingPart = true;
            }
            catch { }
            c.HasWeaponTraining = hasWeaponTrainingPart;
            c.HasMount = u.GetPet(PetType.AnimalCompanion) != null;

            if (u.Descriptor.Progression != null && u.Descriptor.Progression.Features != null)
            {
                List<Feature> feats = u.Descriptor.Progression.Features.Enumerable as List<Feature>;
                IEnumerable<Feature> iter = feats != null ? (IEnumerable<Feature>)feats : u.Descriptor.Progression.Features.Enumerable;
                foreach (Feature f in iter)
                {
                    if (f == null || f.Blueprint == null) continue;
                    string bn = f.Blueprint.name ?? "";
                    string bnLow = bn.ToLowerInvariant();

                    // Unarmored Defense & Archmage Armor
                    if (bnLow.Contains("monkacbonus") || bnLow.Contains("scaledfistacbonus") ||
                        bnLow.Contains("instinctualwarrioracbonus") || bnLow.Contains("shifteracbonus") ||
                        bnLow.Contains("cannydefense") || bnLow.Contains("cunningdefense"))
                    {
                        c.HasUnarmoredDefense = true;
                    }
                    if (bnLow.Contains("instinctual") && bnLow.Contains("rage")) c.HasInstinctualRage = true;
                    if (bnLow.Contains("archmagearmor")) c.HasArchmageArmor = true;

                    // Armor Focus & Mythic Armor Focus
                    if (bnLow.Contains("armorfocuslight")) c.HasArmorFocusLight = true;
                    if (bnLow.Contains("armorfocusmedium")) c.HasArmorFocusMedium = true;
                    if (bnLow.Contains("armorfocusheavy")) c.HasArmorFocusHeavy = true;
                    if (bnLow.Contains("armorfocus") && bnLow.Contains("mythic")) c.HasMythicArmorFocus = true;

                    // Martial Feats (exact TWF match to avoid hidden TwoWeaponFightingDamagePenalty base fact!)
                    if (bnLow.Contains("weaponfinesse") || bnLow.Contains("finessetraining")) c.HasWeaponFinesse = true;
                    if (string.Equals(bn, "TwoWeaponFighting", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(bn, "TwoWeaponFightingImproved", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(bn, "TwoWeaponFightingGreater", StringComparison.OrdinalIgnoreCase) ||
                        bnLow.Contains("twoweaponfightingmythic")) c.HasTwoWeaponFighting = true;
                    if (bnLow.Contains("effortlessdualwield")) c.HasEffortlessDualWielding = true;
                    if (bnLow.Contains("weapontraining") && !bnLow.Contains("selection")) c.HasWeaponTraining = true;
                    if (bnLow.Contains("shieldbash")) c.HasShieldBash = true;
                    if (bnLow.Contains("sneakattack")) c.HasSneakAttack = true;
                    if (bnLow.Contains("ragefeature") || bnLow.Contains("bloodrage")) c.HasRage = true;
                    if (bnLow.Contains("smiteevil") || bnLow.Contains("smitechaos")) c.HasSmite = true;
                    if (bnLow.Contains("studiedtarget")) c.HasStudiedTarget = true;
                    if (bnLow.Contains("favoredenemy")) c.HasFavoredEnemy = true;
                    if (bnLow.Contains("channelenergy") || bnLow.Contains("channelpositive") || bnLow.Contains("channelnegative")) c.HasChannelEnergy = true;
                    if (bnLow.Contains("witchhex") || bnLow.Contains("shamanhex")) c.HasHex = true;

                    // Weapon Focus / Improved Critical / Finesse Training / Weapon Specialization
                    if (f.Param != null)
                    {
                        if (f.Param.WeaponCategory.HasValue)
                        {
                            WeaponCategory wc = f.Param.WeaponCategory.Value;
                            if (wc != WeaponCategory.Ray && wc != WeaponCategory.Touch)
                            {
                                c.FocusedWeapons.Add(wc);
                            }
                        }
                        if (f.Param.SpellSchool.HasValue)
                        {
                            c.FocusedSchools.Add(f.Param.SpellSchool.Value);
                        }
                    }

                    // ASF Reduction / Arcane Armor Proficiency components
                    BlueprintComponent[] comps = f.Blueprint.ComponentsArray;
                    if (comps != null)
                    {
                        for (int ci = 0; ci < comps.Length; ci++)
                        {
                            ArcaneArmorProficiency aap = comps[ci] as ArcaneArmorProficiency;
                            if (aap != null && aap.Armor != null)
                            {
                                for (int ai = 0; ai < aap.Armor.Length; ai++)
                                {
                                    c.ArcaneArmorProfs.Add(aap.Armor[ai]);
                                }
                            }
                            ArcaneSpellFailureModify asfm = comps[ci] as ArcaneSpellFailureModify;
                            if (asfm != null)
                            {
                                c.AsfArmorAdd += asfm.ArmorAddition;
                                if (asfm.ArmorMultiplier > 0f && asfm.ArmorMultiplier < c.AsfArmorMult) c.AsfArmorMult = asfm.ArmorMultiplier;
                                c.AsfShieldAdd += asfm.ShieldAddition;
                                if (asfm.ShieldMultiplier > 0f && asfm.ShieldMultiplier < c.AsfShieldMult) c.AsfShieldMult = asfm.ShieldMultiplier;
                            }
                        }
                    }
                }
            }

            // Also check classes for Shifter (Griffonheart = Ulbrig)
            bool isShifter = false;
            if (u.Progression != null && u.Progression.Classes != null)
            {
                for (int i = 0; i < u.Progression.Classes.Count; i++)
                {
                    ClassData cd = u.Progression.Classes[i];
                    if (cd == null || cd.CharacterClass == null) continue;
                    string cn = cd.CharacterClass.name ?? "";
                    if (cn.IndexOf("Shifter", StringComparison.OrdinalIgnoreCase) >= 0) isShifter = true;
                }
            }

            // Resolve Armor Mode (PF1e Golden Rule: Armor Focus overrides ArchmageArmor!)
            if (c.IsPet)
            {
                // Leopard / high-DEX unarmored pets: check if proficient with barding
                bool hasBarding = u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.LightBarding) ||
                                  u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.MediumBarding) ||
                                  u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.HeavyBarding);
                c.ResolvedArmorMode = hasBarding ? "Barding" : "Unarmored";
                c.WantsNoArmor = !hasBarding;
            }
            else if (c.HasArmorFocusMedium || c.HasArmorFocusHeavy || c.HasArmorFocusLight)
            {
                // Armor Focus build (e.g. Seelah B / Greybor B): NEVER force naked even if they also took ArchmageArmor!
                if (c.HasArmorFocusHeavy) c.ResolvedArmorMode = "Heavy";
                else if (c.HasArmorFocusMedium) c.ResolvedArmorMode = "Medium";
                else c.ResolvedArmorMode = "Light";
                c.WantsNoArmor = false;
            }
            else if (c.HasUnarmoredDefense)
            {
                // Monk / Scaled Fist / Instinctual / Canny Defense / Shifter: ANY armor (even Haramaki) turns off AC bonus!
                c.ResolvedArmorMode = "Unarmored";
                c.WantsNoArmor = true;
            }
            else if (c.HasArchmageArmor && c.HasArcaneSpellbook)
            {
                // Archmage Armor WITHOUT Monk/Shifter AC: can still wear 0% ASF enchanted Haramaki for secondary stats/saves!
                c.ResolvedArmorMode = "Unarmored";
                c.WantsNoArmor = false;
            }
            else if (c.Profile != null && !string.IsNullOrEmpty(c.Profile.ArmorMode) && !string.Equals(c.Profile.ArmorMode, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                c.ResolvedArmorMode = c.Profile.ArmorMode;
                c.WantsNoArmor = string.Equals(c.ResolvedArmorMode, "Unarmored", StringComparison.OrdinalIgnoreCase) && !c.IsPureCaster;
            }
            else if (c.HasArcaneSpellbook && c.ArcaneArmorProfs.Count == 0)
            {
                c.ResolvedArmorMode = "Unarmored";
                c.WantsNoArmor = false; // Pure arcane caster without Monk AC CAN wear 0% ASF Haramaki!
            }
            else if (u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.Heavy) && c.DexMod <= 2)
            {
                c.ResolvedArmorMode = "Heavy";
            }
            else if (u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.Medium) && c.DexMod <= 4)
            {
                c.ResolvedArmorMode = "Medium";
            }
            else if (u.Descriptor.Proficiencies.Contains(ArmorProficiencyGroup.Light))
            {
                c.ResolvedArmorMode = "Light";
            }
            else
            {
                c.ResolvedArmorMode = "Unarmored";
                c.WantsNoArmor = false;
            }

            // Resolve Weapon Style
            if (c.IsPet)
            {
                c.ResolvedWeaponStyle = "Natural";
            }
            else if (c.Profile != null && !string.IsNullOrEmpty(c.Profile.WeaponStyle) && !string.Equals(c.Profile.WeaponStyle, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                c.ResolvedWeaponStyle = c.Profile.WeaponStyle;
            }
            else if (isShifter)
            {
                c.ResolvedWeaponStyle = "Natural";
            }
            else if (c.IsPureCaster)
            {
                c.ResolvedWeaponStyle = "CasterStaff";
            }
            else if (c.FocusedWeapons.Contains(WeaponCategory.ThrowingAxe) || c.FocusedWeapons.Contains(WeaponCategory.Dart) || c.FocusedWeapons.Contains(WeaponCategory.Javelin))
            {
                c.ResolvedWeaponStyle = c.HasTwoWeaponFighting ? "ThrowingDual" : "Archery";
            }
            else if (c.FocusedWeapons.Contains(WeaponCategory.Longbow) || c.FocusedWeapons.Contains(WeaponCategory.Shortbow) || c.FocusedWeapons.Contains(WeaponCategory.HeavyCrossbow) || c.FocusedWeapons.Contains(WeaponCategory.LightCrossbow))
            {
                c.ResolvedWeaponStyle = "Archery";
            }
            else if (c.HasShieldBash)
            {
                c.ResolvedWeaponStyle = "OneHandShield";
            }
            else if (c.HasTwoWeaponFighting)
            {
                c.ResolvedWeaponStyle = "DualWield";
            }
            else
            {
                c.ResolvedWeaponStyle = "TwoHanded";
            }

            // Pure melee Clerics/Druids with WeaponFocus (e.g. Sosiel Glaive) shouldn't be treated as PureCaster
            if (c.IsPureCaster && c.Profile != null && !string.Equals(c.Profile.WeaponStyle, "CasterStaff", StringComparison.OrdinalIgnoreCase))
            {
                c.IsPureCaster = false;
                c.IsHybridCaster = true;
            }

            // Preferred weapon categories (union of profile + live WeaponFocus/ImprovedCritical)
            foreach (WeaponCategory wc in c.FocusedWeapons) c.PreferredCategories.Add(wc);
            if (c.Profile != null && c.Profile.WeaponCategories != null)
            {
                for (int i = 0; i < c.Profile.WeaponCategories.Count; i++)
                {
                    try
                    {
                        WeaponCategory wc = (WeaponCategory)Enum.Parse(typeof(WeaponCategory), c.Profile.WeaponCategories[i], true);
                        c.PreferredCategories.Add(wc);
                    }
                    catch { }
                }
            }

            // Soft compatibility for Weapon Focus Plus:
            // Prefer the user's own local groups.json when WFP is active; otherwise fall back to base-game native Fighter Weapon Groups.
            if (IsWeaponGroupFocusActive())
            {
                Dictionary<WeaponCategory, HashSet<WeaponCategory>> wfpPeers = GetLocalWfpGroupPeers();
                if (wfpPeers != null && wfpPeers.Count > 0)
                {
                    foreach (WeaponCategory wc in c.FocusedWeapons)
                    {
                        HashSet<WeaponCategory> peers;
                        if (wfpPeers.TryGetValue(wc, out peers))
                        {
                            foreach (WeaponCategory pwc in peers) c.FocusedGroupCategories.Add(pwc);
                        }
                    }
                    foreach (WeaponCategory wc in c.PreferredCategories)
                    {
                        HashSet<WeaponCategory> peers;
                        if (wfpPeers.TryGetValue(wc, out peers))
                        {
                            foreach (WeaponCategory pwc in peers) c.PreferredGroupCategories.Add(pwc);
                        }
                    }
                }
                else
                {
                    foreach (WeaponCategory wc in c.FocusedWeapons)
                    {
                        c.FocusedWeaponGroups |= GetNativeFighterGroups(wc);
                    }
                    foreach (WeaponCategory wc in c.PreferredCategories)
                    {
                        c.PreferredWeaponGroups |= GetNativeFighterGroups(wc);
                    }
                }
            }

            c.UsesDexToHit = c.HasWeaponFinesse || c.ResolvedWeaponStyle == "Archery" || c.ResolvedWeaponStyle == "ThrowingDual";

            // Stat weights (profile + dynamic synthesis)
            if (c.Profile != null && c.Profile.StatWeights != null && c.Profile.StatWeights.Count > 0)
            {
                foreach (KeyValuePair<string, float> kv in c.Profile.StatWeights)
                {
                    try
                    {
                        StatType st = (StatType)Enum.Parse(typeof(StatType), kv.Key, true);
                        c.StatWeights[st] = kv.Value;
                    }
                    catch { }
                }
            }
            else
            {
                SynthesizeStatWeights(c);
            }
            // Standard combat/defense weights
            SetDefaultWeight(c.StatWeights, StatType.AC, c.IsPureCaster ? 4.5f : 11.0f);
            SetDefaultWeight(c.StatWeights, StatType.SaveFortitude, 5.5f);
            SetDefaultWeight(c.StatWeights, StatType.SaveReflex, 5.0f);
            SetDefaultWeight(c.StatWeights, StatType.SaveWill, 6.0f);
            SetDefaultWeight(c.StatWeights, StatType.Initiative, c.IsPureCaster ? 7.5f : 4.5f);
            SetDefaultWeight(c.StatWeights, StatType.AdditionalAttackBonus, c.IsPureCaster ? 1.5f : 14.0f);
            SetDefaultWeight(c.StatWeights, StatType.AdditionalDamage, c.IsPureCaster ? 0.5f : 8.5f);

            // Desired semantic tags (profile + live synthesis)
            if (c.Profile != null && c.Profile.DesiredTags != null)
            {
                for (int i = 0; i < c.Profile.DesiredTags.Count; i++) c.DesiredTags.Add(c.Profile.DesiredTags[i]);
            }
            SynthesizeDesiredTags(c);

            // Initialize Descriptor State (permanent unit descriptors + optional party buff floors)
            SeedUnitDescriptorState(c);

            return c;
        }

        private static void SynthesizeStatWeights(UnitCapabilities c)
        {
            if (c.IsPet)
            {
                c.StatWeights[StatType.Strength] = 9f;
                c.StatWeights[StatType.Dexterity] = 8f;
                c.StatWeights[StatType.Constitution] = 7f;
                c.StatWeights[StatType.Wisdom] = 3f;
                return;
            }
            if (c.IsPureCaster)
            {
                if (c.PrimaryCastingStat != StatType.Unknown) c.StatWeights[c.PrimaryCastingStat] = 11f;
                c.StatWeights[StatType.Dexterity] = 6f;
                c.StatWeights[StatType.Constitution] = 5f;
                c.StatWeights[StatType.Wisdom] = Math.Max(GetWeight(c.StatWeights, StatType.Wisdom), 3.5f);
            }
            else if (c.UsesDexToHit)
            {
                c.StatWeights[StatType.Dexterity] = 10f;
                c.StatWeights[StatType.Strength] = 6f;
                c.StatWeights[StatType.Constitution] = 5.5f;
                if (c.PrimaryCastingStat != StatType.Unknown) c.StatWeights[c.PrimaryCastingStat] = Math.Max(GetWeight(c.StatWeights, c.PrimaryCastingStat), 6.5f);
            }
            else
            {
                c.StatWeights[StatType.Strength] = 10f;
                c.StatWeights[StatType.Constitution] = 6f;
                c.StatWeights[StatType.Dexterity] = 5f;
                if (c.PrimaryCastingStat != StatType.Unknown) c.StatWeights[c.PrimaryCastingStat] = Math.Max(GetWeight(c.StatWeights, c.PrimaryCastingStat), 6.5f);
            }
            if (c.HasUnarmoredDefense)
            {
                if (c.WisMod >= c.ChaMod && c.WisMod >= c.IntMod) c.StatWeights[StatType.Wisdom] = Math.Max(GetWeight(c.StatWeights, StatType.Wisdom), 8f);
                else if (c.ChaMod >= c.IntMod) c.StatWeights[StatType.Charisma] = Math.Max(GetWeight(c.StatWeights, StatType.Charisma), 8f);
                else c.StatWeights[StatType.Intelligence] = Math.Max(GetWeight(c.StatWeights, StatType.Intelligence), 8f);
            }
        }

        private static void SynthesizeDesiredTags(UnitCapabilities c)
        {
            if (c.IsPureCaster || c.IsHybridCaster)
            {
                c.DesiredTags.Add("DC_ALL");
                c.DesiredTags.Add("SPELL_PEN");
                c.DesiredTags.Add("CASTER_LEVEL");
                c.DesiredTags.Add("INITIATIVE");
                if (c.IsPureCaster) c.DesiredTags.Add("CASTER_STAFF");
                if (c.HasSpontaneousSpellbook) c.DesiredTags.Add("EXTRA_SPELL");
                foreach (SpellSchool sch in c.FocusedSchools)
                {
                    c.DesiredTags.Add("DC_" + sch.ToString().ToUpperInvariant());
                }
            }
            if (c.HasHex) c.DesiredTags.Add("HEX_DC");
            if (c.HasChannelEnergy) c.DesiredTags.Add("CHANNEL_ENERGY");
            if (c.HasWeaponTraining) c.DesiredTags.Add("WEAPON_TRAINING");
            if (c.HasSneakAttack) c.DesiredTags.Add("SNEAK_ATTACK");
            if (c.HasRage) c.DesiredTags.Add("RAGE_BONUS");
            if (c.HasSmite) c.DesiredTags.Add("SMITE_BONUS");
            if (c.HasStudiedTarget) c.DesiredTags.Add("STUDIED_TARGET");
            if (c.HasFavoredEnemy) c.DesiredTags.Add("FAVORED_ENEMY");
            if (c.HasShieldBash) c.DesiredTags.Add("SHIELD_BASH");
            if (c.HasMount) c.DesiredTags.Add("MOUNTED");
            if (c.HasUnarmoredDefense) c.DesiredTags.Add("MONK_ROBE");
            if (c.ResolvedWeaponStyle == "Natural" || c.IsPet) c.DesiredTags.Add("NATURAL_ATTACK");
            if (c.ResolvedWeaponStyle == "Archery" || c.ResolvedWeaponStyle == "ThrowingDual") c.DesiredTags.Add("RANGED_AB");
            if (c.ResolvedWeaponStyle == "ThrowingDual") c.DesiredTags.Add("THROWING");
            if (c.ResolvedWeaponStyle == "DualWield" || c.ResolvedWeaponStyle == "ThrowingDual") c.DesiredTags.Add("TWF_BONUS");
            if (!c.IsPureCaster && c.ResolvedWeaponStyle != "Archery" && c.ResolvedWeaponStyle != "ThrowingDual") c.DesiredTags.Add("MELEE_AB");
        }

        private static void SeedUnitDescriptorState(UnitCapabilities c)
        {
            // Record permanent non-item modifiers already on unit
            StatType[] tracked = new StatType[]
            {
                StatType.Strength, StatType.Dexterity, StatType.Constitution,
                StatType.Intelligence, StatType.Wisdom, StatType.Charisma,
                StatType.AC, StatType.SaveFortitude, StatType.SaveReflex, StatType.SaveWill, StatType.Initiative
            };

            if (c.Unit.Stats != null)
            {
                for (int i = 0; i < tracked.Length; i++)
                {
                    ModifiableValue mv = c.Unit.Stats.GetStat(tracked[i]);
                    if (mv == null || mv.Modifiers == null) continue;
                    foreach (ModifiableValue.Modifier mod in mv.Modifiers)
                    {
                        if (mod == null || mod.ModValue <= 0) continue;
                        if (mod.ItemSource != null) continue; // Ignore items (will be re-evaluated)
                        if (mod.IsTempBuff()) continue;
                        c.DescState.Record(tracked[i], mod.ModDescriptor, mod.ModValue, false);
                    }
                }
            }

            // Optional "Assume Standard Party Buffs" floors (PF1e non-stacking awareness!)
            if (Main.Settings != null && Main.Settings.EquipAssumePartyBuffs)
            {
                int lv = c.Unit.Progression != null ? c.Unit.Progression.CharacterLevel : 1;
                int mr = c.Unit.Progression != null ? c.Unit.Progression.MythicLevel : 0;

                // Mage Armor / Archmage Armor floor
                if (c.HasArchmageArmor && !c.HasArmorFocusLight && !c.HasArmorFocusMedium && !c.HasArmorFocusHeavy)
                {
                    c.DescState.Record(StatType.AC, ModifierDescriptor.Armor, 4 + mr, true);
                }
                else if (c.WantsNoArmor || c.IsPureCaster)
                {
                    c.DescState.Record(StatType.AC, ModifierDescriptor.Armor, 4, true);
                }

                // Barkskin (NaturalArmorEnhancement) floor: scales +2..+5
                if (lv >= 5)
                {
                    int bark = Math.Min(5, 2 + (lv - 3) / 3);
                    c.DescState.Record(StatType.AC, ModifierDescriptor.NaturalArmorEnhancement, bark, true);
                }

                // Shield of Faith (Deflection) floor: scales +2..+5
                if (lv >= 6)
                {
                    int sof = Math.Min(5, 2 + lv / 6);
                    c.DescState.Record(StatType.AC, ModifierDescriptor.Deflection, sof, true);
                }
            }
        }

        private static int GetAttrMod(UnitEntityData u, StatType st)
        {
            if (u == null || u.Stats == null) return 0;
            ModifiableValue mv = u.Stats.GetStat(st);
            if (mv == null) return 0;
            return (mv.BaseValue - 10) / 2;
        }

        private static void SetDefaultWeight(Dictionary<StatType, float> map, StatType st, float val)
        {
            if (!map.ContainsKey(st)) map[st] = val;
        }

        private static float GetWeight(Dictionary<StatType, float> map, StatType st)
        {
            float v;
            return map.TryGetValue(st, out v) ? v : 1.0f;
        }

        // Compute effective Arcane Spell Failure for an armor or shield on a unit
        public static int GetEffectiveAsf(UnitCapabilities caps, BlueprintItemArmor armorBp, bool isShield)
        {
            if (caps == null || !caps.HasArcaneSpellbook || armorBp == null) return 0;
            if (caps.ArcaneArmorProfs.Contains(armorBp.ProficiencyGroup)) return 0;

            int rawAsf = armorBp.ArcaneSpellFailureChance;
            if (rawAsf <= 0) return 0;

            float eff = isShield
                ? (rawAsf + caps.AsfShieldAdd) * caps.AsfShieldMult
                : (rawAsf + caps.AsfArmorAdd) * caps.AsfArmorMult;
            return eff > 0.5f ? (int)Math.Ceiling(eff) : 0;
        }

        // =========================================================================
        // 3. ITEM METADATA & PF1e NON-STACKING SCORING
        // =========================================================================
        private static ItemDbEntry LookupItemMeta(ItemEntity item)
        {
            if (item == null || item.Blueprint == null || _itemDb == null || _itemDb.Items == null) return null;
            string guid = item.Blueprint.AssetGuid.ToString();
            ItemDbEntry e;
            if (_itemDb.Items.TryGetValue(guid, out e)) return e;
            return null;
        }

        private static List<ParsedStatBonus> ExtractStatBonuses(ItemEntity item, ItemDbEntry meta)
        {
            List<ParsedStatBonus> list = new List<ParsedStatBonus>();
            if (meta != null && meta.b != null && meta.b.Count > 0)
            {
                for (int i = 0; i < meta.b.Count; i++)
                {
                    string[] parts = meta.b[i].Split(':');
                    if (parts.Length != 3) continue;
                    try
                    {
                        StatType st = (StatType)Enum.Parse(typeof(StatType), parts[0], true);
                        ModifierDescriptor desc = (ModifierDescriptor)Enum.Parse(typeof(ModifierDescriptor), parts[1], true);
                        int val;
                        if (int.TryParse(parts[2], out val) && val != 0)
                        {
                            list.Add(new ParsedStatBonus { Stat = st, Descriptor = desc, Value = val });
                        }
                    }
                    catch { }
                }
                return list;
            }

            // Live runtime fallback for modded/unindexed items
            if (item != null && item.Enchantments != null)
            {
                for (int i = 0; i < item.Enchantments.Count; i++)
                {
                    ItemEnchantment ench = item.Enchantments[i];
                    if (ench == null || ench.Blueprint == null || ench.Blueprint.ComponentsArray == null) continue;
                    BlueprintComponent[] comps = ench.Blueprint.ComponentsArray;
                    for (int ci = 0; ci < comps.Length; ci++)
                    {
                        AddStatBonusEquipment asb = comps[ci] as AddStatBonusEquipment;
                        if (asb != null && asb.Value != 0)
                        {
                            list.Add(new ParsedStatBonus { Stat = asb.Stat, Descriptor = asb.Descriptor, Value = asb.Value });
                        }
                    }
                }
            }
            return list;
        }

        private static bool HasTag(ItemDbEntry meta, string tag)
        {
            if (meta == null || meta.t == null) return false;
            for (int i = 0; i < meta.t.Count; i++)
            {
                if (string.Equals(meta.t[i], tag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static float ScoreStatBonusesMarginal(UnitCapabilities caps, List<ParsedStatBonus> bonuses)
        {
            float score = 0f;
            for (int i = 0; i < bonuses.Count; i++)
            {
                ParsedStatBonus b = bonuses[i];
                if (b.Value < 0)
                {
                    // Penalty to core combat/attribute stats!
                    score += b.Value * GetWeight(caps.StatWeights, b.Stat) * 2.5f;
                    continue;
                }

                float marginal;
                if (ModifierDescriptorHelper.IsStackable(b.Descriptor))
                {
                    marginal = b.Value;
                }
                else
                {
                    int eqCur = caps.DescState.GetEquipped(b.Stat, b.Descriptor);
                    int bufCur = caps.DescState.GetBuffFloor(b.Stat, b.Descriptor);
                    int effCur = Math.Max(eqCur, bufCur);
                    if (b.Value <= eqCur)
                    {
                        // 100% overlapped by an already-equipped item or permanent feature -> STRICTLY ZERO gain!
                        marginal = 0f;
                    }
                    else if (b.Value <= bufCur)
                    {
                        // Overlapped only by an assumed party buff -> tiny tiebreaker over empty slot
                        marginal = b.Value * 0.10f;
                    }
                    else
                    {
                        marginal = b.Value - effCur;
                    }
                }

                float w = GetWeight(caps.StatWeights, b.Stat);
                // Attribute stats give +1 mod per 2 points, AC/Saves/AB give +1 per 1 point
                bool isAttr = b.Stat == StatType.Strength || b.Stat == StatType.Dexterity || b.Stat == StatType.Constitution ||
                              b.Stat == StatType.Intelligence || b.Stat == StatType.Wisdom || b.Stat == StatType.Charisma;
                score += marginal * (isAttr ? (w * 1.15f) : (w * 1.6f));
            }
            return score;
        }

        private static void RecordItemDescriptors(UnitCapabilities caps, ItemEntity item)
        {
            ItemDbEntry meta = LookupItemMeta(item);
            List<ParsedStatBonus> bonuses = ExtractStatBonuses(item, meta);
            for (int i = 0; i < bonuses.Count; i++)
            {
                ParsedStatBonus b = bonuses[i];
                if (b.Value > 0) caps.DescState.Record(b.Stat, b.Descriptor, b.Value, false);
            }
            if (item != null && item.Blueprint is BlueprintItemEquipmentRing)
            {
                caps.DescState.EquippedRingGuids.Add(item.Blueprint.AssetGuid.ToString());
            }
            ItemEntityArmor arm = item as ItemEntityArmor;
            if (arm != null && arm.Blueprint != null)
            {
                int totalAc = arm.Blueprint.ArmorBonus + arm.EnchantmentValue;
                caps.DescState.Record(StatType.AC, ModifierDescriptor.Armor, totalAc, false);
            }
            ItemEntityShield sh = item as ItemEntityShield;
            if (sh != null && sh.ArmorComponent != null && sh.ArmorComponent.Blueprint != null)
            {
                int totalSh = sh.ArmorComponent.Blueprint.ArmorBonus + sh.ArmorComponent.EnchantmentValue;
                caps.DescState.Record(StatType.AC, ModifierDescriptor.Shield, totalSh, false);
            }
        }

        private static float ScoreSemanticTagsAndPower(UnitCapabilities caps, ItemEntity item, ItemDbEntry meta, string slotKind)
        {
            if (meta == null) return 0f;
            float score = 0f;

            // Known BUG / Broken items from Wotr-Bug-Statistics.md!
            if (HasTag(meta, "BUG_BROKEN") && slotKind == "Ring")
            {
                return -500f; // Zaoris's Beauty ring is completely broken!
            }
            if (HasTag(meta, "CURSED_PENALTY"))
            {
                return -400f;
            }
            if (HasTag(meta, "BUG_INSTINCTUAL_RAGE") && caps.HasInstinctualRage)
            {
                score -= 80f; // Cloak of Blood Scent does NOT work with Instinctual Warrior Focused Rage!
            }

            // General power (e.g. Ring of Triumphant Advance, Broken Trickster, immunities, fast healing)
            score += meta.p * (caps.IsPet ? 0.65f : 1.0f);

            // Spell DC & Spell Pen (huge for casters, near-zero for pure martials!)
            if (meta.dc > 0)
            {
                bool matchesSchool = HasTag(meta, "DC_ALL");
                if (!matchesSchool && meta.t != null)
                {
                    for (int i = 0; i < meta.t.Count; i++)
                    {
                        if (meta.t[i].StartsWith("DC_") && caps.DesiredTags.Contains(meta.t[i]))
                        {
                            matchesSchool = true;
                            break;
                        }
                    }
                }
                if (caps.IsPureCaster)
                {
                    score += meta.dc * (matchesSchool ? 34f : 10f);
                }
                else if (caps.IsHybridCaster)
                {
                    score += meta.dc * (matchesSchool ? 14f : 4f);
                }
            }
            if (meta.sp > 0)
            {
                if (caps.IsPureCaster) score += meta.sp * 14f;
                else if (caps.IsHybridCaster) score += meta.sp * 5f;
            }

            // Semantic tag synergy
            if (meta.t != null)
            {
                for (int i = 0; i < meta.t.Count; i++)
                {
                    string tag = meta.t[i];
                    if (tag == "BUG_RAY_BROKEN" && caps.DesiredTags.Contains("RAY_DMG"))
                    {
                        score -= 15f; // Aspect of the Asp acid ray dmg is broken
                        continue;
                    }
                    if (tag == "EXTRA_SPELL")
                    {
                        if (caps.IsPureCaster && caps.HasSpontaneousSpellbook) score += 45f;
                        else if (caps.IsHybridCaster && caps.HasSpontaneousSpellbook) score += 10f;
                        else score -= 5f;
                        continue;
                    }
                    if (tag == "CASTER_METAMAGIC")
                    {
                        if (caps.IsPureCaster) score += 55f;
                        else if (caps.IsHybridCaster) score += 16f;
                        continue;
                    }
                    if (tag == "WEAPON_TRAINING")
                    {
                        score += caps.HasWeaponTraining ? 65f : 0f;
                        continue;
                    }
                    if (tag == "MONK_ROBE")
                    {
                        score += caps.HasUnarmoredDefense ? 42f : 0f;
                        continue;
                    }
                    if (tag == "NATURAL_ATTACK")
                    {
                        score += (caps.IsPet || caps.ResolvedWeaponStyle == "Natural") ? 45f : -4f;
                        continue;
                    }
                    if (tag == "MORALE_DOUBLE")
                    {
                        score += caps.IsPet ? 10f : 65f; // S++ Ring of Triumphant Advance for active party heroes!
                        continue;
                    }
                    if (tag == "SHIELD_BASH")
                    {
                        score += caps.HasShieldBash ? 32f : 0f;
                        continue;
                    }
                    if (tag == "RANGED_AB" || tag == "THROWING")
                    {
                        bool isRanged = caps.ResolvedWeaponStyle == "Archery" || caps.ResolvedWeaponStyle == "ThrowingDual";
                        score += isRanged ? 28f : 0f;
                        continue;
                    }
                    if (tag == "FIRE_DMG" || tag == "RAY_DMG" || tag == "HEX_DC" || tag == "CHANNEL_ENERGY" || tag == "SUMMON")
                    {
                        if (caps.DesiredTags.Contains(tag)) score += 26f;
                        continue;
                    }
                    if (caps.DesiredTags.Contains(tag))
                    {
                        score += 16f;
                    }
                }
            }

            // Cost tiebreaker (logarithmic, mild)
            if (item != null && item.Cost > 0)
            {
                score += (float)Math.Log10(Math.Max(10, item.Cost)) * 1.2f;
            }
            return score;
        }

        private static float ScoreArmor(UnitCapabilities caps, ItemEntity item)
        {
            ItemEntityArmor armor = item as ItemEntityArmor;
            if (armor == null || armor.Blueprint == null) return -10000f;
            BlueprintItemArmor bp = armor.Blueprint;
            ItemDbEntry meta = LookupItemMeta(item);

            // 1. Unarmored Defense ("Pyjama Tank") Hard Gate!
            if (caps.WantsNoArmor) return -10000f;

            // 2. Arcane Spell Failure (ASF > 0) Hard Gate!
            int effAsf = GetEffectiveAsf(caps, bp, false);
            if (effAsf > 0) return -10000f;

            // Pure arcane casters WITHOUT Monk AC may ONLY wear 0% ASF armor (Haramaki / enchanted 0% ASF)
            if (caps.IsPureCaster && caps.HasArcaneSpellbook && effAsf > 0) return -10000f;

            // 3. Pet Barding check (effective AC vs high-DEX naked pet)
            ArmorProficiencyGroup pg = bp.ProficiencyGroup;
            bool isMithral = armor.IsMithral() || HasTag(meta, "MITHRAL");

            // Effective armor class category (WOTR Rule #153: Mithral Heavy -> Medium for Armor Focus; Mithral Medium -> Light!)
            ArmorProficiencyGroup effCategory = pg;
            if (isMithral)
            {
                if (pg == ArmorProficiencyGroup.Heavy) effCategory = ArmorProficiencyGroup.Medium;
                else if (pg == ArmorProficiencyGroup.Medium) effCategory = ArmorProficiencyGroup.Light;
            }

            int armorAc = bp.ArmorBonus + armor.EnchantmentValue;
            int maxDex = bp.HasDexterityBonusLimit ? bp.MaxDexterityBonus + (isMithral ? 2 : 0) : 99;
            int effectiveDexAc = Math.Min(Math.Max(0, caps.DexMod), maxDex);
            int dexLoss = Math.Max(0, caps.DexMod - effectiveDexAc);

            // For high-DEX pets (e.g. Leopard), if barding causes net AC loss vs naked + Bracers, reject!
            if (caps.IsPet)
            {
                int netGain = armorAc - dexLoss;
                if (netGain <= 3) return -500f;
            }

            // Pure arcane casters / ArchmageArmor units without Armor Focus:
            // Only wear 0% ASF armor (like Haramaki of Divine Guidance) if secondary stats/saves are genuinely valuable!
            bool archmageOnly = caps.HasArchmageArmor && !caps.HasArmorFocusLight && !caps.HasArmorFocusMedium && !caps.HasArmorFocusHeavy;
            int armorFloor = caps.DescState.GetCurrent(StatType.AC, ModifierDescriptor.Armor);
            int marginalArmorAc = (archmageOnly || (caps.IsPureCaster && caps.HasArcaneSpellbook))
                ? Math.Max(0, armorAc - armorFloor)
                : armorAc;

            float score = (archmageOnly || caps.IsPureCaster)
                ? (marginalArmorAc * 6.0f - dexLoss * 7.0f)
                : (20f + armorAc * 7.5f - dexLoss * 7.0f);

            // Armor Focus / Mythic Armor Focus huge synergy!
            if (caps.HasArmorFocusMedium && effCategory == ArmorProficiencyGroup.Medium) score += caps.HasMythicArmorFocus ? 85f : 40f;
            if (caps.HasArmorFocusHeavy && effCategory == ArmorProficiencyGroup.Heavy) score += caps.HasMythicArmorFocus ? 85f : 40f;
            if (caps.HasArmorFocusLight && effCategory == ArmorProficiencyGroup.Light) score += caps.HasMythicArmorFocus ? 85f : 40f;

            // Mode preference bonus
            if (caps.ResolvedArmorMode == "Heavy" && pg == ArmorProficiencyGroup.Heavy) score += 25f;
            else if (caps.ResolvedArmorMode == "Medium" && effCategory == ArmorProficiencyGroup.Medium) score += 25f;
            else if (caps.ResolvedArmorMode == "Light" && effCategory == ArmorProficiencyGroup.Light) score += 25f;

            List<ParsedStatBonus> bonuses = ExtractStatBonuses(item, meta);
            score += ScoreStatBonusesMarginal(caps, bonuses);
            score += ScoreSemanticTagsAndPower(caps, item, meta, "Armor");

            // Don't put plain non-magical/weak Haramaki on ArchmageArmor casters unless it grants real secondary value
            if ((archmageOnly || (caps.IsPureCaster && caps.HasArcaneSpellbook)) && score < 25f) return -500f;
            return score;
        }

        private static float ScoreAccessory(UnitCapabilities caps, ItemEntity item, string slotKind)
        {
            if (item == null || item.Blueprint == null) return -10000f;
            ItemDbEntry meta = LookupItemMeta(item);

            // Duplicate Ring Blueprint Guard on SAME unit!
            if (slotKind == "Ring" && caps.DescState.EquippedRingGuids.Contains(item.Blueprint.AssetGuid.ToString()))
            {
                return -10000f;
            }

            List<ParsedStatBonus> bonuses = ExtractStatBonuses(item, meta);
            float statScore = ScoreStatBonusesMarginal(caps, bonuses);
            float tagScore = ScoreSemanticTagsAndPower(caps, item, meta, slotKind);
            float total = statScore + tagScore;

            // Reject strictly harmful items or empty junk items with 0 value
            if (total <= 1.0f) return -100f;
            return total;
        }

        private static float ScorePrimaryWeapon(UnitCapabilities caps, ItemEntity item)
        {
            ItemEntityWeapon w = item as ItemEntityWeapon;
            if (w == null || w.Blueprint == null) return -10000f;
            BlueprintItemWeapon bp = w.Blueprint;
            ItemDbEntry meta = LookupItemMeta(item);

            if (HasTag(meta, "CURSED_PENALTY")) return -10000f;

            // Natural attackers (Ulbrig / Shifter): ONLY equip KeepInPolymorph stat-sticks!
            if (caps.ResolvedWeaponStyle == "Natural")
            {
                if (!bp.KeepInPolymorph && !HasTag(meta, "NATURAL_ATTACK")) return -10000f;
            }

            // Pure Casters: ONLY caster staves (or light ranged fallback, NEVER melee swords!)
            if (caps.ResolvedWeaponStyle == "CasterStaff")
            {
                bool isStaff = HasTag(meta, "CASTER_STAFF") || bp.Category == WeaponCategory.Quarterstaff;
                if (!isStaff && !bp.IsRanged) return -10000f;
                float cScore = isStaff ? 40f : 5f;
                if (HasTag(meta, "CASTER_STAFF")) cScore += 35f;
                cScore += ScoreStatBonusesMarginal(caps, ExtractStatBonuses(item, meta));
                cScore += ScoreSemanticTagsAndPower(caps, item, meta, "Weapon");
                return cScore;
            }

            // Archery / ThrowingDual: MUST be ranged!
            if (caps.ResolvedWeaponStyle == "Archery")
            {
                if (!bp.IsRanged) return -10000f;
                if (bp.Category == WeaponCategory.ThrowingAxe || bp.Category == WeaponCategory.Dart || bp.Category == WeaponCategory.Javelin) return -200f;
            }
            else if (caps.ResolvedWeaponStyle == "ThrowingDual")
            {
                if (bp.Category != WeaponCategory.ThrowingAxe && bp.Category != WeaponCategory.Dart && bp.Category != WeaponCategory.Javelin) return -10000f;
            }
            else
            {
                // Melee styles: MUST be melee!
                if (!bp.IsMelee) return -10000f;
                if (caps.ResolvedWeaponStyle == "OneHandShield" && bp.IsTwoHanded) return -10000f;
                if (caps.ResolvedWeaponStyle == "DualWield" && bp.IsTwoHanded && !bp.Double && !bp.CountAsDouble) return -10000f;
                if (caps.ResolvedWeaponStyle == "TwoHanded" && !bp.IsTwoHanded && !(bp.Type != null && bp.Type.IsOneHandedWhichCanBeUsedWithTwoHands))
                {
                    // Allow fallback only with penalty
                }
            }

            float score = 20f;

            // 1. Weapon Focus / Improved Critical / Preferred Category HUGE priority!
            //    Note: In Owlcat's enum, WeaponFighterGroupFlags.None == 1 (NOT 0!), so always mask out None and compare against (WeaponFighterGroupFlags)0!
            WeaponFighterGroupFlags wGroups = bp.FighterGroup & ~WeaponFighterGroupFlags.None;
            if (wGroups == (WeaponFighterGroupFlags)0) wGroups = GetNativeFighterGroups(bp.Category);

            bool inFocusedGroup = caps.FocusedGroupCategories.Contains(bp.Category) ||
                                  (caps.FocusedWeaponGroups != (WeaponFighterGroupFlags)0 && (caps.FocusedWeaponGroups & wGroups) != (WeaponFighterGroupFlags)0);
            bool inPreferredGroup = caps.PreferredGroupCategories.Contains(bp.Category) ||
                                    (caps.PreferredWeaponGroups != (WeaponFighterGroupFlags)0 && (caps.PreferredWeaponGroups & wGroups) != (WeaponFighterGroupFlags)0);

            if (caps.FocusedWeapons.Contains(bp.Category)) score += 110f;
            else if (inFocusedGroup) score += 105f;
            else if (caps.PreferredCategories.Contains(bp.Category)) score += 75f;
            else if (inPreferredGroup) score += 65f;

            // 2. Weapon Training rank synergy
            try
            {
                UnitPartWeaponTraining wt = caps.Unit.Get<UnitPartWeaponTraining>();
                if (wt != null)
                {
                    int rank = wt.GetWeaponRank(w);
                    if (rank > 0) score += 45f + rank * 12f;
                }
            }
            catch { }

            // 3. Weapon Finesse / DEX melee synergy
            if (caps.UsesDexToHit && bp.IsMelee)
            {
                bool finessable = bp.IsLight || bp.Category == WeaponCategory.Rapier || bp.Category == WeaponCategory.Estoc ||
                                  bp.Category == WeaponCategory.DuelingSword || bp.Category == WeaponCategory.ElvenCurvedBlade ||
                                  bp.Category == WeaponCategory.SawtoothSabre || bp.Category == WeaponCategory.HookedHammer ||
                                  HasTag(meta, "AGILE");
                if (finessable) score += 25f;
                else score -= 45f;
                if (HasTag(meta, "AGILE")) score += 20f;
            }

            // 4. TwoHanded preference
            if (caps.ResolvedWeaponStyle == "TwoHanded")
            {
                if (bp.IsTwoHanded) score += 30f;
                else if (bp.Type != null && bp.Type.IsOneHandedWhichCanBeUsedWithTwoHands) score += 10f;
                else score -= 35f;
            }

            // 5. Double Weapon (Gnome Hooked Hammer for Regill!)
            if (caps.ResolvedWeaponStyle == "DualWield" && (bp.Double || bp.CountAsDouble))
            {
                score += 35f;
            }

            // 6. Enhancement bonus (+1..+5)
            int enh = Math.Max(w.EnchantmentValue, meta != null ? meta.e : 0);
            score += enh * 18f;

            // 7. Critical profile (18-20 / x3 / x4 weapons are PF1e Outflank kings!)
            int critThreat = 21 - bp.CriticalRollEdge; // 20->1, 19-20->2, 18-20->3
            int critMult = (int)bp.CriticalModifier;
            if (critMult < 2) critMult = 2;
            score += critThreat * 9f + (critMult - 2) * 10f;

            // 8. Base damage + Extra elemental/bane damage
            if (meta != null && meta.ed > 0f) score += meta.ed * 3.5f;
            if (HasTag(meta, "BANE_DEMON")) score += 26f;
            if (HasTag(meta, "HOLY_AXIOMATIC")) score += 18f;
            if (HasTag(meta, "EXTRA_ATTACK")) score += 28f;
            if (HasTag(meta, "CRIT_RANGE")) score += 22f;
            if (HasTag(meta, "CRIT_MULT")) score += 24f;
            if (HasTag(meta, "VICIOUS")) score -= 8f; // Self-damage caution

            score += ScoreStatBonusesMarginal(caps, ExtractStatBonuses(item, meta));
            score += ScoreSemanticTagsAndPower(caps, item, meta, "Weapon");
            return score;
        }

        private static float ScoreOffhandItem(UnitCapabilities caps, ItemEntity item, ItemEntityWeapon mainHandWeapon)
        {
            if (item == null || item.Blueprint == null) return -10000f;
            if (mainHandWeapon != null && mainHandWeapon.Blueprint != null)
            {
                if (mainHandWeapon.Blueprint.IsTwoHanded || mainHandWeapon.Blueprint.Double || mainHandWeapon.Blueprint.CountAsDouble)
                {
                    return -10000f;
                }
            }

            ItemEntityShield shield = item as ItemEntityShield;
            if (shield != null && shield.Blueprint != null)
            {
                if (caps.ResolvedWeaponStyle != "OneHandShield") return -10000f;
                if (caps.WantsNoArmor) return -10000f; // Monk/Unarmored Defense disables on Shield too!
                if (shield.ArmorComponent != null && shield.ArmorComponent.Blueprint != null)
                {
                    int effAsf = GetEffectiveAsf(caps, shield.ArmorComponent.Blueprint, true);
                    if (effAsf > 0) return -10000f;
                }

                ItemDbEntry meta = LookupItemMeta(item);
                int shAc = shield.ArmorComponent != null && shield.ArmorComponent.Blueprint != null
                    ? (shield.ArmorComponent.Blueprint.ArmorBonus + shield.ArmorComponent.EnchantmentValue)
                    : 1;
                float s = 25f + shAc * 9f;

                if (caps.HasShieldBash)
                {
                    bool hasWeaponComp = shield.WeaponComponent != null;
                    if (hasWeaponComp)
                    {
                        s += 45f + shield.WeaponComponent.EnchantmentValue * 14f;
                        if (shield.Blueprint.Type != null && shield.Blueprint.name.IndexOf("Spiked", StringComparison.OrdinalIgnoreCase) >= 0) s += 15f;
                    }
                    else
                    {
                        s -= 30f; // Tower shields can't shield bash!
                    }
                }
                s += ScoreStatBonusesMarginal(caps, ExtractStatBonuses(item, meta));
                s += ScoreSemanticTagsAndPower(caps, item, meta, "Shield");
                return s;
            }

            ItemEntityWeapon offW = item as ItemEntityWeapon;
            if (offW != null && offW.Blueprint != null)
            {
                if (caps.ResolvedWeaponStyle != "DualWield" && caps.ResolvedWeaponStyle != "ThrowingDual") return -10000f;
                if (offW.Blueprint.IsTwoHanded || offW.Blueprint.Double || offW.Blueprint.CountAsDouble) return -10000f;

                float baseScore = ScorePrimaryWeapon(caps, item);
                if (baseScore < 0f) return baseScore;

                // PF1e TWF off-hand light weapon rule (-2/-2 vs -4/-4 unless EffortlessDualWielding)
                if (caps.ResolvedWeaponStyle == "DualWield")
                {
                    if (offW.Blueprint.IsLight) baseScore += 24f;
                    else if (!caps.HasEffortlessDualWielding && offW.Blueprint.Category != WeaponCategory.SawtoothSabre) baseScore -= 35f;
                }
                // Extra Attack / Speed weapon in offhand is super valuable in WOTR!
                ItemDbEntry meta = LookupItemMeta(item);
                if (HasTag(meta, "EXTRA_ATTACK")) baseScore += 20f;
                return baseScore;
            }

            return -10000f;
        }

        // =========================================================================
        // 4. PUBLIC ENTRY POINTS (PARTY / SINGLE UNIT / UNDO / DIAGNOSTICS)
        // =========================================================================
        public static bool AutoEquipParty(
            bool includeMc,
            bool includeBench,
            bool fillEmptyOnly,
            out string summaryEn,
            out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";
            if (!IsSafeToEquip(out summaryEn, out summaryZh)) return false;

            Player player = Game.Instance.Player;
            List<UnitEntityData> activeGroup = new List<UnitEntityData>();
            List<UnitEntityData> benchGroup = new List<UnitEntityData>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Active 6 + Active Pets FIRST
            IList<UnitEntityData> activeSrc = player.PartyAndPets != null && player.PartyAndPets.Count > 0
                ? (IList<UnitEntityData>)player.PartyAndPets
                : (IList<UnitEntityData>)player.Party;

            if (activeSrc != null)
            {
                for (int i = 0; i < activeSrc.Count; i++)
                {
                    UnitEntityData u = activeSrc[i];
                    if (u == null) continue;
                    string k = LevelUpEngine.GetUnitIdentifierKey(u);
                    if (seen.Add(k) && IsEligibleForAutoEquip(u, includeMc))
                    {
                        activeGroup.Add(u);
                    }
                    UnitEntityData pet = u.GetPet(PetType.AnimalCompanion);
                    if (pet != null)
                    {
                        string pk = LevelUpEngine.GetUnitIdentifierKey(pet);
                        if (seen.Add(pk) && IsEligibleForAutoEquip(pet, includeMc))
                        {
                            activeGroup.Add(pet);
                        }
                    }
                }
            }

            // Bench + Bench Pets SECOND (only if enabled)
            if (includeBench && player.RemoteCompanions != null)
            {
                foreach (UnitEntityData u in player.RemoteCompanions)
                {
                    if (u == null) continue;
                    string k = LevelUpEngine.GetUnitIdentifierKey(u);
                    if (seen.Add(k) && IsEligibleForAutoEquip(u, includeMc))
                    {
                        benchGroup.Add(u);
                    }
                    UnitEntityData pet = u.GetPet(PetType.AnimalCompanion);
                    if (pet != null)
                    {
                        string pk = LevelUpEngine.GetUnitIdentifierKey(pet);
                        if (seen.Add(pk) && IsEligibleForAutoEquip(pet, includeMc))
                        {
                            benchGroup.Add(pet);
                        }
                    }
                }
            }

            List<UnitEntityData> allTargets = new List<UnitEntityData>();
            allTargets.AddRange(activeGroup);
            allTargets.AddRange(benchGroup);
            if (allTargets.Count == 0)
            {
                summaryEn = "No eligible units found (check Skip toggles or Polymorph status).";
                summaryZh = "没有可分装的角色（请检查「跳过」开关或角色是否处于变形状态）。";
                return false;
            }

            CaptureUndoSnapshot(allTargets);
            if (!fillEmptyOnly)
            {
                UnequipRemovableManagedGear(allTargets);
            }

            int activeSwaps = EquipUnitGroup(activeGroup, fillEmptyOnly);
            int benchSwaps = benchGroup.Count > 0 ? EquipUnitGroup(benchGroup, fillEmptyOnly) : 0;

            summaryEn = string.Format(
                "Auto-Equip complete! Active ({0} units): {1} equipped{2}. QuickSlots untouched. Click Undo to revert.",
                activeGroup.Count, activeSwaps,
                benchGroup.Count > 0 ? string.Format(" | Bench ({0} units): {1} equipped", benchGroup.Count, benchSwaps) : "");
            summaryZh = string.Format(
                "PF1e 智能分装完成！首发队伍（{0} 人/宠）：装配 {1} 件{2}。快捷栏未触碰，不满意可随时一键撤回。",
                activeGroup.Count, activeSwaps,
                benchGroup.Count > 0 ? string.Format("｜替补席（{0} 人/宠）：装配 {1} 件", benchGroup.Count, benchSwaps) : "");

            if (player.CapitalPartyMode && !includeBench && activeGroup.Count <= 1)
            {
                summaryEn += " (Tip: In Drezen/Capital mode, check 'Include Bench' to equip companions in town!)";
                summaryZh += "（提示：当前处于眷泽城主城模式，首发栏仅有主角，请勾选「顺延给营地替补队友分装」即可给城内全队分装！）";
            }

            AddLog(string.Format("Party Auto-Equip done: Active={0} ({1} units), Bench={2} ({3} units), FillEmpty={4}, AssumeBuffs={5}",
                activeSwaps, activeGroup.Count, benchSwaps, benchGroup.Count, fillEmptyOnly,
                Main.Settings != null && Main.Settings.EquipAssumePartyBuffs));
            return true;
        }

        public static bool AutoEquipSingleUnit(UnitEntityData u, bool fillEmptyOnly, out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";
            if (!IsSafeToEquip(out summaryEn, out summaryZh)) return false;
            if (!IsEligibleForAutoEquip(u, true))
            {
                summaryEn = "Unit is not eligible (polymorphed, excluded, or non-party).";
                summaryZh = "该角色当前不可分装（可能处于变形状态、已跳过或非正式队友）。";
                return false;
            }

            List<UnitEntityData> single = new List<UnitEntityData> { u };
            CaptureUndoSnapshot(single);
            if (!fillEmptyOnly)
            {
                UnequipRemovableManagedGear(single);
            }
            int swaps = EquipUnitGroup(single, fillEmptyOnly);

            summaryEn = string.Format("Auto-Equipped {0}: {1} item(s) equipped.", u.CharacterName, swaps);
            summaryZh = string.Format("已为 {0} 完成智能分装：装配 {1} 件装备。", u.CharacterName, swaps);
            AddLog(string.Format("Single Auto-Equip ({0}): {1} items.", u.CharacterName, swaps));
            return true;
        }

        public static bool UndoLastAutoEquip(out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";
            if (!IsSafeToEquip(out summaryEn, out summaryZh)) return false;
            if (!CanUndo)
            {
                summaryEn = "No recent Auto-Equip snapshot to undo.";
                summaryZh = "没有可撤回的换装记录。";
                return false;
            }

            int restored = 0;
            int unequipped = 0;
            ItemsCollection inv = Game.Instance.Player.Inventory;

            // Pass 1: Remove changed items back to shared inventory
            for (int i = 0; i < _lastUndoSnapshot.Count; i++)
            {
                SlotSnapshot snap = _lastUndoSnapshot[i];
                if (snap.Slot == null) continue;
                try
                {
                    if (snap.Slot.MaybeItem != snap.OriginalItem && snap.Slot.HasItem && snap.Slot.CanRemoveItem())
                    {
                        ItemEntity cur = snap.Slot.MaybeItem;
                        snap.Slot.RemoveItem(false);
                        if (cur != null && inv != null && cur.Collection != null && cur.Collection != inv)
                        {
                            cur.Collection.Transfer(cur, inv);
                        }
                        if (snap.OriginalItem == null) unequipped++;
                    }
                }
                catch { }
            }

            // Pass 2: Restore exact original items
            for (int i = 0; i < _lastUndoSnapshot.Count; i++)
            {
                SlotSnapshot snap = _lastUndoSnapshot[i];
                if (snap.Slot == null || snap.OriginalItem == null) continue;
                try
                {
                    if (snap.Slot.MaybeItem == snap.OriginalItem) continue;
                    if (snap.OriginalItem.HoldingSlot != null && snap.OriginalItem.HoldingSlot != snap.Slot)
                    {
                        if (snap.OriginalItem.HoldingSlot.CanRemoveItem())
                        {
                            snap.OriginalItem.HoldingSlot.RemoveItem(false);
                        }
                    }
                    if (snap.Slot.CanInsertItem(snap.OriginalItem, false))
                    {
                        snap.Slot.InsertItem(snap.OriginalItem);
                        restored++;
                    }
                }
                catch { }
            }

            _lastUndoSnapshot = null;
            summaryEn = string.Format("Undo complete: {0} restored, {1} returned to stash.", restored, unequipped);
            summaryZh = string.Format("撤回完成：恢复 {0} 件原装备，卸回 {1} 件新装备到仓库。", restored, unequipped);
            AddLog(string.Format("Undo Auto-Equip: restored={0}, unequipped={1}.", restored, unequipped));
            return true;
        }

        // =========================================================================
        // 5. SNAPSHOT / UNEQUIP / POOL / SLOT PASSES
        // =========================================================================
        private static List<ItemSlot> GetManagedSlotsForSnapshot(UnitEntityData u)
        {
            List<ItemSlot> slots = new List<ItemSlot>();
            if (u == null || u.Body == null) return slots;
            UnitBody b = u.Body;

            // Weapon sets 0..1 (skip for pets)
            if (!u.IsPet && b.HandsEquipmentSets != null)
            {
                int maxSets = Math.Min(2, b.HandsEquipmentSets.Count);
                for (int i = 0; i < maxSets; i++)
                {
                    HandsEquipmentSet hs = b.HandsEquipmentSets[i];
                    if (hs == null) continue;
                    if (hs.PrimaryHand != null) slots.Add(hs.PrimaryHand);
                    if (hs.SecondaryHand != null) slots.Add(hs.SecondaryHand);
                }
            }

            AddSlotIfValid(slots, b.Armor);
            AddSlotIfValid(slots, b.Belt);
            AddSlotIfValid(slots, b.Head);
            AddSlotIfValid(slots, b.Glasses);
            AddSlotIfValid(slots, b.Neck);
            AddSlotIfValid(slots, b.Shoulders);
            AddSlotIfValid(slots, b.Wrist);
            AddSlotIfValid(slots, b.Gloves);
            AddSlotIfValid(slots, b.Shirt);
            AddSlotIfValid(slots, b.Feet);
            AddSlotIfValid(slots, b.Ring1);
            AddSlotIfValid(slots, b.Ring2);
            return slots;
        }

        private static void AddSlotIfValid(List<ItemSlot> list, ItemSlot s)
        {
            if (s != null) list.Add(s);
        }

        private static void CaptureUndoSnapshot(List<UnitEntityData> units)
        {
            List<SlotSnapshot> snaps = new List<SlotSnapshot>();
            for (int i = 0; i < units.Count; i++)
            {
                List<ItemSlot> slots = GetManagedSlotsForSnapshot(units[i]);
                for (int s = 0; s < slots.Count; s++)
                {
                    snaps.Add(new SlotSnapshot { Slot = slots[s], OriginalItem = slots[s].MaybeItem });
                }
            }
            _lastUndoSnapshot = snaps;
        }

        private static void UnequipRemovableManagedGear(List<UnitEntityData> units)
        {
            ItemsCollection inv = Game.Instance.Player.Inventory;
            for (int i = 0; i < units.Count; i++)
            {
                UnitEntityData u = units[i];
                if (u == null || u.Body == null) continue;
                bool clearSet2 = Main.Settings != null && Main.Settings.EquipSecondaryWeaponSet;

                // Weapon set 1 (and set 2 if enabled)
                if (!u.IsPet && u.Body.HandsEquipmentSets != null)
                {
                    int maxSets = clearSet2 ? Math.Min(2, u.Body.HandsEquipmentSets.Count) : Math.Min(1, u.Body.HandsEquipmentSets.Count);
                    for (int h = 0; h < maxSets; h++)
                    {
                        HandsEquipmentSet hs = u.Body.HandsEquipmentSets[h];
                        if (hs == null) continue;
                        TryRemoveSlot(hs.SecondaryHand, inv);
                        TryRemoveSlot(hs.PrimaryHand, inv);
                    }
                }

                ItemSlot[] nonW = new ItemSlot[]
                {
                    u.Body.Armor, u.Body.Belt, u.Body.Head, u.Body.Glasses, u.Body.Neck,
                    u.Body.Shoulders, u.Body.Wrist, u.Body.Gloves, u.Body.Shirt, u.Body.Feet,
                    u.Body.Ring1, u.Body.Ring2
                };
                for (int s = 0; s < nonW.Length; s++)
                {
                    TryRemoveSlot(nonW[s], inv);
                }
            }
        }

        private static void TryRemoveSlot(ItemSlot slot, ItemsCollection inv)
        {
            if (slot == null || !slot.HasItem || slot.Disabled || slot.Lock) return;
            ItemEntity it = slot.MaybeItem;
            if (it == null || it.IsNonRemovable || it.IsPartOfAnotherItem) return;
            try
            {
                if (!slot.CanRemoveItem()) return;
                slot.RemoveItem(false);
                if (inv != null && it.Collection != null && it.Collection != inv)
                {
                    it.Collection.Transfer(it, inv);
                }
            }
            catch { }
        }

        private static List<ItemEntity> GatherAvailablePool()
        {
            List<ItemEntity> pool = new List<ItemEntity>();
            ItemsCollection inv = Game.Instance.Player != null ? Game.Instance.Player.Inventory : null;
            if (inv == null || inv.Items == null) return pool;

            for (int i = 0; i < inv.Items.Count; i++)
            {
                ItemEntity it = inv.Items[i];
                if (it == null || it.Blueprint == null) continue;
                if (it.HoldingSlot != null) continue; // Currently equipped on someone
                if (it.IsNonRemovable || it.IsPartOfAnotherItem || !it.IsIdentified) continue;
                if (!(it.Blueprint is BlueprintItemEquipment)) continue;
                // NOTE: BlueprintItemEquipmentRing/Belt/Head/Neck/Shoulders/Wrist/Gloves/Feet/Glasses/Shirt ALL inherit from BlueprintItemEquipmentSimple!
                // Only exclude Usable items (potions/scrolls/rods/wands) and raw non-slot base BlueprintItemEquipmentSimple.
                if (it.Blueprint is BlueprintItemEquipmentUsable) continue;
                if (it.Blueprint.GetType() == typeof(BlueprintItemEquipmentSimple)) continue;
                pool.Add(it);
            }
            return pool;
        }

        private static int EquipUnitGroup(List<UnitEntityData> units, bool fillEmptyOnly)
        {
            if (units == null || units.Count == 0) return 0;

            // Heroes ALWAYS get first pick over Pets within the same tier (Active Heroes -> Active Pets, Bench Heroes -> Bench Pets),
            // so a Horse never steals +8 Belt of Physical Perfection or Gloves of Dueling from Seelah/Regill/Greybor!
            List<UnitEntityData> heroes = new List<UnitEntityData>();
            List<UnitEntityData> pets = new List<UnitEntityData>();
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] == null) continue;
                if (units[i].IsPet) pets.Add(units[i]);
                else heroes.Add(units[i]);
            }

            int total = 0;
            if (heroes.Count > 0) total += EquipSubGroup(heroes, fillEmptyOnly);
            if (pets.Count > 0) total += EquipSubGroup(pets, fillEmptyOnly);
            return total;
        }

        private static int EquipSubGroup(List<UnitEntityData> units, bool fillEmptyOnly)
        {
            if (units == null || units.Count == 0) return 0;

            List<UnitCapabilities> capsList = new List<UnitCapabilities>();
            for (int i = 0; i < units.Count; i++)
            {
                UnitCapabilities c = BuildUnitCapabilities(units[i]);
                // If fillEmptyOnly, pre-record already equipped items' descriptors so new slots don't clash!
                if (fillEmptyOnly)
                {
                    List<ItemSlot> existing = GetManagedSlotsForSnapshot(units[i]);
                    for (int s = 0; s < existing.Count; s++)
                    {
                        if (existing[s].HasItem) RecordItemDescriptors(c, existing[s].MaybeItem);
                    }
                }
                capsList.Add(c);
            }

            int swaps = 0;
            HashSet<ItemEntity> claimed = new HashSet<ItemEntity>();

            // Pass 1: Primary Weapon (Set 1)
            swaps += RunWeaponPrimaryPass(capsList, 0, fillEmptyOnly, claimed);
            // Pass 2: Offhand / Shield (Set 1)
            swaps += RunWeaponOffhandPass(capsList, 0, fillEmptyOnly, claimed);

            // Optional Pass 3: Secondary Weapon Set (Set 2)
            if (Main.Settings != null && Main.Settings.EquipSecondaryWeaponSet)
            {
                swaps += RunWeaponPrimaryPass(capsList, 1, fillEmptyOnly, claimed);
                swaps += RunWeaponOffhandPass(capsList, 1, fillEmptyOnly, claimed);
            }

            // Pass 4: Armor (updates Armor descriptor before Wrist/Bracers of Armor!)
            swaps += RunSingleSlotPass(capsList, "Armor", delegate(UnitBody b) { return b.Armor; }, fillEmptyOnly, claimed);

            // Pass 5..14: Core Stat & Defense Slots (order matters for PF1e non-stacking descriptors!)
            swaps += RunSingleSlotPass(capsList, "Belt", delegate(UnitBody b) { return b.Belt; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Head", delegate(UnitBody b) { return b.Head; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Glasses", delegate(UnitBody b) { return b.Glasses; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Neck", delegate(UnitBody b) { return b.Neck; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Shoulders", delegate(UnitBody b) { return b.Shoulders; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Wrist", delegate(UnitBody b) { return b.Wrist; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Gloves", delegate(UnitBody b) { return b.Gloves; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Shirt", delegate(UnitBody b) { return b.Shirt; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Feet", delegate(UnitBody b) { return b.Feet; }, fillEmptyOnly, claimed);

            // Pass 15 & 16: Ring1 then Ring2 (Ring1 records descriptor & GUID before Ring2 runs!)
            swaps += RunSingleSlotPass(capsList, "Ring", delegate(UnitBody b) { return b.Ring1; }, fillEmptyOnly, claimed);
            swaps += RunSingleSlotPass(capsList, "Ring", delegate(UnitBody b) { return b.Ring2; }, fillEmptyOnly, claimed);

            return swaps;
        }

        private static int RunWeaponPrimaryPass(List<UnitCapabilities> capsList, int setIndex, bool fillEmptyOnly, HashSet<ItemEntity> claimed)
        {
            List<ItemEntity> pool = GatherAvailablePool();
            List<EquipCandidate> cands = new List<EquipCandidate>();

            for (int u = 0; u < capsList.Count; u++)
            {
                UnitCapabilities caps = capsList[u];
                if (caps.IsPet || caps.Unit.Body == null || caps.Unit.Body.HandsEquipmentSets == null) continue;
                if (setIndex >= caps.Unit.Body.HandsEquipmentSets.Count) continue;
                HandsEquipmentSet hs = caps.Unit.Body.HandsEquipmentSets[setIndex];
                if (hs == null || hs.PrimaryHand == null || hs.PrimaryHand.Disabled || hs.PrimaryHand.Lock) continue;
                if (fillEmptyOnly && hs.PrimaryHand.HasItem) continue;

                for (int i = 0; i < pool.Count; i++)
                {
                    ItemEntity it = pool[i];
                    if (claimed.Contains(it)) continue;
                    if (!(it is ItemEntityWeapon)) continue;
                    if (!CanUnitLegallyEquipItem(caps.Unit, hs.PrimaryHand, it)) continue;

                    float sc = ScorePrimaryWeapon(caps, it);
                    if (sc <= 0f) continue;

                    cands.Add(new EquipCandidate
                    {
                        Caps = caps,
                        Slot = hs.PrimaryHand,
                        Item = it,
                        Score = sc,
                        RolePriority = caps.RolePriority
                    });
                }
            }

            return ApplyHungarianCandidates(cands, "Set" + (setIndex + 1) + ".Main", claimed);
        }

        private static int RunWeaponOffhandPass(List<UnitCapabilities> capsList, int setIndex, bool fillEmptyOnly, HashSet<ItemEntity> claimed)
        {
            List<ItemEntity> pool = GatherAvailablePool();
            List<EquipCandidate> cands = new List<EquipCandidate>();

            for (int u = 0; u < capsList.Count; u++)
            {
                UnitCapabilities caps = capsList[u];
                if (caps.IsPet || caps.Unit.Body == null || caps.Unit.Body.HandsEquipmentSets == null) continue;
                if (setIndex >= caps.Unit.Body.HandsEquipmentSets.Count) continue;
                if (caps.ResolvedWeaponStyle != "OneHandShield" && caps.ResolvedWeaponStyle != "DualWield" && caps.ResolvedWeaponStyle != "ThrowingDual") continue;

                HandsEquipmentSet hs = caps.Unit.Body.HandsEquipmentSets[setIndex];
                if (hs == null || hs.SecondaryHand == null || hs.SecondaryHand.Disabled || hs.SecondaryHand.Lock) continue;
                if (fillEmptyOnly && hs.SecondaryHand.HasItem) continue;

                ItemEntityWeapon mainW = hs.PrimaryHand != null ? hs.PrimaryHand.MaybeWeapon : null;
                if (mainW != null && mainW.Blueprint != null && (mainW.Blueprint.IsTwoHanded || mainW.Blueprint.Double || mainW.Blueprint.CountAsDouble)) continue;

                for (int i = 0; i < pool.Count; i++)
                {
                    ItemEntity it = pool[i];
                    if (claimed.Contains(it)) continue;
                    if (!(it is ItemEntityWeapon) && !(it is ItemEntityShield)) continue;
                    if (!CanUnitLegallyEquipItem(caps.Unit, hs.SecondaryHand, it)) continue;

                    float sc = ScoreOffhandItem(caps, it, mainW);
                    if (sc <= 0f) continue;

                    cands.Add(new EquipCandidate
                    {
                        Caps = caps,
                        Slot = hs.SecondaryHand,
                        Item = it,
                        Score = sc,
                        RolePriority = caps.RolePriority
                    });
                }
            }

            return ApplyHungarianCandidates(cands, "Set" + (setIndex + 1) + ".Off", claimed);
        }

        private static int RunSingleSlotPass(
            List<UnitCapabilities> capsList,
            string slotKind,
            Func<UnitBody, ItemSlot> getSlot,
            bool fillEmptyOnly,
            HashSet<ItemEntity> claimed)
        {
            List<ItemEntity> pool = GatherAvailablePool();
            List<EquipCandidate> cands = new List<EquipCandidate>();

            for (int u = 0; u < capsList.Count; u++)
            {
                UnitCapabilities caps = capsList[u];
                if (caps.Unit.Body == null) continue;
                ItemSlot slot = getSlot(caps.Unit.Body);
                if (slot == null || slot.Disabled || slot.Lock) continue;
                if (fillEmptyOnly && slot.HasItem) continue;

                for (int i = 0; i < pool.Count; i++)
                {
                    ItemEntity it = pool[i];
                    if (claimed.Contains(it)) continue;
                    if (!CanUnitLegallyEquipItem(caps.Unit, slot, it)) continue;

                    float sc = (slotKind == "Armor")
                        ? ScoreArmor(caps, it)
                        : ScoreAccessory(caps, it, slotKind);
                    if (sc <= 0f) continue;

                    cands.Add(new EquipCandidate
                    {
                        Caps = caps,
                        Slot = slot,
                        Item = it,
                        Score = sc,
                        RolePriority = caps.RolePriority
                    });
                }
            }

            return ApplyHungarianCandidates(cands, slotKind, claimed);
        }

        private static int ApplyHungarianCandidates(List<EquipCandidate> cands, string label, HashSet<ItemEntity> claimed)
        {
            if (cands == null || cands.Count == 0) return 0;

            cands.Sort(delegate(EquipCandidate a, EquipCandidate b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return b.RolePriority.CompareTo(a.RolePriority);
            });

            ReorderCandidatesByHungarian(
                cands,
                delegate(EquipCandidate c) { return c.Slot; },
                delegate(EquipCandidate c) { return c.Item; },
                delegate(EquipCandidate c) { return c.Score; },
                delegate(EquipCandidate c) { return c.RolePriority; });

            HashSet<ItemSlot> filledSlots = new HashSet<ItemSlot>();
            int equipped = 0;

            for (int i = 0; i < cands.Count; i++)
            {
                EquipCandidate c = cands[i];
                if (filledSlots.Contains(c.Slot)) continue;
                if (claimed.Contains(c.Item)) continue;
                if (c.Item.HoldingSlot != null) continue;

                if (TrySafeEquip(c.Slot, c.Item))
                {
                    filledSlots.Add(c.Slot);
                    claimed.Add(c.Item);
                    RecordItemDescriptors(c.Caps, c.Item);
                    equipped++;
                    string itemName = !string.IsNullOrEmpty(c.Item.Name) ? c.Item.Name : (c.Item.Blueprint != null ? c.Item.Blueprint.name : "?");
                    AddLog(string.Format("{0} [{1}] <= {2} (score {3:F1})", c.Caps.Unit.CharacterName, label, itemName, c.Score));
                }
            }
            return equipped;
        }

        private static bool TrySafeEquip(ItemSlot slot, ItemEntity item)
        {
            if (slot == null || item == null) return false;
            try
            {
                // If item is stacked (Count > 1, e.g. ToyBox stacked copies), split off 1 cleanly!
                ItemEntity toInsert = item;
                if (item.Count > 1 && item.IsStackable)
                {
                    toInsert = item.Split(1);
                    if (toInsert == null) return false;
                }
                if (!slot.CanInsertItem(toInsert, false)) return false;
                return slot.InsertItem(toInsert);
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null) Main.ModEntry.Logger.Warning("[AutoEquip] TrySafeEquip failed: " + ex.Message);
                return false;
            }
        }

        // =========================================================================
        // 6. HUNGARIAN (KUHN-MUNKRES) CONNECTED-COMPONENT GLOBAL OPTIMAL SOLVER
        // =========================================================================
        public static int[] SolveMaxWeightAssignment(double[] w, int n, int m)
        {
            int[] p = new int[m + 1];
            int[] way = new int[m + 1];
            double[] u = new double[n + 1];
            double[] v = new double[m + 1];

            for (int i = 1; i <= n; i++)
            {
                p[0] = i;
                int j0 = 0;
                double[] minv = new double[m + 1];
                bool[] used = new bool[m + 1];
                for (int j = 1; j <= m; j++) minv[j] = 1e30;

                do
                {
                    used[j0] = true;
                    int i0 = p[j0];
                    int j1 = 0;
                    double delta = 1e30;
                    int rowOffset = (i0 - 1) * m;

                    for (int j = 1; j <= m; j++)
                    {
                        if (used[j]) continue;
                        double cur = -w[rowOffset + j - 1] - u[i0] - v[j];
                        if (cur < minv[j])
                        {
                            minv[j] = cur;
                            way[j] = j0;
                        }
                        if (minv[j] < delta)
                        {
                            delta = minv[j];
                            j1 = j;
                        }
                    }

                    for (int j = 0; j <= m; j++)
                    {
                        if (used[j])
                        {
                            u[p[j]] += delta;
                            v[j] -= delta;
                        }
                        else
                        {
                            minv[j] -= delta;
                        }
                    }
                    j0 = j1;
                } while (p[j0] != 0);

                do
                {
                    int j1 = way[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                } while (j0 != 0);
            }

            return p;
        }

        public static void ReorderCandidatesByHungarian<TCandidate>(
            List<TCandidate> candidates,
            Func<TCandidate, object> getSlotKey,
            Func<TCandidate, object> getItemKey,
            Func<TCandidate, float> getScore,
            Func<TCandidate, int> getRolePriority)
        {
            if (candidates == null || candidates.Count <= 1) return;

            try
            {
                int count = candidates.Count;
                Dictionary<object, int> slotToId = new Dictionary<object, int>();
                Dictionary<object, int> itemToId = new Dictionary<object, int>();
                List<List<int>> slotEdges = new List<List<int>>();
                List<List<int>> itemEdges = new List<List<int>>();

                int[] candSlot = new int[count];
                int[] candItem = new int[count];
                double[] candWeight = new double[count];
                bool[] candEligible = new bool[count];

                for (int i = 0; i < count; i++)
                {
                    TCandidate c = candidates[i];
                    float sc = getScore(c);
                    if (float.IsNaN(sc) || float.IsInfinity(sc) || sc <= 0f) continue;

                    object sk = getSlotKey(c);
                    object ik = getItemKey(c);
                    if (sk == null || ik == null) continue;

                    int sid;
                    if (!slotToId.TryGetValue(sk, out sid))
                    {
                        sid = slotToId.Count;
                        slotToId[sk] = sid;
                        slotEdges.Add(new List<int>());
                    }

                    int iid;
                    if (!itemToId.TryGetValue(ik, out iid))
                    {
                        iid = itemToId.Count;
                        itemToId[ik] = iid;
                        itemEdges.Add(new List<int>());
                    }

                    candSlot[i] = sid;
                    candItem[i] = iid;
                    candWeight[i] = (double)sc + getRolePriority(c) * 0.001;
                    candEligible[i] = true;
                    slotEdges[sid].Add(i);
                    itemEdges[iid].Add(i);
                }

                int totalSlots = slotToId.Count;
                int totalItems = itemToId.Count;
                if (totalSlots <= 1 || totalItems == 0) return;

                bool[] visitedSlot = new bool[totalSlots];
                bool[] visitedItem = new bool[totalItems];
                bool[] isOptimalPick = new bool[count];
                int optimalCount = 0;

                int[] localSlotMap = new int[totalSlots];
                int[] localItemMap = new int[totalItems];

                for (int startSlot = 0; startSlot < totalSlots; startSlot++)
                {
                    if (visitedSlot[startSlot]) continue;

                    List<int> compSlots = new List<int>();
                    List<int> compItems = new List<int>();
                    List<int> compCands = new List<int>();

                    Queue<int> qSlots = new Queue<int>();
                    Queue<int> qItems = new Queue<int>();
                    visitedSlot[startSlot] = true;
                    qSlots.Enqueue(startSlot);

                    while (qSlots.Count > 0 || qItems.Count > 0)
                    {
                        while (qSlots.Count > 0)
                        {
                            int s = qSlots.Dequeue();
                            localSlotMap[s] = compSlots.Count;
                            compSlots.Add(s);
                            List<int> edges = slotEdges[s];
                            for (int e = 0; e < edges.Count; e++)
                            {
                                int ci = edges[e];
                                compCands.Add(ci);
                                int it = candItem[ci];
                                if (!visitedItem[it])
                                {
                                    visitedItem[it] = true;
                                    qItems.Enqueue(it);
                                }
                            }
                        }
                        while (qItems.Count > 0)
                        {
                            int it = qItems.Dequeue();
                            localItemMap[it] = compItems.Count;
                            compItems.Add(it);
                            List<int> edges = itemEdges[it];
                            for (int e = 0; e < edges.Count; e++)
                            {
                                int ci = edges[e];
                                int s = candSlot[ci];
                                if (!visitedSlot[s])
                                {
                                    visitedSlot[s] = true;
                                    qSlots.Enqueue(s);
                                }
                            }
                        }
                    }

                    int n = compSlots.Count;
                    int k = compItems.Count;
                    if (n == 0 || k == 0) continue;

                    if (n == 1)
                    {
                        int bestCi = -1;
                        double bestW = -1.0;
                        for (int e = 0; e < compCands.Count; e++)
                        {
                            int ci = compCands[e];
                            if (candWeight[ci] > bestW)
                            {
                                bestW = candWeight[ci];
                                bestCi = ci;
                            }
                        }
                        if (bestCi >= 0)
                        {
                            isOptimalPick[bestCi] = true;
                            optimalCount++;
                        }
                        continue;
                    }

                    int m = k + n;
                    if (n > 256 || m > 4096) continue;

                    double[] w = new double[n * m];
                    int[] pick = new int[n * m];
                    for (int r = 0; r < n; r++)
                    {
                        int rowBase = r * m;
                        for (int cIdx = 0; cIdx < k; cIdx++) w[rowBase + cIdx] = -1e9;
                    }

                    for (int e = 0; e < compCands.Count; e++)
                    {
                        int ci = compCands[e];
                        int r = localSlotMap[candSlot[ci]];
                        int cIdx = localItemMap[candItem[ci]];
                        int cell = r * m + cIdx;
                        if (candWeight[ci] > w[cell])
                        {
                            w[cell] = candWeight[ci];
                            pick[cell] = ci + 1;
                        }
                    }

                    int[] match = SolveMaxWeightAssignment(w, n, m);
                    for (int j = 1; j <= k; j++)
                    {
                        int matchedRow = match[j];
                        if (matchedRow <= 0) continue;
                        int ci = pick[(matchedRow - 1) * m + (j - 1)] - 1;
                        if (ci >= 0 && candEligible[ci])
                        {
                            isOptimalPick[ci] = true;
                            optimalCount++;
                        }
                    }
                }

                if (optimalCount == 0) return;

                List<TCandidate> reordered = new List<TCandidate>(count);
                for (int i = 0; i < count; i++) if (isOptimalPick[i]) reordered.Add(candidates[i]);
                for (int i = 0; i < count; i++) if (!isOptimalPick[i]) reordered.Add(candidates[i]);
                candidates.Clear();
                candidates.AddRange(reordered);
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null) Main.ModEntry.Logger.Warning("[AutoEquip] Hungarian fallback: " + ex.Message);
            }
        }

        // =========================================================================
        // 7. READ-ONLY DIAGNOSTIC REPORT EXPORTER
        // =========================================================================
        public static bool ExportDiagnosticReport(out string summaryEn, out string summaryZh)
        {
            summaryEn = "";
            summaryZh = "";
            try
            {
                if (!Game.HasInstance || Game.Instance.Player == null)
                {
                    summaryEn = "Load a save game first to export diagnostics.";
                    summaryZh = "请先读取存档后再导出诊断报告。";
                    return false;
                }

                string dir = Path.Combine(_modPath, "Builds");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string outPath = Path.Combine(dir, "AutoLevelUpPro_Diagnostics.txt");

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("=== AutoLevelUpPro WOTR Read-Only Diagnostic Report ===");
                sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Version: " + (Main.ModEntry != null && Main.ModEntry.Info != null ? Main.ModEntry.Info.Version : "unknown"));
                sb.AppendLine("DB: " + (LastLoadStatus ?? "(unloaded)"));
                if (Main.Settings != null)
                {
                    Dictionary<WeaponCategory, HashSet<WeaponCategory>> wfpPeers = GetLocalWfpGroupPeers();
                    sb.AppendLine(string.Format("Settings: EquipMC={0}, EquipBench={1}, FillEmpty={2}, AssumeBuffs={3}, EquipSet2={4}, WeaponGroupFocus={5} (Active={6}, WFPDetected={7}, LocalGroupsJson={8})",
                        Main.Settings.EquipIncludeMainCharacter,
                        Main.Settings.EquipIncludeBench,
                        Main.Settings.EquipFillEmptyOnly,
                        Main.Settings.EquipAssumePartyBuffs,
                        Main.Settings.EquipSecondaryWeaponSet,
                        Main.Settings.EquipWeaponGroupFocusMode ?? "Auto",
                        IsWeaponGroupFocusActive(),
                        IsWeaponFocusPlusDetected(),
                        wfpPeers != null && wfpPeers.Count > 0));
                }

                List<ItemEntity> pool = GatherAvailablePool();
                sb.AppendLine("Stash Equippable Pool Count: " + pool.Count + " | CapitalPartyMode=" + Game.Instance.Player.CapitalPartyMode);
                sb.AppendLine();

                List<UnitEntityData> roster = LevelUpEngine.GetAllManageableUnits();
                sb.AppendLine(string.Format("=== Manageable Roster ({0} units) ===", roster.Count));
                for (int i = 0; i < roster.Count; i++)
                {
                    UnitEntityData u = roster[i];
                    if (u == null) continue;
                    UnitCapabilities caps = BuildUnitCapabilities(u);
                    bool isActive = Game.Instance.Player.PartyAndPets != null && Game.Instance.Player.PartyAndPets.Contains(u);
                    bool undetectable = u.Descriptor != null && u.Descriptor.Alignment != null && u.Descriptor.Alignment.Undetectable;

                    sb.AppendLine(string.Format("[{0}] {1} ({2}, IsMC={3}, IsPet={4}, Lv={5}, MR={6}, Poly={7}, Undetectable={8})",
                        i + 1, u.CharacterName, isActive ? "ACTIVE" : "BENCH",
                        LevelUpEngine.IsRealMainCharacter(u), u.IsPet,
                        u.Progression != null ? u.Progression.CharacterLevel : 0,
                        u.Progression != null ? u.Progression.MythicLevel : 0,
                        caps.IsPolymorphed, undetectable));

                    sb.AppendLine(string.Format("    Build={0} | ArmorMode={1} (WantsNoArmor={2}, UnarmoredDef={3}, Archmage={4}, AF_L/M/H={5}/{6}/{7} MythicAF={8})",
                        caps.MatchedBuild != null ? caps.MatchedBuild.Id : "(fallback)",
                        caps.ResolvedArmorMode, caps.WantsNoArmor, caps.HasUnarmoredDefense, caps.HasArchmageArmor,
                        caps.HasArmorFocusLight, caps.HasArmorFocusMedium, caps.HasArmorFocusHeavy, caps.HasMythicArmorFocus));

                    List<string> focusList = new List<string>();
                    foreach (WeaponCategory wc in caps.FocusedWeapons) focusList.Add(wc.ToString());
                    string fgStr = caps.FocusedWeaponGroups == (WeaponFighterGroupFlags)0 ? "None" : caps.FocusedWeaponGroups.ToString();
                    if (caps.FocusedGroupCategories.Count > 0)
                    {
                        List<string> gcList = new List<string>();
                        foreach (WeaponCategory gc in caps.FocusedGroupCategories) gcList.Add(gc.ToString());
                        fgStr = "LocalGroups(" + gcList.Count + ")";
                    }
                    sb.AppendLine(string.Format("    WeaponStyle={0} | Arcane={1} | PureCaster={2} | TWF={3} | ShieldBash={4} | WT={5} | Focus=[{6}] | FocusGroups=[{7}]",
                        caps.ResolvedWeaponStyle, caps.HasArcaneSpellbook, caps.IsPureCaster,
                        caps.HasTwoWeaponFighting, caps.HasShieldBash, caps.HasWeaponTraining,
                        string.Join(",", focusList.ToArray()),
                        fgStr));

                    if (u.Body != null)
                    {
                        List<string> eq = new List<string>();
                        if (!u.IsPet && u.Body.HandsEquipmentSets != null)
                        {
                            int maxSets = Math.Min(2, u.Body.HandsEquipmentSets.Count);
                            for (int h = 0; h < maxSets; h++)
                            {
                                HandsEquipmentSet hs = u.Body.HandsEquipmentSets[h];
                                if (hs == null) continue;
                                if (hs.PrimaryHand != null && hs.PrimaryHand.HasItem) eq.Add("W" + (h + 1) + "P=" + hs.PrimaryHand.MaybeItem.Name);
                                if (hs.SecondaryHand != null && hs.SecondaryHand.HasItem) eq.Add("W" + (h + 1) + "S=" + hs.SecondaryHand.MaybeItem.Name);
                            }
                        }
                        AppendSlotInfo(eq, "Armor", u.Body.Armor);
                        AppendSlotInfo(eq, "Belt", u.Body.Belt);
                        AppendSlotInfo(eq, "Head", u.Body.Head);
                        AppendSlotInfo(eq, "Glasses", u.Body.Glasses);
                        AppendSlotInfo(eq, "Neck", u.Body.Neck);
                        AppendSlotInfo(eq, "Shoulders", u.Body.Shoulders);
                        AppendSlotInfo(eq, "Wrist", u.Body.Wrist);
                        AppendSlotInfo(eq, "Gloves", u.Body.Gloves);
                        AppendSlotInfo(eq, "Shirt", u.Body.Shirt);
                        AppendSlotInfo(eq, "Feet", u.Body.Feet);
                        AppendSlotInfo(eq, "Ring1", u.Body.Ring1);
                        AppendSlotInfo(eq, "Ring2", u.Body.Ring2);
                        sb.AppendLine("    Equipped: " + (eq.Count > 0 ? string.Join(" | ", eq.ToArray()) : "(none)"));
                    }
                }

                sb.AppendLine();
                sb.AppendLine(string.Format("=== Recent Auto-Equip Logs ({0}) ===", _recentLogs.Count));
                for (int i = 0; i < _recentLogs.Count; i++) sb.AppendLine("  " + _recentLogs[i]);

                sb.AppendLine();
                sb.AppendLine(string.Format("=== Recent Auto-Level Logs ({0}) ===", LevelUpEngine.RecentLogs.Count));
                for (int i = 0; i < LevelUpEngine.RecentLogs.Count; i++) sb.AppendLine("  " + LevelUpEngine.RecentLogs[i]);

                File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
                summaryEn = "Saved read-only diagnostics to: " + outPath;
                summaryZh = "已导出只读诊断报告至：" + outPath;
                return true;
            }
            catch (Exception ex)
            {
                summaryEn = "Diagnostic export failed: " + ex.Message;
                summaryZh = "诊断报告导出失败：" + ex.Message;
                return false;
            }
        }

        private static void AppendSlotInfo(List<string> list, string name, ItemSlot slot)
        {
            if (slot != null && slot.HasItem && slot.MaybeItem != null)
            {
                list.Add(name + "=" + slot.MaybeItem.Name);
            }
        }
    }
}

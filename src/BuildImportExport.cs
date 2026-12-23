using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Newtonsoft.Json;
using UnityEngine;

namespace AutoLevelUpPro
{
    public class ImportedBuildBinding
    {
        public string TargetKey;      // "MC", "Seelah", ..., "Unit:<unitKey>", "Pet:All"
        public string TargetLabel;
        public BuildProfile Profile;
        public string SourceFormat;   // "ALUP1", "Text", "Json", "Export"
        public string ImportedAt;
    }

    public class ImportedBuildsFile
    {
        public string Version = "1.1.0";
        public List<ImportedBuildBinding> Bindings = new List<ImportedBuildBinding>();
    }

    public class UnresolvedTokenInfo
    {
        public string Location;       // e.g. "Lv.5", "MR.2", "Spells"
        public string RawToken;
        public List<string> Suggestions = new List<string>();
    }

    public class ImportPreviewResult
    {
        public bool Success;
        public string SourceFormat;   // "ALUP1", "Text", "Json"
        public string ErrorEn;
        public string ErrorZh;
        public BuildProfile Profile;
        public string SuggestedTargetKey;
        public int NormalLevelCount;
        public int MythicLevelCount;
        public int ResolvedCount;
        public int UnresolvedCount;
        public List<UnresolvedTokenInfo> UnresolvedItems = new List<UnresolvedTokenInfo>();
        public string ShareCode;
    }

    // Compact wire format for ALUP1: share codes (compatible with docs/index.html)
    public class SharePayloadV1
    {
        public int v = 1;
        public string id;
        public string n;
        public string nz;
        public string t;
        public string r;
        public List<string> a;
        public List<string> sk;
        public Dictionary<string, List<object>> nl;
        public Dictionary<string, List<object>> ml;
        public List<string> pf;
        public List<string> ps;
    }

    public static class ImportedBuildsManager
    {
        private static string _modPath;
        private static string _importedPath;
        private static List<ImportedBuildBinding> _bindings = new List<ImportedBuildBinding>();
        public static string LastStatus { get; private set; }

        public static void Initialize(string modPath)
        {
            _modPath = modPath;
            _importedPath = Path.Combine(Path.Combine(modPath, "Builds"), "imported_builds.json");
            Reload();
        }

        public static string GetModPath()
        {
            return _modPath ?? "";
        }

        public static string GetImportTextFilePath()
        {
            if (string.IsNullOrEmpty(_modPath)) return "";
            return Path.Combine(Path.Combine(_modPath, "Builds"), "import.txt");
        }

        public static string GetExportsDirectory()
        {
            if (string.IsNullOrEmpty(_modPath)) return "";
            return Path.Combine(Path.Combine(_modPath, "Builds"), "Exports");
        }

        public static void Reload()
        {
            List<ImportedBuildBinding> loaded = new List<ImportedBuildBinding>();
            try
            {
                if (!string.IsNullOrEmpty(_importedPath) && File.Exists(_importedPath))
                {
                    string json = File.ReadAllText(_importedPath, Encoding.UTF8);
                    ImportedBuildsFile file = JsonConvert.DeserializeObject<ImportedBuildsFile>(json);
                    if (file != null && file.Bindings != null)
                    {
                        for (int i = 0; i < file.Bindings.Count; i++)
                        {
                            ImportedBuildBinding b = file.Bindings[i];
                            if (b == null || string.IsNullOrEmpty(b.TargetKey) || b.Profile == null) continue;
                            BuildMatcher.NormalizeProfile(b.Profile);
                            loaded.Add(b);
                        }
                    }
                }
                LastStatus = "Custom builds: " + loaded.Count;
            }
            catch (Exception ex)
            {
                LastStatus = "Custom builds load error: " + ex.Message;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load imported_builds.json: " + ex.Message);
                }
            }
            _bindings = loaded;
        }

        public static void Save()
        {
            try
            {
                if (string.IsNullOrEmpty(_importedPath)) return;
                string dir = Path.GetDirectoryName(_importedPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                ImportedBuildsFile file = new ImportedBuildsFile();
                file.Version = "1.1.0";
                file.Bindings = _bindings ?? new List<ImportedBuildBinding>();
                string json = JsonConvert.SerializeObject(file, Formatting.Indented);
                File.WriteAllText(_importedPath, json, Encoding.UTF8);
                LastStatus = "Custom builds: " + file.Bindings.Count;
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to save imported_builds.json: " + ex.Message);
                }
            }
        }

        public static List<ImportedBuildBinding> GetAllBindings()
        {
            return _bindings ?? new List<ImportedBuildBinding>();
        }

        public static ImportedBuildBinding FindBinding(string targetKey)
        {
            if (string.IsNullOrEmpty(targetKey) || _bindings == null) return null;
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (string.Equals(_bindings[i].TargetKey, targetKey, StringComparison.OrdinalIgnoreCase))
                {
                    return _bindings[i];
                }
            }
            return null;
        }

        public static void SetBinding(string targetKey, string targetLabel, BuildProfile profile, string sourceFormat)
        {
            if (string.IsNullOrEmpty(targetKey) || profile == null) return;
            BuildMatcher.NormalizeProfile(profile);
            profile.PresetSlot = "Custom";
            if (string.IsNullOrEmpty(profile.Id))
            {
                profile.Id = "custom_" + targetKey.Replace(":", "_").ToLowerInvariant();
            }
            if (string.IsNullOrEmpty(profile.NameEn))
            {
                profile.NameEn = "Custom Build (" + targetKey + ")";
            }
            if (string.IsNullOrEmpty(profile.NameZh))
            {
                profile.NameZh = profile.NameEn;
            }

            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_bindings[i].TargetKey, targetKey, StringComparison.OrdinalIgnoreCase))
                {
                    _bindings.RemoveAt(i);
                }
            }

            ImportedBuildBinding binding = new ImportedBuildBinding();
            binding.TargetKey = targetKey;
            binding.TargetLabel = !string.IsNullOrEmpty(targetLabel) ? targetLabel : targetKey;
            binding.Profile = profile;
            binding.SourceFormat = sourceFormat ?? "Text";
            binding.ImportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            _bindings.Add(binding);
            Save();
        }

        public static bool RemoveBinding(string targetKey)
        {
            if (string.IsNullOrEmpty(targetKey) || _bindings == null) return false;
            bool removed = false;
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_bindings[i].TargetKey, targetKey, StringComparison.OrdinalIgnoreCase))
                {
                    _bindings.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed) Save();
            return removed;
        }

        public static BuildProfile GetOverrideForUnit(UnitEntityData unit)
        {
            if (unit == null || _bindings == null || _bindings.Count == 0) return null;

            // 1. Exact per-unit override ("Unit:<unitKey>") — works for MC, companions, mercs, specific pets
            string unitKey = LevelUpEngine.GetUnitIdentifierKey(unit);
            if (!string.IsNullOrEmpty(unitKey))
            {
                ImportedBuildBinding exact = FindBinding("Unit:" + unitKey);
                if (exact != null && exact.Profile != null) return exact.Profile;
            }

            // 2. Main Character ("MC")
            if (LevelUpEngine.IsRealMainCharacter(unit))
            {
                ImportedBuildBinding mc = FindBinding("MC");
                if (mc != null && mc.Profile != null) return mc.Profile;
                return null;
            }

            // 3. Story Companion by CompanionKey (e.g. "Seelah", "Camellia", ...)
            if (!unit.IsPet)
            {
                string compKey = BuildMatcher.FindCompanionKeyForUnit(unit);
                if (!string.IsNullOrEmpty(compKey))
                {
                    ImportedBuildBinding comp = FindBinding(compKey);
                    if (comp != null && comp.Profile != null) return comp.Profile;
                }
            }

            // 4. Global Pet override ("Pet:All")
            if (unit.IsPet)
            {
                ImportedBuildBinding petAll = FindBinding("Pet:All");
                if (petAll != null && petAll.Profile != null) return petAll.Profile;
            }

            return null;
        }
    }

    public static class BuildImportExport
    {
        private const string SharePrefix = "ALUP1:";

        private static readonly Dictionary<string, string> ParamAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Weapons (ZH + common aliases -> WeaponCategory enum name)
            { "弯刀", "Scimitar" }, { "长弓", "Longbow" }, { "短弓", "Shortbow" },
            { "斩矛", "Glaive" }, { "大砍刀", "Fauchard" }, { "长镰刀", "Fauchard" }, { "钩镰枪", "Fauchard" },
            { "巨斧", "Greataxe" }, { "巨剑", "Greatsword" }, { "大弯刀", "Falchion" }, { "偃月刀", "Falchion" },
            { "长剑", "Longsword" }, { "刺剑", "Rapier" }, { "细剑", "Rapier" },
            { "破甲剑", "Estoc" }, { "决斗剑", "DuelingSword" }, { "重剑", "BastardSword" }, { "手半剑", "BastardSword" },
            { "精灵曲刃", "ElvenCurvedBlade" }, { "曲刃", "ElvenCurvedBlade" },
            { "匕首", "Dagger" }, { "库克里", "Kukri" }, { "库克里弯刀", "Kukri" }, { "狗腿刀", "Kukri" },
            { "短剑", "Shortsword" }, { "飞斧", "ThrowingAxe" }, { "投斧", "ThrowingAxe" },
            { "手斧", "Handaxe" }, { "战斧", "Battleaxe" }, { "矮人战斧", "DwarvenWaraxe" },
            { "侏儒钩锤", "HookedHammer" }, { "侏儒勾锤", "HookedHammer" }, { "钩锤", "HookedHammer" },
            { "长柄斧", "Bardiche" }, { "大斧", "Bardiche" }, { "巨镰", "Scythe" }, { "镰刀", "Sickle" },
            { "碎地锤", "EarthBreaker" }, { "战锤", "Warhammer" }, { "连枷", "Flail" }, { "重连枷", "HeavyFlail" },
            { "木棍", "Quarterstaff" }, { "法杖", "Quarterstaff" }, { "长棍", "Quarterstaff" },
            { "长矛", "Longspear" }, { "矛", "Spear" }, { "短矛", "Shortspear" }, { "三叉戟", "Trident" },
            { "短曲剑", "Falcata" }, { "星刃", "Starknife" }, { "锯齿马刀", "SawtoothSabre" },
            { "轻弩", "LightCrossbow" }, { "重弩", "HeavyCrossbow" }, { "飞镖", "Dart" },
            { "标枪", "Javelin" }, { "投石杖", "SlingStaff" }, { "徒手", "UnarmedStrike" }, { "徒手打击", "UnarmedStrike" },
            { "啃咬", "Bite" }, { "爪击", "Claw" }, { "顶撞", "Gore" }, { "挥击", "Slam" },
            { "尾击", "Tail" }, { "蹄踏", "Hoof" }, { "射线", "Ray" }, { "射线法术", "Ray" },
            { "接触", "Touch" }, { "接触法术", "Touch" }, { "念动力冲击", "KineticBlast" }, { "炸弹", "Bomb" },
            { "轻盾", "WeaponLightShield" }, { "重盾", "WeaponHeavyShield" },
            { "尖刺轻盾", "SpikedLightShield" }, { "尖刺重盾", "SpikedHeavyShield" },
            { "叉", "Sai" }, { "短镰", "Kama" }, { "双节棍", "Nunchaku" },
            { "木棒", "Club" }, { "巨木棒", "Greatclub" }, { "轻钉头锤", "LightMace" }, { "重钉头锤", "HeavyMace" },
            { "轻锤", "LightHammer" }, { "轻镐", "LightPick" }, { "重镐", "HeavyPick" }, { "拳刃", "PunchingDagger" },
            { "双头剑", "DoubleSword" }, { "双头斧", "DoubleAxe" }, { "矮人双头矛斧", "Urgrosh" },
            { "长柄手斧", "Tongi" }, { "手里剑", "Shuriken" },
            // English multi-word aliases
            { "Gnome Hooked Hammer", "HookedHammer" }, { "Throwing Axe", "ThrowingAxe" },
            { "Elven Curved Blade", "ElvenCurvedBlade" }, { "Bastard Sword", "BastardSword" },
            { "Dueling Sword", "DuelingSword" }, { "Dwarven Waraxe", "DwarvenWaraxe" },
            { "Earth Breaker", "EarthBreaker" }, { "Heavy Flail", "HeavyFlail" },
            { "Sawtooth Sabre", "SawtoothSabre" }, { "Unarmed Strike", "UnarmedStrike" },
            { "Light Crossbow", "LightCrossbow" }, { "Heavy Crossbow", "HeavyCrossbow" },
            { "Light Shield", "WeaponLightShield" }, { "Heavy Shield", "WeaponHeavyShield" },
            { "Spiked Light Shield", "SpikedLightShield" }, { "Spiked Heavy Shield", "SpikedHeavyShield" },
            // Spell Schools (ZH -> SpellSchool enum name)
            { "防护", "Abjuration" }, { "防护系", "Abjuration" },
            { "咒法", "Conjuration" }, { "咒法系", "Conjuration" },
            { "预言", "Divination" }, { "预言系", "Divination" },
            { "惑控", "Enchantment" }, { "惑控系", "Enchantment" },
            { "塑能", "Evocation" }, { "塑能系", "Evocation" },
            { "幻术", "Illusion" }, { "幻术系", "Illusion" },
            { "死灵", "Necromancy" }, { "死灵系", "Necromancy" },
            { "变化", "Transmutation" }, { "变化系", "Transmutation" }
        };

        private static readonly Dictionary<string, string> CompanionTargetAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "mc", "MC" }, { "main", "MC" }, { "pc", "MC" }, { "player", "MC" }, { "主角", "MC" }, { "指挥官", "MC" },
            { "seelah", "Seelah" }, { "席拉", "Seelah" },
            { "camellia", "Camellia" }, { "科米丽雅", "Camellia" }, { "柯米莉亚", "Camellia" },
            { "lann", "Lann" }, { "兰恩", "Lann" },
            { "wenduag", "Wenduag" }, { "雯朵格", "Wenduag" }, { "温杜阿格", "Wenduag" },
            { "woljif", "Woljif" }, { "沃尔吉夫", "Woljif" },
            { "ember", "Ember" }, { "小烬", "Ember" }, { "余烬", "Ember" },
            { "nenio", "Nenio" }, { "聂纽", "Nenio" }, { "涅纽", "Nenio" },
            { "daeran", "Daeran" }, { "岱兰", "Daeran" }, { "戴兰", "Daeran" },
            { "sosiel", "Sosiel" }, { "索希尔", "Sosiel" },
            { "regill", "Regill" }, { "雷吉尔", "Regill" },
            { "arueshalae", "Arueshalae" }, { "爱露莎蕾", "Arueshalae" }, { "阿鲁夏拉", "Arueshalae" },
            { "evilarueshalae", "EvilArueshalae" }, { "堕落爱露莎蕾", "EvilArueshalae" },
            { "greybor", "Greybor" }, { "葛雷博", "Greybor" }, { "格雷伯", "Greybor" },
            { "ulbrig", "Ulbrig" }, { "乌布里格", "Ulbrig" }, { "乌布里", "Ulbrig" },
            { "trever", "Trever" }, { "特雷弗", "Trever" },
            { "galfrey", "Galfrey" }, { "女王", "Galfrey" }, { "加尔弗雷", "Galfrey" },
            { "staunton", "Staunton" }, { "斯陶顿", "Staunton" },
            { "delamere", "Delamere" }, { "德拉米尔", "Delamere" },
            { "ciar", "Ciar" }, { "希亚尔", "Ciar" },
            { "kestoglyr", "Kestoglyr" }, { "凯斯托格里尔", "Kestoglyr" },
            { "pet", "Pet:All" }, { "pets", "Pet:All" }, { "宠物", "Pet:All" }, { "动物伙伴", "Pet:All" }
        };

        public static bool TryMapParamAlias(string rawParam, out string canonical)
        {
            canonical = rawParam;
            if (string.IsNullOrEmpty(rawParam)) return false;
            string trimmed = rawParam.Trim();
            string found;
            if (ParamAliases.TryGetValue(trimmed, out found))
            {
                canonical = found;
                return true;
            }
            // Check direct enum match for WeaponCategory / SpellSchool
            try
            {
                string compact = trimmed.Replace(" ", "").Replace("-", "");
                if (Enum.IsDefined(typeof(WeaponCategory), compact))
                {
                    canonical = compact;
                    return true;
                }
                if (Enum.IsDefined(typeof(SpellSchool), compact))
                {
                    canonical = compact;
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        // ==================== 1. In-Game Unit Export ====================

        private class ExportedParamFeature
        {
            public string BlueprintGuid;
            public string FeatureName;
            public string ParamText;
            public int SourceLevel;
            public bool IsMythic;
            public bool Used;
        }

        public static BuildProfile ExportUnitToBuildProfile(UnitEntityData unit)
        {
            if (unit == null || unit.Progression == null) return null;

            BuildProfile profile = new BuildProfile();
            string compKey = BuildMatcher.FindCompanionKeyForUnit(unit);
            bool isMc = LevelUpEngine.IsRealMainCharacter(unit);
            string baseName = !string.IsNullOrEmpty(unit.CharacterName) ? unit.CharacterName : "Unit";
            profile.Id = "export_" + SanitizeId(isMc ? "mc" : (!string.IsNullOrEmpty(compKey) ? compKey : baseName));
            profile.CompanionKey = isMc ? "MC" : (compKey ?? "");
            profile.PresetSlot = "Custom";
            profile.NameEn = baseName + " (Exported Lv." + unit.Progression.CharacterLevel + " MR." + unit.Progression.MythicLevel + ")";
            profile.NameZh = baseName + "（导出 Lv." + unit.Progression.CharacterLevel + " MR." + unit.Progression.MythicLevel + "）";
            profile.SourceTag = "InGameExport";

            // 1. Collect archetypes per class from Progression.Classes
            Dictionary<string, string> classArchetypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (unit.Progression.Classes != null)
            {
                for (int i = 0; i < unit.Progression.Classes.Count; i++)
                {
                    ClassData cd = unit.Progression.Classes[i];
                    if (cd == null || cd.CharacterClass == null) continue;
                    string cg = BuildMatcher.GetBlueprintGuid(cd.CharacterClass);
                    if (cd.Archetypes != null && cd.Archetypes.Count > 0 && cd.Archetypes[0] != null)
                    {
                        classArchetypes[cg] = GetPreferredTokenName(cd.Archetypes[0]);
                    }
                }
            }

            // 2. Reconstruct NormalLevels and MythicLevels from ClassesOrder
            Dictionary<string, List<int>> classCharLevels = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> emittedArch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int normalLv = 0;
            int mythicLv = 0;

            if (unit.Progression.ClassesOrder != null)
            {
                for (int i = 0; i < unit.Progression.ClassesOrder.Count; i++)
                {
                    BlueprintCharacterClass cls = unit.Progression.ClassesOrder[i];
                    if (cls == null) continue;
                    string cg = BuildMatcher.GetBlueprintGuid(cls);
                    string clsToken = GetPreferredTokenName(cls);

                    if (cls.IsMythic)
                    {
                        mythicLv++;
                        LevelStepPlan step = new LevelStepPlan();
                        step.Class = clsToken;
                        profile.MythicLevels[mythicLv] = step;
                    }
                    else
                    {
                        normalLv++;
                        LevelStepPlan step = new LevelStepPlan();
                        step.Class = clsToken;
                        string archToken;
                        if (classArchetypes.TryGetValue(cg, out archToken) && !string.IsNullOrEmpty(archToken) && emittedArch.Add(cg))
                        {
                            step.Archetype = archToken;
                        }
                        profile.NormalLevels[normalLv] = step;

                        List<int> lvList;
                        if (!classCharLevels.TryGetValue(cg, out lvList))
                        {
                            lvList = new List<int>();
                            classCharLevels[cg] = lvList;
                        }
                        lvList.Add(normalLv);
                    }
                }
            }

            // Fallback if Mythic classes were not included in ClassesOrder
            if (mythicLv == 0 && unit.Progression.Classes != null)
            {
                List<ClassData> mythicClasses = new List<ClassData>();
                for (int i = 0; i < unit.Progression.Classes.Count; i++)
                {
                    ClassData cd = unit.Progression.Classes[i];
                    if (cd != null && cd.CharacterClass != null && cd.CharacterClass.IsMythic && cd.Level > 0)
                    {
                        mythicClasses.Add(cd);
                    }
                }
                // Order base MythicHero / MythicCompanion first, then specific Mythic Path
                mythicClasses.Sort(delegate(ClassData a, ClassData b)
                {
                    bool aBase = a.CharacterClass.name.IndexOf("MythicStarting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 a.CharacterClass.name.IndexOf("MythicCompanion", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool bBase = b.CharacterClass.name.IndexOf("MythicStarting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 b.CharacterClass.name.IndexOf("MythicCompanion", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (aBase != bBase) return aBase ? -1 : 1;
                    return string.Compare(a.CharacterClass.name, b.CharacterClass.name, StringComparison.OrdinalIgnoreCase);
                });
                for (int i = 0; i < mythicClasses.Count; i++)
                {
                    ClassData cd = mythicClasses[i];
                    string clsToken = GetPreferredTokenName(cd.CharacterClass);
                    for (int k = 0; k < cd.Level; k++)
                    {
                        mythicLv++;
                        LevelStepPlan step = new LevelStepPlan();
                        step.Class = clsToken;
                        profile.MythicLevels[mythicLv] = step;
                    }
                }
            }

            // 3. Collect parametrized Feature instances from Progression.Features
            List<ExportedParamFeature> paramPool = new List<ExportedParamFeature>();
            if (unit.Progression.Features != null)
            {
                foreach (Feature f in unit.Progression.Features.Enumerable)
                {
                    if (f == null || f.Blueprint == null || f.Param == null || f.Param.IsEmpty) continue;
                    string pText = FormatFeatureParam(f.Param);
                    if (string.IsNullOrEmpty(pText)) continue;
                    ExportedParamFeature epf = new ExportedParamFeature();
                    epf.BlueprintGuid = BuildMatcher.GetBlueprintGuid(f.Blueprint);
                    epf.FeatureName = GetPreferredTokenName(f.Blueprint);
                    epf.ParamText = pText;
                    epf.SourceLevel = f.SourceLevel;
                    epf.IsMythic = f.IsMythic;
                    epf.Used = false;
                    paramPool.Add(epf);
                }
            }

            // 4. Extract level-by-level Selections
            if (unit.Progression.Selections != null)
            {
                foreach (KeyValuePair<BlueprintFeatureSelection, FeatureSelectionData> kv in unit.Progression.Selections)
                {
                    BlueprintFeatureSelection selBp = kv.Key;
                    FeatureSelectionData selData = kv.Value;
                    if (selBp == null || selData == null || selData.SelectionsByLevel == null) continue;

                    bool isMythicSel = selData.IsMythic || selData.MythicSource != null;
                    string sourceClassGuid = null;
                    if (!isMythicSel && selData.Source.Blueprint != null)
                    {
                        BlueprintProgression srcProg = selData.Source.Blueprint as BlueprintProgression;
                        if (srcProg != null && srcProg.FirstClass != null)
                        {
                            string scg = BuildMatcher.GetBlueprintGuid(srcProg.FirstClass);
                            if (classCharLevels.ContainsKey(scg))
                            {
                                sourceClassGuid = scg;
                            }
                        }
                    }

                    foreach (KeyValuePair<int, List<BlueprintFeature>> lvKv in selData.SelectionsByLevel)
                    {
                        int rawLv = lvKv.Key;
                        List<BlueprintFeature> feats = lvKv.Value;
                        if (feats == null || feats.Count == 0) continue;

                        int mappedLv = rawLv;
                        if (!isMythicSel && !string.IsNullOrEmpty(sourceClassGuid))
                        {
                            List<int> lvList;
                            if (classCharLevels.TryGetValue(sourceClassGuid, out lvList) && rawLv >= 1 && rawLv <= lvList.Count)
                            {
                                mappedLv = lvList[rawLv - 1];
                            }
                        }
                        if (mappedLv < 1) mappedLv = 1;

                        Dictionary<int, LevelStepPlan> targetMap = isMythicSel ? profile.MythicLevels : profile.NormalLevels;
                        LevelStepPlan step;
                        if (!targetMap.TryGetValue(mappedLv, out step) || step == null)
                        {
                            step = new LevelStepPlan();
                            targetMap[mappedLv] = step;
                        }

                        for (int i = 0; i < feats.Count; i++)
                        {
                            BlueprintFeature feat = feats[i];
                            if (feat == null) continue;
                            // Skip intermediate container selections; BuildMatcher auto-peeks depth 3 into containers!
                            if (feat is BlueprintFeatureSelection) continue;

                            string fg = BuildMatcher.GetBlueprintGuid(feat);
                            string token = GetPreferredTokenName(feat);

                            if (feat is BlueprintParametrizedFeature)
                            {
                                ExportedParamFeature matchedParam = TakeParamFromPool(paramPool, fg, mappedLv, rawLv, isMythicSel);
                                if (matchedParam != null)
                                {
                                    token = token + "@" + matchedParam.ParamText;
                                }
                            }

                            if (!string.IsNullOrEmpty(token) && !step.Picks.Contains(token))
                            {
                                step.Picks.Add(token);
                            }
                        }
                    }
                }
            }

            // Add any remaining unused parametrized features (e.g. FinesseTraining / Loremaster Secrets) to PriorityFeatures
            for (int i = 0; i < paramPool.Count; i++)
            {
                if (!paramPool[i].Used)
                {
                    string tok = paramPool[i].FeatureName + "@" + paramPool[i].ParamText;
                    if (!profile.PriorityFeatures.Contains(tok))
                    {
                        profile.PriorityFeatures.Add(tok);
                    }
                }
            }

            // 5. Primary Attribute & Skills from unit.Stats
            if (unit.Stats != null)
            {
                StatType[] attrTypes = new StatType[]
                {
                    StatType.Strength, StatType.Dexterity, StatType.Constitution,
                    StatType.Intelligence, StatType.Wisdom, StatType.Charisma
                };
                StatType bestAttr = StatType.Strength;
                int bestAttrVal = -1;
                for (int i = 0; i < attrTypes.Length; i++)
                {
                    ModifiableValue st = unit.Stats.GetStat(attrTypes[i]);
                    if (st != null && st.BaseValue > bestAttrVal)
                    {
                        bestAttrVal = st.BaseValue;
                        bestAttr = attrTypes[i];
                    }
                }
                string attrShort = StatToShortCode(bestAttr);
                profile.Attributes.Add(attrShort);
                for (int lv = 4; lv <= normalLv; lv += 4)
                {
                    LevelStepPlan stPlan;
                    if (profile.NormalLevels.TryGetValue(lv, out stPlan) && stPlan != null && string.IsNullOrEmpty(stPlan.Stat))
                    {
                        stPlan.Stat = attrShort;
                    }
                }

                StatType[] skillTypes = new StatType[]
                {
                    StatType.SkillAthletics, StatType.SkillMobility, StatType.SkillThievery,
                    StatType.SkillStealth, StatType.SkillKnowledgeArcana, StatType.SkillKnowledgeWorld,
                    StatType.SkillLoreNature, StatType.SkillLoreReligion, StatType.SkillPerception,
                    StatType.SkillPersuasion, StatType.SkillUseMagicDevice
                };
                List<KeyValuePair<string, int>> rankedSkills = new List<KeyValuePair<string, int>>();
                for (int i = 0; i < skillTypes.Length; i++)
                {
                    ModifiableValue sk = unit.Stats.GetStat(skillTypes[i]);
                    if (sk != null && sk.BaseValue > 0)
                    {
                        rankedSkills.Add(new KeyValuePair<string, int>(SkillStatToToken(skillTypes[i]), sk.BaseValue));
                    }
                }
                rankedSkills.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
                {
                    return b.Value.CompareTo(a.Value);
                });
                for (int i = 0; i < rankedSkills.Count; i++)
                {
                    profile.Skills.Add(rankedSkills[i].Key);
                }
            }

            // 6. Known Spells from non-AllSpellsKnown spellbooks
            try
            {
                if (unit.Spellbooks != null)
                {
                    HashSet<string> seenSpells = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Spellbook sb in unit.Spellbooks)
                    {
                        if (sb == null || sb.Blueprint == null) continue;
                        if (sb.Blueprint.AllSpellsKnown) continue;
                        for (int spLv = 1; spLv <= 9; spLv++)
                        {
                            List<AbilityData> known = sb.GetKnownSpells(spLv);
                            if (known == null) continue;
                            for (int i = 0; i < known.Count; i++)
                            {
                                AbilityData ad = known[i];
                                if (ad == null || ad.Blueprint == null) continue;
                                string spTok = GetPreferredTokenName(ad.Blueprint);
                                if (!string.IsNullOrEmpty(spTok) && seenSpells.Add(spTok))
                                {
                                    profile.PrioritySpells.Add(spTok);
                                    if (profile.PrioritySpells.Count >= 48) break;
                                }
                            }
                            if (profile.PrioritySpells.Count >= 48) break;
                        }
                    }
                }
            }
            catch
            {
            }

            return profile;
        }

        public static bool ExportUnitAndCopy(
            UnitEntityData unit,
            out string shareCode,
            out string exportedPath,
            out string msgEn,
            out string msgZh)
        {
            shareCode = "";
            exportedPath = "";
            msgEn = "";
            msgZh = "";
            try
            {
                BuildProfile profile = ExportUnitToBuildProfile(unit);
                if (profile == null)
                {
                    msgEn = "Failed to export unit progression.";
                    msgZh = "导出角色加点失败。";
                    return false;
                }

                shareCode = EncodeShareCode(profile);
                try
                {
                    GUIUtility.systemCopyBuffer = shareCode;
                }
                catch
                {
                }

                string dir = ImportedBuildsManager.GetExportsDirectory();
                if (!string.IsNullOrEmpty(dir))
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string fileBase = !string.IsNullOrEmpty(profile.CompanionKey) ? profile.CompanionKey : (unit.CharacterName ?? "Unit");
                    string safeName = SanitizeId(fileBase);
                    string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    string txtPath = Path.Combine(dir, safeName + "_" + stamp + ".txt");
                    string jsonPath = Path.Combine(dir, safeName + "_" + stamp + ".json");

                    string plainText = FormatProfileAsPlainText(profile, shareCode);
                    File.WriteAllText(txtPath, plainText, Encoding.UTF8);
                    File.WriteAllText(jsonPath, JsonConvert.SerializeObject(profile, Formatting.Indented), Encoding.UTF8);
                    exportedPath = txtPath;
                }

                msgEn = string.Format("Exported {0} ({1} Lv, {2} MR)! ALUP1 share code copied to clipboard ({3} chars).",
                    unit.CharacterName, profile.NormalLevels.Count, profile.MythicLevels.Count, shareCode.Length);
                msgZh = string.Format("已导出 {0}（{1} 级普通 + {2} 级神话）！ALUP1 分享码已复制到剪贴板（{3} 字符），并已保存至 Builds/Exports/。",
                    unit.CharacterName, profile.NormalLevels.Count, profile.MythicLevels.Count, shareCode.Length);
                return true;
            }
            catch (Exception ex)
            {
                msgEn = "Export error: " + ex.Message;
                msgZh = "导出出错: " + ex.Message;
                return false;
            }
        }

        public static string FormatProfileAsPlainText(BuildProfile p, string shareCode)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Name: " + (p.NameEn ?? p.Id ?? "Custom Build"));
            if (!string.IsNullOrEmpty(p.CompanionKey)) sb.AppendLine("# Target: " + p.CompanionKey);
            if (!string.IsNullOrEmpty(p.Role)) sb.AppendLine("# Role: " + p.Role);
            if (p.Attributes != null && p.Attributes.Count > 0) sb.AppendLine("# Attr: " + string.Join(", ", p.Attributes.ToArray()));
            if (p.Skills != null && p.Skills.Count > 0) sb.AppendLine("# Skills: " + string.Join(", ", p.Skills.ToArray()));
            if (p.PrioritySpells != null && p.PrioritySpells.Count > 0) sb.AppendLine("# Spells: " + string.Join(", ", p.PrioritySpells.ToArray()));
            if (p.PriorityFeatures != null && p.PriorityFeatures.Count > 0) sb.AppendLine("# Priority: " + string.Join(", ", p.PriorityFeatures.ToArray()));
            sb.AppendLine();

            List<int> nKeys = new List<int>(p.NormalLevels.Keys);
            nKeys.Sort();
            for (int i = 0; i < nKeys.Count; i++)
            {
                int lv = nKeys[i];
                LevelStepPlan step = p.NormalLevels[lv];
                if (step == null) continue;
                string clsPart = step.Class ?? "";
                if (!string.IsNullOrEmpty(step.Archetype)) clsPart = clsPart + "(" + step.Archetype + ")";
                List<string> segs = new List<string>();
                if (!string.IsNullOrEmpty(clsPart)) segs.Add(clsPart);
                if (!string.IsNullOrEmpty(step.Stat)) segs.Add("+" + step.Stat);
                if (step.Picks != null && step.Picks.Count > 0) segs.Add(string.Join(", ", step.Picks.ToArray()));
                sb.AppendLine("Lv" + lv + ": " + string.Join(" | ", segs.ToArray()));
            }

            if (p.MythicLevels != null && p.MythicLevels.Count > 0)
            {
                sb.AppendLine();
                List<int> mKeys = new List<int>(p.MythicLevels.Keys);
                mKeys.Sort();
                for (int i = 0; i < mKeys.Count; i++)
                {
                    int mr = mKeys[i];
                    LevelStepPlan step = p.MythicLevels[mr];
                    if (step == null) continue;
                    List<string> segs = new List<string>();
                    if (!string.IsNullOrEmpty(step.Class)) segs.Add(step.Class);
                    if (step.Picks != null && step.Picks.Count > 0) segs.Add(string.Join(", ", step.Picks.ToArray()));
                    sb.AppendLine("MR" + mr + ": " + string.Join(" | ", segs.ToArray()));
                }
            }

            if (!string.IsNullOrEmpty(shareCode))
            {
                sb.AppendLine();
                sb.AppendLine("# ShareCode:");
                sb.AppendLine(shareCode);
            }
            return sb.ToString();
        }

        private static ExportedParamFeature TakeParamFromPool(List<ExportedParamFeature> pool, string bpGuid, int mappedLv, int rawLv, bool isMythic)
        {
            // Prefer exact SourceLevel & mythic match
            for (int i = 0; i < pool.Count; i++)
            {
                ExportedParamFeature epf = pool[i];
                if (epf.Used) continue;
                if (!string.Equals(epf.BlueprintGuid, bpGuid, StringComparison.OrdinalIgnoreCase)) continue;
                if (epf.IsMythic == isMythic && (epf.SourceLevel == mappedLv || epf.SourceLevel == rawLv))
                {
                    epf.Used = true;
                    return epf;
                }
            }
            // Fallback: any unused matching BlueprintGuid
            for (int i = 0; i < pool.Count; i++)
            {
                ExportedParamFeature epf = pool[i];
                if (epf.Used) continue;
                if (!string.Equals(epf.BlueprintGuid, bpGuid, StringComparison.OrdinalIgnoreCase)) continue;
                epf.Used = true;
                return epf;
            }
            return null;
        }

        private static string FormatFeatureParam(FeatureParam param)
        {
            if (param == null || param.IsEmpty) return "";
            if (param.WeaponCategory.HasValue) return param.WeaponCategory.Value.ToString();
            if (param.SpellSchool.HasValue) return param.SpellSchool.Value.ToString();
            if (param.StatType.HasValue) return SkillStatToToken(param.StatType.Value);
            if (param.Blueprint != null) return GetPreferredTokenName(param.Blueprint);
            return "";
        }

        private static string GetPreferredTokenName(SimpleBlueprint bp)
        {
            if (bp == null) return "";
            string g = BuildMatcher.GetBlueprintGuid(bp);
            string en = BuildMatcher.GetEnglishNameByGuid(g);
            if (!string.IsNullOrEmpty(en)) return en;
            if (!string.IsNullOrEmpty(g)) return g;
            return bp.name ?? "";
        }

        private static string StatToShortCode(StatType st)
        {
            if (st == StatType.Strength) return "STR";
            if (st == StatType.Dexterity) return "DEX";
            if (st == StatType.Constitution) return "CON";
            if (st == StatType.Intelligence) return "INT";
            if (st == StatType.Wisdom) return "WIS";
            if (st == StatType.Charisma) return "CHA";
            return st.ToString();
        }

        private static string SkillStatToToken(StatType st)
        {
            if (st == StatType.SkillAthletics) return "Athletics";
            if (st == StatType.SkillMobility) return "Mobility";
            if (st == StatType.SkillThievery) return "Trickery";
            if (st == StatType.SkillStealth) return "Stealth";
            if (st == StatType.SkillKnowledgeArcana) return "KnowledgeArcana";
            if (st == StatType.SkillKnowledgeWorld) return "KnowledgeWorld";
            if (st == StatType.SkillLoreNature) return "LoreNature";
            if (st == StatType.SkillLoreReligion) return "LoreReligion";
            if (st == StatType.SkillPerception) return "Perception";
            if (st == StatType.SkillPersuasion) return "Persuasion";
            if (st == StatType.SkillUseMagicDevice) return "UseMagicDevice";
            return st.ToString();
        }

        private static string SanitizeId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "custom";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                {
                    sb.Append(c);
                }
                else if (c == ' ')
                {
                    sb.Append('_');
                }
            }
            string res = sb.ToString();
            return string.IsNullOrEmpty(res) ? "custom" : res;
        }

        // ==================== 2. ALUP1: Share Code Encode / Decode ====================

        public static string EncodeShareCode(BuildProfile profile)
        {
            if (profile == null) return "";
            SharePayloadV1 payload = new SharePayloadV1();
            payload.v = 1;
            payload.id = profile.Id ?? "custom_build";
            payload.n = profile.NameEn ?? "";
            payload.nz = profile.NameZh ?? "";
            payload.t = profile.CompanionKey ?? "";
            payload.r = profile.Role ?? "";
            if (profile.Attributes != null && profile.Attributes.Count > 0) payload.a = profile.Attributes;
            if (profile.Skills != null && profile.Skills.Count > 0) payload.sk = profile.Skills;
            if (profile.PriorityFeatures != null && profile.PriorityFeatures.Count > 0) payload.pf = profile.PriorityFeatures;
            if (profile.PrioritySpells != null && profile.PrioritySpells.Count > 0) payload.ps = profile.PrioritySpells;

            if (profile.NormalLevels != null && profile.NormalLevels.Count > 0)
            {
                payload.nl = new Dictionary<string, List<object>>();
                foreach (KeyValuePair<int, LevelStepPlan> kv in profile.NormalLevels)
                {
                    if (kv.Value == null) continue;
                    payload.nl[kv.Key.ToString()] = PackStep(kv.Value);
                }
            }
            if (profile.MythicLevels != null && profile.MythicLevels.Count > 0)
            {
                payload.ml = new Dictionary<string, List<object>>();
                foreach (KeyValuePair<int, LevelStepPlan> kv in profile.MythicLevels)
                {
                    if (kv.Value == null) continue;
                    payload.ml[kv.Key.ToString()] = PackStep(kv.Value);
                }
            }

            JsonSerializerSettings jss = new JsonSerializerSettings();
            jss.NullValueHandling = NullValueHandling.Ignore;
            string json = JsonConvert.SerializeObject(payload, Formatting.None, jss);
            byte[] utf8 = Encoding.UTF8.GetBytes(json);

            byte[] compressed;
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true))
                {
                    gz.Write(utf8, 0, utf8.Length);
                }
                compressed = ms.ToArray();
            }

            string b64 = Convert.ToBase64String(compressed).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            return SharePrefix + b64;
        }

        private static List<object> PackStep(LevelStepPlan s)
        {
            List<object> arr = new List<object>();
            arr.Add(s.Class ?? "");
            arr.Add(s.Archetype ?? "");
            arr.Add(s.Stat ?? "");
            arr.Add(s.Picks != null ? s.Picks : new List<string>());
            if (s.Spells != null && s.Spells.Count > 0)
            {
                arr.Add(s.Spells);
            }
            return arr;
        }

        private static LevelStepPlan UnpackStep(List<object> arr)
        {
            LevelStepPlan step = new LevelStepPlan();
            if (arr == null) return step;
            if (arr.Count > 0 && arr[0] != null) step.Class = arr[0].ToString();
            if (arr.Count > 1 && arr[1] != null) step.Archetype = arr[1].ToString();
            if (arr.Count > 2 && arr[2] != null) step.Stat = arr[2].ToString();
            if (arr.Count > 3 && arr[3] != null)
            {
                step.Picks = ConvertJsonToStringList(arr[3]);
            }
            if (arr.Count > 4 && arr[4] != null)
            {
                step.Spells = ConvertJsonToStringList(arr[4]);
            }
            return step;
        }

        private static List<string> ConvertJsonToStringList(object raw)
        {
            List<string> list = new List<string>();
            if (raw == null) return list;
            Newtonsoft.Json.Linq.JArray ja = raw as Newtonsoft.Json.Linq.JArray;
            if (ja != null)
            {
                for (int i = 0; i < ja.Count; i++)
                {
                    string v = ja[i] != null ? ja[i].ToString() : "";
                    if (!string.IsNullOrEmpty(v)) list.Add(v);
                }
                return list;
            }
            IEnumerable<string> seq = raw as IEnumerable<string>;
            if (seq != null)
            {
                foreach (string s in seq)
                {
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
            }
            return list;
        }

        public static bool TryDecodeShareCode(string rawText, out BuildProfile profile, out string error)
        {
            profile = null;
            error = "";
            if (string.IsNullOrEmpty(rawText))
            {
                error = "Empty input.";
                return false;
            }

            Match m = Regex.Match(rawText, @"ALUP1:([A-Za-z0-9_\-+=]+)");
            if (!m.Success)
            {
                error = "No ALUP1: share code found.";
                return false;
            }

            try
            {
                string b64 = m.Groups[1].Value.Replace('-', '+').Replace('_', '/');
                int mod = b64.Length % 4;
                if (mod == 2) b64 += "==";
                else if (mod == 3) b64 += "=";

                byte[] compressed = Convert.FromBase64String(b64);
                string json;
                using (MemoryStream inMs = new MemoryStream(compressed))
                using (GZipStream gz = new GZipStream(inMs, CompressionMode.Decompress))
                using (MemoryStream outMs = new MemoryStream())
                {
                    byte[] buf = new byte[4096];
                    int read;
                    while ((read = gz.Read(buf, 0, buf.Length)) > 0)
                    {
                        outMs.Write(buf, 0, read);
                    }
                    json = Encoding.UTF8.GetString(outMs.ToArray());
                }

                SharePayloadV1 payload = JsonConvert.DeserializeObject<SharePayloadV1>(json);
                if (payload == null)
                {
                    error = "Invalid ALUP1 payload JSON.";
                    return false;
                }

                BuildProfile p = new BuildProfile();
                p.Id = !string.IsNullOrEmpty(payload.id) ? payload.id : "custom_share";
                p.NameEn = !string.IsNullOrEmpty(payload.n) ? payload.n : p.Id;
                p.NameZh = !string.IsNullOrEmpty(payload.nz) ? payload.nz : p.NameEn;
                p.CompanionKey = payload.t ?? "";
                p.Role = payload.r ?? "";
                p.PresetSlot = "Custom";
                p.SourceTag = "ALUP1";
                if (payload.a != null) p.Attributes = payload.a;
                if (payload.sk != null) p.Skills = payload.sk;
                if (payload.pf != null) p.PriorityFeatures = payload.pf;
                if (payload.ps != null) p.PrioritySpells = payload.ps;

                if (payload.nl != null)
                {
                    foreach (KeyValuePair<string, List<object>> kv in payload.nl)
                    {
                        int lv;
                        if (int.TryParse(kv.Key, out lv) && lv >= 1 && lv <= 40)
                        {
                            p.NormalLevels[lv] = UnpackStep(kv.Value);
                        }
                    }
                }
                if (payload.ml != null)
                {
                    foreach (KeyValuePair<string, List<object>> kv in payload.ml)
                    {
                        int mr;
                        if (int.TryParse(kv.Key, out mr) && mr >= 1 && mr <= 10)
                        {
                            p.MythicLevels[mr] = UnpackStep(kv.Value);
                        }
                    }
                }

                BuildMatcher.NormalizeProfile(p);
                profile = p;
                return true;
            }
            catch (Exception ex)
            {
                error = "Failed to decode ALUP1 share code: " + ex.Message;
                return false;
            }
        }

        // ==================== 3. Universal Parser (ALUP1 / JSON / EN+ZH Plain Text) ====================

        public static ImportPreviewResult ParseAnyInput(string rawInput)
        {
            ImportPreviewResult result = new ImportPreviewResult();
            if (string.IsNullOrEmpty(rawInput) || string.IsNullOrEmpty(rawInput.Trim()))
            {
                result.Success = false;
                result.ErrorEn = "Input is empty. Copy an ALUP1: share code, plain-text build, or JSON first.";
                result.ErrorZh = "输入为空。请先复制 ALUP1: 分享码、中英文纯文本 BD 或 JSON。";
                return result;
            }

            string trimmed = rawInput.Trim();
            BuildProfile profile = null;

            // Mode A: ALUP1 Share Code (even embedded in forum/chat text)
            if (trimmed.IndexOf(SharePrefix, StringComparison.Ordinal) >= 0)
            {
                string err;
                if (TryDecodeShareCode(trimmed, out profile, out err))
                {
                    result.SourceFormat = "ALUP1";
                }
                else
                {
                    result.Success = false;
                    result.ErrorEn = err;
                    result.ErrorZh = "ALUP1 分享码解码失败：" + err;
                    return result;
                }
            }
            // Mode B: Raw BuildProfile JSON
            else if (trimmed.StartsWith("{"))
            {
                try
                {
                    profile = JsonConvert.DeserializeObject<BuildProfile>(trimmed);
                    if (profile == null || ((profile.NormalLevels == null || profile.NormalLevels.Count == 0) &&
                        (profile.MythicLevels == null || profile.MythicLevels.Count == 0)))
                    {
                        result.Success = false;
                        result.ErrorEn = "JSON parsed, but contains no NormalLevels or MythicLevels.";
                        result.ErrorZh = "JSON 解析成功，但未包含任何 NormalLevels 或 MythicLevels 升级数据。";
                        return result;
                    }
                    BuildMatcher.NormalizeProfile(profile);
                    result.SourceFormat = "Json";
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.ErrorEn = "JSON parse error: " + ex.Message;
                    result.ErrorZh = "JSON 格式解析失败：" + ex.Message;
                    return result;
                }
            }
            // Mode C: EN / ZH Plain Text Build
            else
            {
                profile = ParsePlainText(trimmed);
                if (profile == null || (profile.NormalLevels.Count == 0 && profile.MythicLevels.Count == 0))
                {
                    result.Success = false;
                    result.ErrorEn = "Could not recognize any Lv.1-20 or MR.1-10 lines. Example: 'Lv1: Paladin | Power Attack, Weapon Focus(Scimitar)'";
                    result.ErrorZh = "未能识别出任何 Lv.1–20 或 MR.1–10 升级行。示例：Lv1: 圣武士 | 猛力攻击, 武器专攻(弯刀)";
                    return result;
                }
                result.SourceFormat = "Text";
            }

            result.Profile = profile;
            result.NormalLevelCount = profile.NormalLevels != null ? profile.NormalLevels.Count : 0;
            result.MythicLevelCount = profile.MythicLevels != null ? profile.MythicLevels.Count : 0;
            result.SuggestedTargetKey = InferTargetKey(profile);

            // Run Dry-Run Audit & Token Canonicalization
            AuditAndCanonicalizeProfile(profile, result);
            result.ShareCode = EncodeShareCode(profile);
            result.Success = true;
            return result;
        }

        private static string InferTargetKey(BuildProfile p)
        {
            if (p == null) return "MC";
            if (!string.IsNullOrEmpty(p.CompanionKey))
            {
                string mapped;
                if (CompanionTargetAliases.TryGetValue(p.CompanionKey.Trim(), out mapped))
                {
                    return mapped;
                }
                return p.CompanionKey.Trim();
            }
            // Check NameEn/NameZh for known companion names
            string combined = (p.NameEn ?? "") + " " + (p.NameZh ?? "");
            foreach (KeyValuePair<string, string> kv in CompanionTargetAliases)
            {
                if (kv.Key.Length >= 2 && combined.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kv.Value;
                }
            }
            return "MC";
        }

        private static BuildProfile ParsePlainText(string text)
        {
            BuildProfile p = new BuildProfile();
            p.Id = "custom_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            p.NameEn = "Custom Imported Build";
            p.NameZh = "自定义导入 BD";
            p.PresetSlot = "Custom";
            p.SourceTag = "PlainText";

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Regex rxHeader = new Regex(@"^\s*#?\s*(Name|名称|名字|BD名|Target|目标|角色|队友|Role|定位|Attr|Attribute|Attributes|属性|主属性|Skill|Skills|技能|Spell|Spells|法术|Priority|优先|优先专长)\s*[:：]\s*(.+)$", RegexOptions.IgnoreCase);
            Regex rxMythic = new Regex(@"^\s*(?:MR\.?|M|Mythic\s*(?:Rank\s*)?|神话(?:等级)?)\s*(\d{1,2})\s*(?:级)?\s*[:：\-—\.\s]\s*(.+)$", RegexOptions.IgnoreCase);
            Regex rxNormal = new Regex(@"^\s*(?:Lv\.?|Level\s*|L|第)?\s*(\d{1,2})\s*(?:级)?\s*[:：\-—\.]\s*(.+)$", RegexOptions.IgnoreCase);
            Regex rxNormalSpace = new Regex(@"^\s*(?:Lv\.?|Level\s*|L)\s*(\d{1,2})\s+(.+)$", RegexOptions.IgnoreCase);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line)) continue;

                // Header metadata
                Match mh = rxHeader.Match(line);
                if (mh.Success)
                {
                    string hKey = mh.Groups[1].Value.Trim().ToLowerInvariant();
                    string hVal = mh.Groups[2].Value.Trim();
                    if (hKey == "name" || hKey == "名称" || hKey == "名字" || hKey == "bd名")
                    {
                        p.NameEn = hVal;
                        p.NameZh = hVal;
                    }
                    else if (hKey == "target" || hKey == "目标" || hKey == "角色" || hKey == "队友")
                    {
                        string tk;
                        p.CompanionKey = CompanionTargetAliases.TryGetValue(hVal, out tk) ? tk : hVal;
                    }
                    else if (hKey == "role" || hKey == "定位")
                    {
                        p.Role = hVal;
                    }
                    else if (hKey == "attr" || hKey == "attribute" || hKey == "attributes" || hKey == "属性" || hKey == "主属性")
                    {
                        List<string> toks = SplitTokenList(hVal);
                        for (int k = 0; k < toks.Count; k++)
                        {
                            StatType st;
                            if (BuildMatcher.TryParseStatType(toks[k].TrimStart('+'), out st) && IsAttributeStat(st))
                            {
                                string sc = StatToShortCode(st);
                                if (!p.Attributes.Contains(sc)) p.Attributes.Add(sc);
                            }
                        }
                    }
                    else if (hKey == "skill" || hKey == "skills" || hKey == "技能")
                    {
                        List<string> toks = SplitTokenList(hVal);
                        for (int k = 0; k < toks.Count; k++)
                        {
                            StatType st;
                            if (BuildMatcher.TryParseStatType(toks[k], out st) && !IsAttributeStat(st))
                            {
                                string sk = SkillStatToToken(st);
                                if (!p.Skills.Contains(sk)) p.Skills.Add(sk);
                            }
                        }
                    }
                    else if (hKey == "spell" || hKey == "spells" || hKey == "法术")
                    {
                        List<string> toks = SplitTokenList(hVal);
                        for (int k = 0; k < toks.Count; k++)
                        {
                            if (!string.IsNullOrEmpty(toks[k]) && !p.PrioritySpells.Contains(toks[k]))
                                p.PrioritySpells.Add(toks[k]);
                        }
                    }
                    else if (hKey == "priority" || hKey == "优先" || hKey == "优先专长")
                    {
                        List<string> toks = SplitTokenList(hVal);
                        for (int k = 0; k < toks.Count; k++)
                        {
                            string normPick = NormalizePickSyntax(toks[k]);
                            if (!string.IsNullOrEmpty(normPick) && !p.PriorityFeatures.Contains(normPick))
                                p.PriorityFeatures.Add(normPick);
                        }
                    }
                    continue;
                }

                if (line.StartsWith("#") || line.StartsWith("//")) continue;

                // Mythic level line
                Match mm = rxMythic.Match(line);
                if (mm.Success)
                {
                    int mr;
                    if (int.TryParse(mm.Groups[1].Value, out mr) && mr >= 1 && mr <= 10)
                    {
                        ParseLevelBody(p, true, mr, mm.Groups[2].Value.Trim());
                    }
                    continue;
                }

                // Normal level line
                Match mn = rxNormal.Match(line);
                if (!mn.Success) mn = rxNormalSpace.Match(line);
                if (mn.Success)
                {
                    int lv;
                    if (int.TryParse(mn.Groups[1].Value, out lv) && lv >= 1 && lv <= 40)
                    {
                        ParseLevelBody(p, false, lv, mn.Groups[2].Value.Trim());
                    }
                }
            }

            // Fill default lv 4/8/12/16/20 stat from Attributes[0] if not explicitly specified per-level
            if (p.Attributes.Count > 0)
            {
                for (int lv = 4; lv <= 40; lv += 4)
                {
                    LevelStepPlan st;
                    if (p.NormalLevels.TryGetValue(lv, out st) && st != null && string.IsNullOrEmpty(st.Stat))
                    {
                        st.Stat = p.Attributes[0];
                    }
                }
            }

            return p;
        }

        private static void ParseLevelBody(BuildProfile p, bool isMythic, int level, string body)
        {
            Dictionary<int, LevelStepPlan> map = isMythic ? p.MythicLevels : p.NormalLevels;
            LevelStepPlan step;
            if (!map.TryGetValue(level, out step) || step == null)
            {
                step = new LevelStepPlan();
                map[level] = step;
            }

            // Split by '|' first if present, else split smartly
            string[] pipeParts = body.Split(new char[] { '|', '｜' }, StringSplitOptions.RemoveEmptyEntries);
            for (int segIdx = 0; segIdx < pipeParts.Length; segIdx++)
            {
                string seg = pipeParts[segIdx].Trim();
                if (string.IsNullOrEmpty(seg)) continue;

                // First segment: check if it specifies Class (and optional Archetype)
                if (segIdx == 0 && string.IsNullOrEmpty(step.Class))
                {
                    // If there are no pipes at all, split first token before '-' / '—' / ',' if it's a class
                    if (pipeParts.Length == 1)
                    {
                        List<string> flat = SplitTokenList(seg);
                        for (int k = 0; k < flat.Count; k++)
                        {
                            string tok = flat[k].Trim();
                            if (string.IsNullOrEmpty(tok)) continue;
                            if (k == 0 && TryAssignClassAndArchetype(step, tok, isMythic)) continue;
                            if (TryAssignStatToken(step, p, tok)) continue;
                            string pick = NormalizePickSyntax(tok);
                            if (!string.IsNullOrEmpty(pick) && !step.Picks.Contains(pick)) step.Picks.Add(pick);
                        }
                        continue;
                    }
                    else
                    {
                        if (TryAssignClassAndArchetype(step, seg, isMythic))
                        {
                            continue;
                        }
                    }
                }

                // Remaining segments (or non-class first segment): split into tokens
                List<string> items = SplitTokenList(seg);
                for (int k = 0; k < items.Count; k++)
                {
                    string tok = items[k].Trim();
                    if (string.IsNullOrEmpty(tok)) continue;
                    if (TryAssignStatToken(step, p, tok)) continue;
                    string pick = NormalizePickSyntax(tok);
                    if (!string.IsNullOrEmpty(pick) && !step.Picks.Contains(pick)) step.Picks.Add(pick);
                }
            }
        }

        private static bool TryAssignStatToken(LevelStepPlan step, BuildProfile p, string tok)
        {
            string cleaned = tok.Trim().Replace("+1", "").Replace("1", "").TrimStart('+').Trim();
            if (string.IsNullOrEmpty(cleaned)) return false;
            StatType st;
            if (BuildMatcher.TryParseStatType(cleaned, out st) && IsAttributeStat(st))
            {
                string sc = StatToShortCode(st);
                step.Stat = sc;
                if (!p.Attributes.Contains(sc)) p.Attributes.Add(sc);
                return true;
            }
            return false;
        }

        private static bool IsAttributeStat(StatType st)
        {
            return st == StatType.Strength || st == StatType.Dexterity || st == StatType.Constitution ||
                   st == StatType.Intelligence || st == StatType.Wisdom || st == StatType.Charisma;
        }

        private static bool TryAssignClassAndArchetype(LevelStepPlan step, string rawSegment, bool isMythic)
        {
            if (string.IsNullOrEmpty(rawSegment)) return false;
            string s = rawSegment.Trim();
            // Strip trailing class-level counter like "Paladin 11" or "圣武士1"
            s = Regex.Replace(s, @"\s+\d{1,2}$", "").Trim();

            string clsPart = s;
            string archPart = "";
            Match mParen = Regex.Match(s, @"^(.+?)\s*[\(（/]\s*(.+?)\s*[\)）]?$");
            if (mParen.Success)
            {
                clsPart = mParen.Groups[1].Value.Trim();
                archPart = mParen.Groups[2].Value.Trim();
                if (archPart == "无" || string.Equals(archPart, "none", StringComparison.OrdinalIgnoreCase)) archPart = "";
            }

            // 1. Try direct class resolution
            BlueprintCharacterClass cls = BuildMatcher.ResolveClass(clsPart);
            if (cls != null && cls.IsMythic == isMythic)
            {
                step.Class = GetPreferredTokenName(cls);
                if (!string.IsNullOrEmpty(archPart))
                {
                    BlueprintArchetype arch = BuildMatcher.ResolveArchetype(cls, archPart);
                    step.Archetype = arch != null ? GetPreferredTokenName(arch) : archPart;
                }
                return true;
            }

            // 2. Archetype-only shorthand (e.g., "活体解剖师" -> Alchemist + Vivisectionist, "突变斗士" -> Fighter + Mutation Warrior!)
            if (!isMythic && string.IsNullOrEmpty(archPart))
            {
                BlueprintCharacterClass parentCls;
                BlueprintArchetype foundArch;
                if (TryResolveArchetypeOnly(clsPart, out parentCls, out foundArch))
                {
                    step.Class = GetPreferredTokenName(parentCls);
                    step.Archetype = GetPreferredTokenName(foundArch);
                    return true;
                }
            }

            return false;
        }

        public static bool TryResolveArchetypeOnly(string token, out BlueprintCharacterClass parentClass, out BlueprintArchetype archetype)
        {
            parentClass = null;
            archetype = null;
            if (string.IsNullOrEmpty(token)) return false;
            try
            {
                if (!Game.HasInstance || Game.Instance.BlueprintRoot == null || Game.Instance.BlueprintRoot.Progression == null)
                {
                    return false;
                }
                foreach (BlueprintCharacterClass cls in Game.Instance.BlueprintRoot.Progression.CharacterClasses)
                {
                    if (cls == null) continue;
                    BlueprintArchetype a = BuildMatcher.ResolveArchetype(cls, token);
                    if (a != null)
                    {
                        parentClass = cls;
                        archetype = a;
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static List<string> SplitTokenList(string s)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(s)) return result;
            StringBuilder cur = new StringBuilder();
            int parenDepth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(' || c == '（') { parenDepth++; cur.Append(c); continue; }
                if (c == ')' || c == '）') { if (parenDepth > 0) parenDepth--; cur.Append(c); continue; }
                if (parenDepth == 0 && (c == ',' || c == '，' || c == '、' || c == ';' || c == '；'))
                {
                    string item = cur.ToString().Trim();
                    if (!string.IsNullOrEmpty(item)) result.Add(item);
                    cur.Length = 0;
                    continue;
                }
                cur.Append(c);
            }
            string last = cur.ToString().Trim();
            if (!string.IsNullOrEmpty(last)) result.Add(last);

            // Rejoin PF1e suffix commas like "Dispel Magic, Greater", "Heroism, Greater", "Delay Poison, Communal", "Cure Light Wounds, Mass"
            List<string> merged = new List<string>();
            for (int i = 0; i < result.Count; i++)
            {
                string item = result[i];
                if (merged.Count > 0 && (
                    string.Equals(item, "Greater", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item, "Lesser", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item, "Communal", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item, "Mass", StringComparison.OrdinalIgnoreCase)))
                {
                    merged[merged.Count - 1] = merged[merged.Count - 1] + ", " + item;
                }
                else
                {
                    merged.Add(item);
                }
            }
            return merged;
        }

        private static string NormalizePickSyntax(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();

            // Check if exact token already resolves as a standalone feature (e.g. "Power Attack (Mythic)", "Metamagic (Extend Spell)")
            if (BuildMatcher.ResolveTokenToGuids(s).Count > 0)
            {
                return CanonicalizeSingleFeatureToken(s);
            }

            // Convert "Feature(Param)" / "专长（参数）" -> "Feature@Param" when Feature resolves and Param is valid
            Match mp = Regex.Match(s, @"^(.+?)\s*[\(（]\s*(.+?)\s*[\)）]$");
            if (mp.Success)
            {
                string left = mp.Groups[1].Value.Trim();
                string right = mp.Groups[2].Value.Trim();
                if (BuildMatcher.ResolveTokenToGuids(left).Count > 0)
                {
                    string canonLeft = CanonicalizeSingleFeatureToken(left);
                    string canonRight;
                    if (!TryMapParamAlias(right, out canonRight))
                    {
                        StatType st;
                        if (BuildMatcher.TryParseStatType(right, out st))
                        {
                            canonRight = SkillStatToToken(st);
                        }
                        else if (BuildMatcher.ResolveTokenToGuids(right).Count > 0)
                        {
                            canonRight = CanonicalizeSingleFeatureToken(right);
                        }
                        else
                        {
                            canonRight = right;
                        }
                    }
                    return canonLeft + "@" + canonRight;
                }
            }

            // Handle explicit "@" syntax
            int at = s.IndexOf('@');
            if (at > 0)
            {
                string left = s.Substring(0, at).Trim();
                string right = s.Substring(at + 1).Trim();
                string canonLeft = CanonicalizeSingleFeatureToken(left);
                string canonRight;
                if (!TryMapParamAlias(right, out canonRight))
                {
                    StatType st;
                    if (BuildMatcher.TryParseStatType(right, out st)) canonRight = SkillStatToToken(st);
                    else if (BuildMatcher.ResolveTokenToGuids(right).Count > 0) canonRight = CanonicalizeSingleFeatureToken(right);
                    else canonRight = right;
                }
                return canonLeft + "@" + canonRight;
            }

            return s;
        }

        private static string CanonicalizeSingleFeatureToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return token;
            HashSet<string> guids = BuildMatcher.ResolveTokenToGuids(token);
            foreach (string g in guids)
            {
                string en = BuildMatcher.GetEnglishNameByGuid(g);
                if (!string.IsNullOrEmpty(en)) return en;
            }
            return token;
        }

        // ==================== 4. Dry-Run Audit & Fuzzy Suggestions ====================

        private static void AuditAndCanonicalizeProfile(BuildProfile p, ImportPreviewResult report)
        {
            if (p == null || report == null) return;

            if (p.NormalLevels != null)
            {
                List<int> keys = new List<int>(p.NormalLevels.Keys);
                keys.Sort();
                for (int i = 0; i < keys.Count; i++)
                {
                    int lv = keys[i];
                    LevelStepPlan step = p.NormalLevels[lv];
                    if (step == null) continue;
                    string loc = "Lv." + lv;
                    if (!string.IsNullOrEmpty(step.Class))
                    {
                        BlueprintCharacterClass c = BuildMatcher.ResolveClass(step.Class);
                        if (c != null)
                        {
                            step.Class = GetPreferredTokenName(c);
                            report.ResolvedCount++;
                            if (!string.IsNullOrEmpty(step.Archetype))
                            {
                                BlueprintArchetype a = BuildMatcher.ResolveArchetype(c, step.Archetype);
                                if (a != null) { step.Archetype = GetPreferredTokenName(a); report.ResolvedCount++; }
                                else RecordUnresolved(report, loc + " Arch", step.Archetype);
                            }
                        }
                        else
                        {
                            BlueprintCharacterClass pc;
                            BlueprintArchetype pa;
                            if (TryResolveArchetypeOnly(step.Class, out pc, out pa))
                            {
                                step.Class = GetPreferredTokenName(pc);
                                step.Archetype = GetPreferredTokenName(pa);
                                report.ResolvedCount++;
                            }
                            else
                            {
                                RecordUnresolved(report, loc + " Class", step.Class);
                            }
                        }
                    }
                    AuditPickList(step.Picks, loc, report);
                    AuditPickList(step.Spells, loc + " Spell", report);
                }
            }

            if (p.MythicLevels != null)
            {
                List<int> keys = new List<int>(p.MythicLevels.Keys);
                keys.Sort();
                for (int i = 0; i < keys.Count; i++)
                {
                    int mr = keys[i];
                    LevelStepPlan step = p.MythicLevels[mr];
                    if (step == null) continue;
                    string loc = "MR." + mr;
                    if (!string.IsNullOrEmpty(step.Class))
                    {
                        BlueprintCharacterClass c = BuildMatcher.ResolveClass(step.Class);
                        if (c != null) { step.Class = GetPreferredTokenName(c); report.ResolvedCount++; }
                        else RecordUnresolved(report, loc + " Path", step.Class);
                    }
                    AuditPickList(step.Picks, loc, report);
                    AuditPickList(step.Spells, loc + " Spell", report);
                }
            }

            AuditPickList(p.PriorityFeatures, "Priority", report);
            AuditPickList(p.PrioritySpells, "Spells", report);
        }

        private static void AuditPickList(List<string> list, string loc, ImportPreviewResult report)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                string tok = list[i];
                if (string.IsNullOrEmpty(tok)) continue;
                string norm = NormalizePickSyntax(tok);
                list[i] = norm;

                string featPart = norm;
                string paramPart = null;
                int at = norm.IndexOf('@');
                if (at >= 0)
                {
                    featPart = norm.Substring(0, at).Trim();
                    paramPart = norm.Substring(at + 1).Trim();
                }

                bool featOk = string.IsNullOrEmpty(featPart) || featPart == "*" ||
                              BuildMatcher.ResolveTokenToGuids(featPart).Count > 0;
                bool paramOk = true;
                if (!string.IsNullOrEmpty(paramPart))
                {
                    string dummy;
                    StatType st;
                    paramOk = TryMapParamAlias(paramPart, out dummy) ||
                              BuildMatcher.TryParseStatType(paramPart, out st) ||
                              BuildMatcher.ResolveTokenToGuids(paramPart).Count > 0;
                }

                if (featOk && paramOk)
                {
                    report.ResolvedCount++;
                }
                else
                {
                    RecordUnresolved(report, loc, tok);
                }
            }
        }

        private static void RecordUnresolved(ImportPreviewResult report, string loc, string rawTok)
        {
            report.UnresolvedCount++;
            if (report.UnresolvedItems.Count >= 15) return;
            UnresolvedTokenInfo info = new UnresolvedTokenInfo();
            info.Location = loc;
            info.RawToken = rawTok;
            info.Suggestions = FindFuzzySuggestions(rawTok, 3);
            report.UnresolvedItems.Add(info);
        }

        public static List<string> FindFuzzySuggestions(string rawToken, int maxResults)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(rawToken)) return results;
            string q = rawToken.Trim();
            int at = q.IndexOf('@');
            if (at > 0) q = q.Substring(0, at).Trim();
            string qLow = q.ToLowerInvariant();
            bool hasCjk = ContainsCjk(q);

            Dictionary<string, List<string>> dict = hasCjk ? BuildMatcher.GetZhNameMap() : BuildMatcher.GetEnNameMap();
            if (dict == null || dict.Count == 0) return results;

            List<KeyValuePair<string, int>> scored = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, List<string>> kv in dict)
            {
                string key = kv.Key;
                if (string.IsNullOrEmpty(key) || key.Length > 48) continue;
                string kLow = key.ToLowerInvariant();
                int score = 999;
                if (kLow.IndexOf(qLow, StringComparison.Ordinal) >= 0)
                {
                    score = Math.Abs(key.Length - q.Length);
                }
                else if (qLow.IndexOf(kLow, StringComparison.Ordinal) >= 0 && kLow.Length >= 2)
                {
                    score = Math.Abs(key.Length - q.Length) + 1;
                }
                else if (Math.Abs(key.Length - q.Length) <= 4)
                {
                    int dist = LevenshteinDistance(qLow, kLow);
                    int threshold = hasCjk ? 2 : 3;
                    if (dist <= threshold)
                    {
                        score = dist + 3;
                    }
                }
                if (score < 999)
                {
                    string display = key;
                    if (hasCjk && kv.Value != null && kv.Value.Count > 0)
                    {
                        string en = BuildMatcher.GetEnglishNameByGuid(kv.Value[0]);
                        if (!string.IsNullOrEmpty(en)) display = key + " (" + en + ")";
                    }
                    scored.Add(new KeyValuePair<string, int>(display, score));
                }
            }

            scored.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                int cmp = a.Value.CompareTo(b.Value);
                if (cmp != 0) return cmp;
                return a.Key.Length.CompareTo(b.Key.Length);
            });

            for (int i = 0; i < scored.Count && results.Count < maxResults; i++)
            {
                if (!results.Contains(scored[i].Key)) results.Add(scored[i].Key);
            }
            return results;
        }

        private static bool ContainsCjk(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] >= 0x4E00 && s[i] <= 0x9FFF) return true;
            }
            return false;
        }

        private static int LevenshteinDistance(string a, string b)
        {
            int n = a.Length;
            int m = b.Length;
            if (n == 0) return m;
            if (m == 0) return n;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++)
            {
                curr[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    int cost = (a[i - 1] == b[j - 1]) ? 0 : 1;
                    int del = prev[j] + 1;
                    int ins = curr[j - 1] + 1;
                    int sub = prev[j - 1] + cost;
                    int best = del < ins ? del : ins;
                    if (sub < best) best = sub;
                    curr[j] = best;
                }
                int[] tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[m];
        }
    }
}

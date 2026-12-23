using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Class.LevelUp;
using Newtonsoft.Json;

namespace AutoLevelUpPro
{
    public static class BuildMatcher
    {
        public static BuildsDatabase Database { get; private set; }
        public static string LastLoadMessage { get; private set; }

        private static string _buildsJsonPath;
        private static string _enFeatureGuidsPath;
        private static string _zhFeatureGuidsPath;

        private static Dictionary<string, List<string>> _enNameToGuids =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, List<string>> _zhNameToGuids =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _guidToEnName =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _guidToZhName =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void Initialize(string modPath)
        {
            _buildsJsonPath = Path.Combine(Path.Combine(modPath, "Builds"), "builds.json");
            _enFeatureGuidsPath = Path.Combine(Path.Combine(modPath, "Builds"), "en_feature_guids.json");
            _zhFeatureGuidsPath = Path.Combine(Path.Combine(modPath, "Builds"), "zh_feature_guids.json");
            ReloadDatabase();
            ImportedBuildsManager.Initialize(modPath);
        }

        public static string GetBuildsJsonPath()
        {
            return _buildsJsonPath ?? "";
        }

        public static void ReloadDatabase()
        {
            LoadEnglishFeatureGuids();
            LoadChineseFeatureGuids();
            try
            {
                if (!string.IsNullOrEmpty(_buildsJsonPath) && File.Exists(_buildsJsonPath))
                {
                    string json = File.ReadAllText(_buildsJsonPath, Encoding.UTF8);
                    BuildsDatabase db = JsonConvert.DeserializeObject<BuildsDatabase>(json);
                    if (db != null)
                    {
                        NormalizeDatabase(db);
                        Database = db;
                        LastLoadMessage = string.Format(
                            "Loaded builds.json ({0} PC, {1} Preset A, {2} Preset B, {3} Pets, {4} EN / {5} ZH GUIDs)",
                            db.PcBuilds.Count,
                            db.CompanionBuildsA.Count,
                            db.CompanionBuildsB.Count,
                            db.PetBuilds.Count,
                            _enNameToGuids.Count,
                            _zhNameToGuids.Count);
                        if (Main.ModEntry != null)
                        {
                            Main.ModEntry.Logger.Log(LastLoadMessage);
                        }
                        return;
                    }
                }
                LastLoadMessage = "builds.json missing; using minimal fallback database.";
            }
            catch (Exception ex)
            {
                LastLoadMessage = "Error loading builds.json: " + ex.Message;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("Failed to load builds.json: " + ex);
                }
            }

            Database = new BuildsDatabase();
            NormalizeDatabase(Database);
        }

        private static void LoadEnglishFeatureGuids()
        {
            Dictionary<string, List<string>> nameMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> guidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(_enFeatureGuidsPath) && File.Exists(_enFeatureGuidsPath))
                {
                    string json = File.ReadAllText(_enFeatureGuidsPath, Encoding.UTF8);
                    Dictionary<string, List<string>> parsed = JsonConvert.DeserializeObject<Dictionary<string, List<string>>>(json);
                    if (parsed != null)
                    {
                        foreach (KeyValuePair<string, List<string>> kv in parsed)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null || kv.Value.Count == 0) continue;
                            List<string> normGuids = new List<string>();
                            for (int i = 0; i < kv.Value.Count; i++)
                            {
                                string g = NormalizeGuid(kv.Value[i]);
                                if (!string.IsNullOrEmpty(g))
                                {
                                    normGuids.Add(g);
                                    if (!guidMap.ContainsKey(g))
                                    {
                                        guidMap[g] = kv.Key;
                                    }
                                }
                            }
                            if (normGuids.Count > 0)
                            {
                                nameMap[kv.Key] = normGuids;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load en_feature_guids.json: " + ex.Message);
                }
            }
            _enNameToGuids = nameMap;
            _guidToEnName = guidMap;
        }

        private static void LoadChineseFeatureGuids()
        {
            Dictionary<string, List<string>> nameMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> guidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(_zhFeatureGuidsPath) && File.Exists(_zhFeatureGuidsPath))
                {
                    string json = File.ReadAllText(_zhFeatureGuidsPath, Encoding.UTF8);
                    Dictionary<string, List<string>> parsed = JsonConvert.DeserializeObject<Dictionary<string, List<string>>>(json);
                    if (parsed != null)
                    {
                        foreach (KeyValuePair<string, List<string>> kv in parsed)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null || kv.Value.Count == 0) continue;
                            List<string> normGuids = new List<string>();
                            for (int i = 0; i < kv.Value.Count; i++)
                            {
                                string g = NormalizeGuid(kv.Value[i]);
                                if (!string.IsNullOrEmpty(g))
                                {
                                    normGuids.Add(g);
                                    if (!guidMap.ContainsKey(g))
                                    {
                                        guidMap[g] = kv.Key;
                                    }
                                }
                            }
                            if (normGuids.Count > 0)
                            {
                                nameMap[kv.Key] = normGuids;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Warning("Failed to load zh_feature_guids.json: " + ex.Message);
                }
            }
            _zhNameToGuids = nameMap;
            _guidToZhName = guidMap;
        }

        public static Dictionary<string, List<string>> GetEnNameMap() { return _enNameToGuids; }
        public static Dictionary<string, List<string>> GetZhNameMap() { return _zhNameToGuids; }

        public static string GetChineseNameByGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            string name;
            if (_guidToZhName.TryGetValue(NormalizeGuid(guid), out name))
            {
                return name;
            }
            return null;
        }

        private static void NormalizeDatabase(BuildsDatabase db)
        {
            if (db.PcBuilds == null) db.PcBuilds = new List<BuildProfile>();
            if (db.CompanionBuildsA == null)
                db.CompanionBuildsA = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.CompanionBuildsA = new Dictionary<string, BuildProfile>(db.CompanionBuildsA, StringComparer.OrdinalIgnoreCase);

            if (db.CompanionBuildsB == null)
                db.CompanionBuildsB = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.CompanionBuildsB = new Dictionary<string, BuildProfile>(db.CompanionBuildsB, StringComparer.OrdinalIgnoreCase);

            if (db.PetBuilds == null)
                db.PetBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.PetBuilds = new Dictionary<string, BuildProfile>(db.PetBuilds, StringComparer.OrdinalIgnoreCase);

            if (db.ClassFallbacks == null)
                db.ClassFallbacks = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
            else
                db.ClassFallbacks = new Dictionary<string, BuildProfile>(db.ClassFallbacks, StringComparer.OrdinalIgnoreCase);

            if (db.GlobalMetaFallbackFeatures == null) db.GlobalMetaFallbackFeatures = new List<string>();
            if (db.GlobalMetaFallbackMythic == null) db.GlobalMetaFallbackMythic = new List<string>();
            if (db.GlobalMetaFallbackSpells == null) db.GlobalMetaFallbackSpells = new List<string>();

            for (int i = 0; i < db.PcBuilds.Count; i++) NormalizeProfile(db.PcBuilds[i]);
            foreach (KeyValuePair<string, BuildProfile> kv in db.CompanionBuildsA) NormalizeProfile(kv.Value);
            foreach (KeyValuePair<string, BuildProfile> kv in db.CompanionBuildsB) NormalizeProfile(kv.Value);
            foreach (KeyValuePair<string, BuildProfile> kv in db.PetBuilds) NormalizeProfile(kv.Value);
            foreach (KeyValuePair<string, BuildProfile> kv in db.ClassFallbacks) NormalizeProfile(kv.Value);
        }

        public static void NormalizeProfile(BuildProfile p)
        {
            if (p == null) return;
            if (p.UnitGuids == null) p.UnitGuids = new List<string>();
            for (int i = 0; i < p.UnitGuids.Count; i++)
            {
                p.UnitGuids[i] = NormalizeGuid(p.UnitGuids[i]);
            }
            if (p.Attributes == null) p.Attributes = new List<string>();
            if (p.Skills == null) p.Skills = new List<string>();
            if (p.NormalLevels == null) p.NormalLevels = new Dictionary<int, LevelStepPlan>();
            if (p.MythicLevels == null) p.MythicLevels = new Dictionary<int, LevelStepPlan>();
            if (p.PriorityFeatures == null) p.PriorityFeatures = new List<string>();
            if (p.PrioritySpells == null) p.PrioritySpells = new List<string>();

            foreach (KeyValuePair<int, LevelStepPlan> kv in p.NormalLevels)
            {
                if (kv.Value != null)
                {
                    if (kv.Value.Picks == null) kv.Value.Picks = new List<string>();
                    if (kv.Value.Spells == null) kv.Value.Spells = new List<string>();
                }
            }
            foreach (KeyValuePair<int, LevelStepPlan> kv in p.MythicLevels)
            {
                if (kv.Value != null)
                {
                    if (kv.Value.Picks == null) kv.Value.Picks = new List<string>();
                    if (kv.Value.Spells == null) kv.Value.Spells = new List<string>();
                }
            }
        }

        public static string NormalizeGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return "";
            return guid.Replace("-", "").Trim().ToLowerInvariant();
        }

        public static string GetBlueprintGuid(SimpleBlueprint bp)
        {
            if (bp == null) return "";
            try
            {
                return NormalizeGuid(bp.AssetGuid.ToString());
            }
            catch
            {
                return "";
            }
        }

        public static string GetEnglishNameByGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            string name;
            if (_guidToEnName.TryGetValue(NormalizeGuid(guid), out name))
            {
                return name;
            }
            return null;
        }

        public static bool IsHexGuid(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            string clean = token.Replace("-", "").Trim();
            if (clean.Length != 32) return false;
            for (int i = 0; i < clean.Length; i++)
            {
                char c = clean[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }

        public static List<string> GetAllDualPresetCompanionKeys()
        {
            List<string> keys = new List<string>();
            if (Database == null) return keys;
            foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionBuildsA)
            {
                if (Database.CompanionBuildsB.ContainsKey(kv.Key))
                {
                    keys.Add(kv.Key);
                }
            }
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            return keys;
        }

        public static List<BuildProfile> GetAllPcBuilds()
        {
            if (Database == null || Database.PcBuilds == null) return new List<BuildProfile>();
            return Database.PcBuilds;
        }

        public static List<BuildProfile> GetAllPetBuilds()
        {
            List<BuildProfile> list = new List<BuildProfile>();
            if (Database == null || Database.PetBuilds == null) return list;
            foreach (KeyValuePair<string, BuildProfile> kv in Database.PetBuilds)
            {
                if (kv.Value != null) list.Add(kv.Value);
            }
            return list;
        }

        public static string FindCompanionKeyForUnit(UnitEntityData unit)
        {
            if (unit == null || Database == null) return null;
            string bpGuid = GetBlueprintGuid(unit.Blueprint);
            string origGuid = unit.Descriptor != null ? GetBlueprintGuid(unit.Descriptor.OriginalBlueprint) : "";
            string bpName = unit.Blueprint != null ? (unit.Blueprint.name ?? "") : "";

            foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionBuildsA)
            {
                if (MatchesProfileUnit(kv.Value, bpGuid, origGuid, bpName))
                {
                    return kv.Key;
                }
            }
            foreach (KeyValuePair<string, BuildProfile> kv in Database.CompanionBuildsB)
            {
                if (MatchesProfileUnit(kv.Value, bpGuid, origGuid, bpName))
                {
                    return kv.Key;
                }
            }
            return null;
        }

        private static bool MatchesProfileUnit(BuildProfile p, string bpGuid, string origGuid, string bpName)
        {
            if (p == null) return false;
            if (p.UnitGuids != null)
            {
                for (int i = 0; i < p.UnitGuids.Count; i++)
                {
                    string g = p.UnitGuids[i];
                    if (string.IsNullOrEmpty(g)) continue;
                    if (!string.IsNullOrEmpty(bpGuid) && string.Equals(g, bpGuid, StringComparison.OrdinalIgnoreCase)) return true;
                    if (!string.IsNullOrEmpty(origGuid) && string.Equals(g, origGuid, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            if (!string.IsNullOrEmpty(p.CompanionKey) && !string.IsNullOrEmpty(bpName))
            {
                if (bpName.IndexOf(p.CompanionKey, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static BuildProfile ResolveBuildForUnit(UnitEntityData unit)
        {
            if (unit == null || Database == null) return null;

            // 0. Custom Imported Build Override (highest priority!)
            BuildProfile imported = ImportedBuildsManager.GetOverrideForUnit(unit);
            if (imported != null)
            {
                return imported;
            }

            // 1. Main Character
            if (LevelUpEngine.IsRealMainCharacter(unit))
            {
                string pcId = Main.Settings != null ? Main.Settings.SelectedPcBuildId : null;
                if (!string.IsNullOrEmpty(pcId))
                {
                    for (int i = 0; i < Database.PcBuilds.Count; i++)
                    {
                        if (string.Equals(Database.PcBuilds[i].Id, pcId, StringComparison.OrdinalIgnoreCase))
                        {
                            return Database.PcBuilds[i];
                        }
                    }
                }
                return ResolveClassFallback(unit);
            }

            // 2. Pets / Animal Companions
            if (unit.IsPet)
            {
                string petKey = LevelUpEngine.GetUnitIdentifierKey(unit);
                string selPetId = Main.Settings != null ? Main.Settings.GetSelectedPetBuildId(petKey) : null;
                if (string.IsNullOrEmpty(selPetId))
                {
                    // Auto-detect tanky pet types (Horse, Leopard) vs DPS pets (Dog, Wolf, Smilodon, Boar, etc.)
                    string bpName = unit.Blueprint != null ? (unit.Blueprint.name ?? "") : "";
                    if (bpName.IndexOf("Horse", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        bpName.IndexOf("Leopard", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        selPetId = "pet_tank_bulwark";
                    }
                    else
                    {
                        selPetId = (Main.Settings != null && !string.IsNullOrEmpty(Main.Settings.DefaultPetPreset))
                            ? Main.Settings.DefaultPetPreset
                            : "pet_dps_bully";
                    }
                }
                BuildProfile petProfile;
                if (!string.IsNullOrEmpty(selPetId) && Database.PetBuilds.TryGetValue(selPetId, out petProfile))
                {
                    return petProfile;
                }
                foreach (KeyValuePair<string, BuildProfile> kv in Database.PetBuilds)
                {
                    return kv.Value;
                }
                return null;
            }

            // 3. Story Companions (Preset A vs Preset B)
            string compKey = FindCompanionKeyForUnit(unit);
            if (!string.IsNullOrEmpty(compKey))
            {
                BuildProfile pA = null;
                BuildProfile pB = null;
                Database.CompanionBuildsA.TryGetValue(compKey, out pA);
                Database.CompanionBuildsB.TryGetValue(compKey, out pB);

                string selectedId = Main.Settings != null ? Main.Settings.GetSelectedCompanionBuildId(compKey) : null;
                if (!string.IsNullOrEmpty(selectedId))
                {
                    if (pB != null && string.Equals(pB.Id, selectedId, StringComparison.OrdinalIgnoreCase)) return pB;
                    if (pA != null && string.Equals(pA.Id, selectedId, StringComparison.OrdinalIgnoreCase)) return pA;
                }

                // Mid-save auto-detection: if unit already has classes distinctive to Preset B, prefer B
                if (pA != null && pB != null)
                {
                    int scoreA = ScoreExistingClassMatch(unit, pA);
                    int scoreB = ScoreExistingClassMatch(unit, pB);
                    if (scoreB > scoreA)
                    {
                        return pB;
                    }
                }

                if (pA != null) return pA;
                if (pB != null) return pB;
            }

            // 4. Mercenary / Generic Class Fallback
            return ResolveClassFallback(unit);
        }

        private static int ScoreExistingClassMatch(UnitEntityData unit, BuildProfile profile)
        {
            if (unit == null || unit.Progression == null || profile == null || profile.NormalLevels == null) return 0;
            HashSet<string> plannedClassGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, LevelStepPlan> kv in profile.NormalLevels)
            {
                if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.Class))
                {
                    BlueprintCharacterClass cls = ResolveClass(kv.Value.Class);
                    if (cls != null) plannedClassGuids.Add(GetBlueprintGuid(cls));
                }
            }
            int score = 0;
            for (int i = 0; i < unit.Progression.Classes.Count; i++)
            {
                ClassData cd = unit.Progression.Classes[i];
                if (cd == null || cd.CharacterClass == null || cd.CharacterClass.IsMythic) continue;
                string g = GetBlueprintGuid(cd.CharacterClass);
                if (plannedClassGuids.Contains(g))
                {
                    score += cd.Level;
                }
                else
                {
                    score -= cd.Level * 2;
                }
            }
            return score;
        }

        private static BuildProfile ResolveClassFallback(UnitEntityData unit)
        {
            if (unit == null || unit.Progression == null || Database == null) return null;
            BlueprintCharacterClass mainClass = unit.Progression.GetMaxClass();
            if (mainClass != null)
            {
                string g = GetBlueprintGuid(mainClass);
                BuildProfile fb;
                if (Database.ClassFallbacks.TryGetValue(g, out fb)) return fb;
                if (!string.IsNullOrEmpty(mainClass.name) && Database.ClassFallbacks.TryGetValue(mainClass.name, out fb)) return fb;
            }
            return null;
        }

        // ==================== Class / Archetype / Stat / Skill Resolution ====================

        public static SimpleBlueprint SafeTryGetBlueprint(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            try
            {
                return ResourcesLibrary.TryGetBlueprint(BlueprintGuid.Parse(NormalizeGuid(guid)));
            }
            catch
            {
                return null;
            }
        }

        public static BlueprintCharacterClass ResolveClass(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            string t = token.Trim();
            if (IsHexGuid(t))
            {
                return SafeTryGetBlueprint(t) as BlueprintCharacterClass;
            }
            if (string.Equals(t, "MythicCompanion", StringComparison.OrdinalIgnoreCase) || t == "神话同伴") t = "Mythic Companion";
            else if (string.Equals(t, "MythicHero", StringComparison.OrdinalIgnoreCase) || t == "神话英雄") t = "Mythic Hero";
            else if (string.Equals(t, "GoldDragon", StringComparison.OrdinalIgnoreCase)) t = "Gold Dragon";
            else if (string.Equals(t, "SwarmThatWalks", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Swarm-That-Walks", StringComparison.OrdinalIgnoreCase)) t = "Swarm That Walks";

            List<string> guids;
            if (_enNameToGuids.TryGetValue(t, out guids))
            {
                for (int i = 0; i < guids.Count; i++)
                {
                    BlueprintCharacterClass c = SafeTryGetBlueprint(guids[i]) as BlueprintCharacterClass;
                    if (c != null) return c;
                }
            }
            if (_zhNameToGuids.TryGetValue(t, out guids))
            {
                for (int i = 0; i < guids.Count; i++)
                {
                    BlueprintCharacterClass c = SafeTryGetBlueprint(guids[i]) as BlueprintCharacterClass;
                    if (c != null) return c;
                }
            }
            try
            {
                if (Game.HasInstance && Game.Instance.BlueprintRoot != null && Game.Instance.BlueprintRoot.Progression != null)
                {
                    foreach (BlueprintCharacterClass c in Game.Instance.BlueprintRoot.Progression.CharacterClasses)
                    {
                        if (c == null) continue;
                        if (string.Equals(c.name, t, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.Name, t, StringComparison.OrdinalIgnoreCase))
                        {
                            return c;
                        }
                    }
                    foreach (BlueprintCharacterClass c in Game.Instance.BlueprintRoot.Progression.CharacterMythics)
                    {
                        if (c == null) continue;
                        if (string.Equals(c.name, t, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.Name, t, StringComparison.OrdinalIgnoreCase))
                        {
                            return c;
                        }
                    }
                    foreach (BlueprintCharacterClass c in Game.Instance.BlueprintRoot.Progression.PetClasses)
                    {
                        if (c == null) continue;
                        if (string.Equals(c.name, t, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.Name, t, StringComparison.OrdinalIgnoreCase))
                        {
                            return c;
                        }
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static BlueprintArchetype ResolveArchetype(BlueprintCharacterClass cls, string token)
        {
            if (cls == null || string.IsNullOrEmpty(token)) return null;
            string t = token.Trim();
            string normGuid = IsHexGuid(t) ? NormalizeGuid(t) : null;

            List<string> enGuids = null;
            List<string> zhGuids = null;
            if (normGuid == null)
            {
                _enNameToGuids.TryGetValue(t, out enGuids);
                _zhNameToGuids.TryGetValue(t, out zhGuids);
            }

            foreach (BlueprintArchetype arch in cls.Archetypes)
            {
                if (arch == null) continue;
                string g = GetBlueprintGuid(arch);
                if (normGuid != null && string.Equals(g, normGuid, StringComparison.OrdinalIgnoreCase))
                {
                    return arch;
                }
                if (enGuids != null && enGuids.Contains(g))
                {
                    return arch;
                }
                if (zhGuids != null && zhGuids.Contains(g))
                {
                    return arch;
                }
                if (string.Equals(arch.name, t, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arch.Name, t, StringComparison.OrdinalIgnoreCase))
                {
                    return arch;
                }
            }
            return null;
        }

        public static bool TryParseStatType(string token, out StatType stat)
        {
            stat = StatType.Unknown;
            if (string.IsNullOrEmpty(token)) return false;
            string t = token.Trim();

            if (string.Equals(t, "STR", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Strength", StringComparison.OrdinalIgnoreCase) || t == "力量" || t == "力") { stat = StatType.Strength; return true; }
            if (string.Equals(t, "DEX", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Dexterity", StringComparison.OrdinalIgnoreCase) || t == "敏捷" || t == "敏") { stat = StatType.Dexterity; return true; }
            if (string.Equals(t, "CON", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Constitution", StringComparison.OrdinalIgnoreCase) || t == "体质" || t == "体") { stat = StatType.Constitution; return true; }
            if (string.Equals(t, "INT", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Intelligence", StringComparison.OrdinalIgnoreCase) || t == "智力" || t == "智") { stat = StatType.Intelligence; return true; }
            if (string.Equals(t, "WIS", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Wisdom", StringComparison.OrdinalIgnoreCase) || t == "感知" || t == "感") { stat = StatType.Wisdom; return true; }
            if (string.Equals(t, "CHA", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Charisma", StringComparison.OrdinalIgnoreCase) || t == "魅力" || t == "魅") { stat = StatType.Charisma; return true; }

            if (string.Equals(t, "Athletics", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillAthletics", StringComparison.OrdinalIgnoreCase) || t == "运动") { stat = StatType.SkillAthletics; return true; }
            if (string.Equals(t, "Mobility", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillMobility", StringComparison.OrdinalIgnoreCase) || t == "灵巧" || t == "机动") { stat = StatType.SkillMobility; return true; }
            if (string.Equals(t, "Trickery", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Thievery", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillThievery", StringComparison.OrdinalIgnoreCase) || t == "巧手" || t == "诡计") { stat = StatType.SkillThievery; return true; }
            if (string.Equals(t, "Stealth", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillStealth", StringComparison.OrdinalIgnoreCase) || t == "隐匿" || t == "潜行") { stat = StatType.SkillStealth; return true; }
            if (string.Equals(t, "Arcana", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "KnowledgeArcana", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Knowledge: Arcana", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillKnowledgeArcana", StringComparison.OrdinalIgnoreCase) || t == "奥秘" || t == "知识：奥秘" || t == "知识:奥秘" || t == "知识奥秘") { stat = StatType.SkillKnowledgeArcana; return true; }
            if (string.Equals(t, "World", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "KnowledgeWorld", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Knowledge: World", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillKnowledgeWorld", StringComparison.OrdinalIgnoreCase) || t == "世界" || t == "知识：世界" || t == "知识:世界" || t == "知识世界") { stat = StatType.SkillKnowledgeWorld; return true; }
            if (string.Equals(t, "Nature", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "LoreNature", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Lore: Nature", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillLoreNature", StringComparison.OrdinalIgnoreCase) || t == "自然" || t == "学识：自然" || t == "学识:自然" || t == "学识自然") { stat = StatType.SkillLoreNature; return true; }
            if (string.Equals(t, "Religion", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "LoreReligion", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Lore: Religion", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillLoreReligion", StringComparison.OrdinalIgnoreCase) || t == "宗教" || t == "学识：宗教" || t == "学识:宗教" || t == "学识宗教") { stat = StatType.SkillLoreReligion; return true; }
            if (string.Equals(t, "Perception", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillPerception", StringComparison.OrdinalIgnoreCase) || t == "察觉") { stat = StatType.SkillPerception; return true; }
            if (string.Equals(t, "Persuasion", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillPersuasion", StringComparison.OrdinalIgnoreCase) || t == "交涉" || t == "说服" || t == "游说") { stat = StatType.SkillPersuasion; return true; }
            if (string.Equals(t, "UMD", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "UseMagicDevice", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Use Magic Device", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "SkillUseMagicDevice", StringComparison.OrdinalIgnoreCase) || t == "使用魔法装置" || t == "魔装") { stat = StatType.SkillUseMagicDevice; return true; }

            try
            {
                stat = (StatType)Enum.Parse(typeof(StatType), t, true);
                return stat != StatType.Unknown;
            }
            catch
            {
                return false;
            }
        }

        // ==================== Feature & Parametrized Feature Matching ====================

        public static IFeatureSelectionItem ChooseBestFeatureItem(
            UnitEntityData unit,
            LevelUpController controller,
            FeatureSelectionState selectionState,
            BuildProfile profile,
            bool isMythic,
            int targetLevel)
        {
            if (selectionState == null || selectionState.Selection == null || controller == null) return null;

            List<IFeatureSelectionItem> validItems = new List<IFeatureSelectionItem>();
            try
            {
                IEnumerable<IFeatureSelectionItem> extracted = selectionState.Selection.ExtractSelectionItems(
                    unit.Descriptor,
                    controller.Preview != null ? controller.Preview.Descriptor : unit.Descriptor);

                if (extracted != null)
                {
                    foreach (IFeatureSelectionItem item in extracted)
                    {
                        if (item == null || item.Feature == null) continue;
                        if (selectionState.Selection.CanSelect(
                                controller.Preview != null ? controller.Preview.Descriptor : unit.Descriptor,
                                controller.State,
                                selectionState,
                                item))
                        {
                            validItems.Add(item);
                        }
                    }
                }
            }
            catch
            {
            }

            if (validItems.Count == 0) return null;
            if (validItems.Count == 1) return validItems[0];

            // Build ordered candidate token list:
            // 1. Current targetLevel exact picks
            // 2. Earlier level catch-up picks (1..targetLevel-1) — SKIP bare repeatable container selections!
            // 3. Profile.PriorityFeatures
            // 4. Global meta fallback features
            List<string> orderedTokens = new List<string>();
            if (profile != null)
            {
                Dictionary<int, LevelStepPlan> planMap = isMythic ? profile.MythicLevels : profile.NormalLevels;
                if (planMap != null)
                {
                    LevelStepPlan curStep;
                    if (planMap.TryGetValue(targetLevel, out curStep) && curStep != null && curStep.Picks != null)
                    {
                        for (int i = 0; i < curStep.Picks.Count; i++) orderedTokens.Add(curStep.Picks[i]);
                    }
                    // Catch-up scan for missed earlier leaf picks (mid-save or prerequisite delayed)
                    for (int lv = 1; lv < targetLevel; lv++)
                    {
                        LevelStepPlan prevStep;
                        if (planMap.TryGetValue(lv, out prevStep) && prevStep != null && prevStep.Picks != null)
                        {
                            for (int i = 0; i < prevStep.Picks.Count; i++)
                            {
                                string prevTok = prevStep.Picks[i];
                                if (IsBareFeatureSelectionContainerToken(prevTok)) continue;
                                orderedTokens.Add(prevTok);
                            }
                        }
                    }
                }
                if (profile.PriorityFeatures != null)
                {
                    for (int i = 0; i < profile.PriorityFeatures.Count; i++) orderedTokens.Add(profile.PriorityFeatures[i]);
                }
            }

            if (Database != null)
            {
                List<string> globalList = isMythic ? Database.GlobalMetaFallbackMythic : Database.GlobalMetaFallbackFeatures;
                bool isNonCasterRole = IsMartialNonCasterProfile(profile, unit);
                if (globalList != null)
                {
                    for (int i = 0; i < globalList.Count; i++)
                    {
                        string gt = globalList[i];
                        if (isMythic && isNonCasterRole && IsCasterOnlyMythicToken(gt)) continue;
                        orderedTokens.Add(gt);
                    }
                }
            }

            // Try matching tokens in strict priority order:
            // First try direct match; if not directly in validItems, auto-peek inside nested BlueprintFeatureSelection
            // containers (e.g. ArmorFocusSelection -> ArmorFocusMedium, ExoticWeaponProficiencySelection -> SawtoothSabre,
            // FavoriteMetamagicSelection -> FavoriteMetamagicExtend, CombatTrick -> ITWF, RangerStyle -> Rapid Shot, etc.)
            UnitDescriptor checkUnit = controller.Preview != null ? controller.Preview.Descriptor : unit.Descriptor;
            bool isParamSlot = (selectionState.Selection is BlueprintParametrizedFeature);
            for (int i = 0; i < orderedTokens.Count; i++)
            {
                string tok = orderedTokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                IFeatureSelectionItem matched = FindMatchingSelectionItem(validItems, tok, isParamSlot, checkUnit, controller.State);
                if (matched != null)
                {
                    return matched;
                }
                if (!isParamSlot)
                {
                    HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    IFeatureSelectionItem containerMatch = FindMatchingContainerItem(
                        validItems, tok, unit.Descriptor, checkUnit, controller.State, 3, visited);
                    if (containerMatch != null)
                    {
                        return containerMatch;
                    }
                }
            }

            // Special smart handling for Mythic Spellbook Merging (Angel / Lich MR3):
            // Prefer merging into the unit's existing main spellbook (Oracle/Cleric/Shaman/Druid for Angel, Wizard/Sorcerer/Witch/Arcanist for Lich)
            if (selectionState.Selection is BlueprintFeatureSelectMythicSpellbook)
            {
                for (int i = 0; i < validItems.Count; i++)
                {
                    IFeatureSelectionItem cand = validItems[i];
                    if (cand == null || cand.Feature == null) continue;
                    string fn = cand.Feature.name ?? "";
                    if (fn.IndexOf("Skip", StringComparison.OrdinalIgnoreCase) < 0 &&
                        fn.IndexOf("Standalone", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return cand;
                    }
                }
            }

            // Special smart fallback for Parametrized Features when no token matched directly:
            // If this is a Parametrized Feature (e.g. WeaponFocus, ImprovedCritical, SpellFocus, Loremaster Spell Secret)
            // prefer a weapon/school/spell already prioritized by the unit or build
            if (isParamSlot)
            {
                IFeatureSelectionItem smartParam = ChooseSmartParamFallback(validItems, unit, profile, orderedTokens);
                if (smartParam != null) return smartParam;
            }

            // Last-resort safe fallback: pick first non-trap item (avoid "None" / empty / detrimental curses if possible)
            for (int i = 0; i < validItems.Count; i++)
            {
                string bn = validItems[i].Feature.name ?? "";
                if (bn.IndexOf("None", StringComparison.OrdinalIgnoreCase) < 0 &&
                    bn.IndexOf("NoSelection", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return validItems[i];
                }
            }
            return validItems[0];
        }

        // ExtraFeatMythicFeat ("Extra Feat"): NEVER auto-peek a Mythic Feat slot into picking a normal feat!
        private const string ExtraFeatMythicGuid = "e10c4f18a6c8b4342afe6954bde0587b";

        private static bool IsMartialNonCasterProfile(BuildProfile profile, UnitEntityData unit)
        {
            if (profile != null && !string.IsNullOrEmpty(profile.Role))
            {
                if (string.Equals(profile.Role, "MeleeDPS", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profile.Role, "RangedDPS", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profile.Role, "Tank", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profile.Role, "PetDPS", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(profile.Role, "PetTank", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsCasterOnlyMythicToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            HashSet<string> guids = ResolveTokenToGuids(token.Trim());
            foreach (string g in guids)
            {
                string en = GetEnglishNameByGuid(g);
                if (string.IsNullOrEmpty(en)) continue;
                if (en.IndexOf("Abundant Casting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Enduring Spells", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Spell Penetration", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Ascendant Element", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Favorite Metamagic", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsBareFeatureSelectionContainerToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            string t = token.Trim();
            if (t.IndexOf('@') >= 0) return false;
            HashSet<string> guids = ResolveTokenToGuids(t);
            foreach (string g in guids)
            {
                try
                {
                    BlueprintFeatureSelection bp = SafeTryGetBlueprint(g) as BlueprintFeatureSelection;
                    if (bp != null)
                    {
                        return true;
                    }
                }
                catch
                {
                }
            }
            return false;
        }

        private static IFeatureSelectionItem FindMatchingContainerItem(
            List<IFeatureSelectionItem> validItems,
            string rawToken,
            UnitDescriptor beforeDesc,
            UnitDescriptor previewDesc,
            LevelUpState state,
            int maxDepth,
            HashSet<string> visitedGuids)
        {
            if (maxDepth <= 0 || validItems == null || validItems.Count == 0 || string.IsNullOrEmpty(rawToken))
            {
                return null;
            }

            for (int i = 0; i < validItems.Count; i++)
            {
                IFeatureSelectionItem item = validItems[i];
                if (item == null || item.Feature == null) continue;
                BlueprintFeatureSelection subSel = item.Feature as BlueprintFeatureSelection;
                if (subSel == null) continue;

                string subGuid = GetBlueprintGuid(subSel);
                if (string.Equals(subGuid, ExtraFeatMythicGuid, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(subGuid) && !visitedGuids.Add(subGuid))
                {
                    continue;
                }

                List<IFeatureSelectionItem> subValid = ExtractValidSubItems(subSel, beforeDesc, previewDesc, state);
                if (subValid.Count == 0) continue;

                IFeatureSelectionItem directInSub = FindMatchingSelectionItem(subValid, rawToken, false, previewDesc, state);
                if (directInSub != null)
                {
                    return item;
                }

                if (maxDepth > 1)
                {
                    IFeatureSelectionItem deeper = FindMatchingContainerItem(
                        subValid, rawToken, beforeDesc, previewDesc, state, maxDepth - 1, visitedGuids);
                    if (deeper != null)
                    {
                        return item;
                    }
                }
            }
            return null;
        }

        private static List<IFeatureSelectionItem> ExtractValidSubItems(
            BlueprintFeatureSelection subSel,
            UnitDescriptor beforeDesc,
            UnitDescriptor previewDesc,
            LevelUpState state)
        {
            List<IFeatureSelectionItem> list = new List<IFeatureSelectionItem>();
            if (subSel == null || previewDesc == null) return list;
            bool ignorePrereq = false;
            try
            {
                ignorePrereq = subSel.IsIgnorePrerequisites();
            }
            catch
            {
            }

            try
            {
                IEnumerable<IFeatureSelectionItem> extracted = subSel.ExtractSelectionItems(beforeDesc, previewDesc);
                if (extracted == null) return list;
                foreach (IFeatureSelectionItem si in extracted)
                {
                    if (si == null || si.Feature == null) continue;
                    bool isContainerOrParam = (si.Feature is BlueprintFeatureSelection) || (si.Feature is BlueprintParametrizedFeature);
                    if (!isContainerOrParam)
                    {
                        // Do not peek into a container for a non-stackable leaf the unit already owns
                        if (si.Feature.Ranks <= 1 && previewDesc.Progression != null && previewDesc.Progression.Features != null)
                        {
                            if (previewDesc.Progression.Features.HasFact(si.Feature)) continue;
                        }
                    }

                    bool ok = true;
                    if (!ignorePrereq)
                    {
                        try
                        {
                            ok = si.Feature.MeetsPrerequisites(null, previewDesc, state, false, false);
                        }
                        catch
                        {
                            ok = true;
                        }
                    }
                    if (!ok) continue;

                    list.Add(si);
                }
            }
            catch
            {
            }
            return list;
        }

        private static bool UnitAlreadyHasParamFeature(UnitDescriptor desc, LevelUpState state, BlueprintFeature feat, string paramPart)
        {
            if (feat == null || string.IsNullOrEmpty(paramPart))
            {
                return false;
            }
            string targetGuid = GetBlueprintGuid(feat);
            try
            {
                if (desc != null && desc.Progression != null && desc.Progression.Features != null)
                {
                    foreach (Feature f in desc.Progression.Features.Enumerable)
                    {
                        if (f == null || f.Blueprint == null) continue;
                        if (!string.Equals(GetBlueprintGuid(f.Blueprint), targetGuid, StringComparison.OrdinalIgnoreCase)) continue;
                        if (MatchesFeatureParam(f.Param, paramPart))
                        {
                            return true;
                        }
                    }
                }

                // Also check selections already made during this SAME level-up (prevents picking ImprovedCritical twice on Fighter bonus feat levels!)
                if (state != null && state.Selections != null)
                {
                    for (int i = 0; i < state.Selections.Count; i++)
                    {
                        FeatureSelectionState s = state.Selections[i];
                        if (s == null || !s.Selected || s.SelectedItem == null || s.SelectedItem.Feature == null) continue;
                        if (!string.Equals(GetBlueprintGuid(s.SelectedItem.Feature), targetGuid, StringComparison.OrdinalIgnoreCase)) continue;
                        if (MatchesFeatureParam(s.SelectedItem.Param, paramPart))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static IFeatureSelectionItem FindMatchingSelectionItem(List<IFeatureSelectionItem> validItems, string rawToken, bool isParamSlot, UnitDescriptor checkUnit, LevelUpState state)
        {
            if (string.IsNullOrEmpty(rawToken) || validItems == null || validItems.Count == 0) return null;

            string featurePart = rawToken.Trim();
            string paramPart = null;
            int atIdx = featurePart.IndexOf('@');
            if (atIdx >= 0)
            {
                paramPart = featurePart.Substring(atIdx + 1).Trim();
                featurePart = featurePart.Substring(0, atIdx).Trim();
            }

            // Also allow bare "@Param" to match ANY parameterized selection item whose Param matches!
            bool featureWildcard = string.IsNullOrEmpty(featurePart) || featurePart == "*";

            HashSet<string> targetGuids = null;
            if (!featureWildcard)
            {
                targetGuids = ResolveTokenToGuids(featurePart);
            }

            for (int i = 0; i < validItems.Count; i++)
            {
                IFeatureSelectionItem item = validItems[i];
                if (item == null || item.Feature == null) continue;
                bool itemHasParam = (item.Param != null && !item.Param.IsEmpty);

                // Case A: Token specifies a parameter ("WeaponFocus@Longbow", "SpellFocus@Illusion", etc.)
                if (!string.IsNullOrEmpty(paramPart))
                {
                    if (isParamSlot || itemHasParam)
                    {
                        // Step 2 (child BlueprintParametrizedFeature slot): must match Param AND Feature
                        if (!MatchesFeatureParam(item.Param, paramPart))
                        {
                            continue;
                        }
                        if (featureWildcard || MatchesFeatureBlueprint(item.Feature, featurePart, targetGuids))
                        {
                            return item;
                        }
                        continue;
                    }
                    else
                    {
                        // Step 1 (parent BasicFeatSelection / MythicFeatSelection):
                        // Verify the unit does NOT already own this (Feature, Param) pair AND can actually select the param in Step 2!
                        if (!featureWildcard && MatchesFeatureBlueprint(item.Feature, featurePart, targetGuids))
                        {
                            if (UnitAlreadyHasParamFeature(checkUnit, state, item.Feature, paramPart))
                            {
                                continue;
                            }
                            // Verify Step 2 param is actually selectable (e.g. don't pick ImprovedCritical for a weapon we lack proficiency in!)
                            BlueprintParametrizedFeature paramBp = item.Feature as BlueprintParametrizedFeature;
                            if (paramBp != null && checkUnit != null)
                            {
                                bool paramAvailable = false;
                                try
                                {
                                    IEnumerable<IFeatureSelectionItem> pItems = paramBp.ExtractSelectionItems(checkUnit, checkUnit);
                                    if (pItems != null)
                                    {
                                        foreach (IFeatureSelectionItem pi in pItems)
                                        {
                                            if (pi != null && MatchesFeatureParam(pi.Param, paramPart))
                                            {
                                                if (paramBp.CanSelect(checkUnit, state, null, pi))
                                                {
                                                    paramAvailable = true;
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                                catch
                                {
                                    paramAvailable = true;
                                }
                                if (!paramAvailable)
                                {
                                    continue;
                                }
                            }
                            return item;
                        }
                        continue;
                    }
                }

                // Case B: Bare token without '@'
                if (isParamSlot || itemHasParam)
                {
                    // Inside a ParametrizedFeature slot, bare token only matches if it literally names the Param itself
                    if (MatchesFeatureParam(item.Param, featurePart))
                    {
                        return item;
                    }
                    continue;
                }

                if (MatchesFeatureBlueprint(item.Feature, featurePart, targetGuids))
                {
                    return item;
                }
            }

            return null;
        }

        public static HashSet<string> ResolveTokenToGuids(string token)
        {
            HashSet<string> guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(token)) return guids;
            string t = token.Trim();
            if (IsHexGuid(t))
            {
                guids.Add(NormalizeGuid(t));
                return guids;
            }
            List<string> mapped;
            if (_enNameToGuids.TryGetValue(t, out mapped))
            {
                for (int i = 0; i < mapped.Count; i++) guids.Add(mapped[i]);
            }
            if (_zhNameToGuids.TryGetValue(t, out mapped))
            {
                for (int i = 0; i < mapped.Count; i++) guids.Add(mapped[i]);
            }
            return guids;
        }

        public static bool TryResolveParamAlias(string rawParam, out string canonicalParam)
        {
            canonicalParam = rawParam;
            if (string.IsNullOrEmpty(rawParam)) return false;
            string p = rawParam.Trim();
            string mapped;
            if (BuildImportExport.TryMapParamAlias(p, out mapped))
            {
                canonicalParam = mapped;
                return true;
            }
            return false;
        }

        private static bool MatchesFeatureBlueprint(BlueprintFeature feat, string rawToken, HashSet<string> targetGuids)
        {
            if (feat == null) return false;
            string g = GetBlueprintGuid(feat);
            if (targetGuids != null && targetGuids.Count > 0 && targetGuids.Contains(g))
            {
                return true;
            }
            if (string.Equals(feat.name, rawToken, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string en = GetEnglishNameByGuid(g);
            if (!string.IsNullOrEmpty(en) && string.Equals(en, rawToken, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private static bool MatchesFeatureParam(FeatureParam param, string paramToken)
        {
            if (param == null || param.IsEmpty || string.IsNullOrEmpty(paramToken)) return false;
            string p = paramToken.Trim();
            string mappedAlias;
            if (BuildImportExport.TryMapParamAlias(p, out mappedAlias))
            {
                p = mappedAlias;
            }

            if (param.WeaponCategory.HasValue)
            {
                string wcName = param.WeaponCategory.Value.ToString();
                if (string.Equals(wcName, p, StringComparison.OrdinalIgnoreCase)) return true;
                string normalizedP = p.Replace(" ", "").Replace("-", "");
                if (string.Equals(wcName, normalizedP, StringComparison.OrdinalIgnoreCase)) return true;
            }

            if (param.SpellSchool.HasValue)
            {
                if (string.Equals(param.SpellSchool.Value.ToString(), p, StringComparison.OrdinalIgnoreCase)) return true;
            }

            if (param.StatType.HasValue)
            {
                StatType parsed;
                if (TryParseStatType(p, out parsed) && param.StatType.Value == parsed) return true;
                if (string.Equals(param.StatType.Value.ToString(), p, StringComparison.OrdinalIgnoreCase)) return true;
            }

            if (param.Blueprint != null)
            {
                string bpGuid = GetBlueprintGuid(param.Blueprint);
                if (IsHexGuid(p) && string.Equals(bpGuid, NormalizeGuid(p), StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(param.Blueprint.name, p, StringComparison.OrdinalIgnoreCase)) return true;
                HashSet<string> pGuids = ResolveTokenToGuids(p);
                if (pGuids.Contains(bpGuid)) return true;
            }

            return false;
        }

        private static IFeatureSelectionItem ChooseSmartParamFallback(
            List<IFeatureSelectionItem> validItems,
            UnitEntityData unit,
            BuildProfile profile,
            List<string> orderedTokens)
        {
            // 1. Look for any @Param hints anywhere in orderedTokens
            for (int i = 0; i < orderedTokens.Count; i++)
            {
                string tok = orderedTokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                int at = tok.IndexOf('@');
                if (at >= 0)
                {
                    string paramHint = tok.Substring(at + 1).Trim();
                    for (int j = 0; j < validItems.Count; j++)
                    {
                        if (MatchesFeatureParam(validItems[j].Param, paramHint))
                        {
                            return validItems[j];
                        }
                    }
                }
            }

            // 2. If this parametrized selection picks a Spell (e.g. Loremaster Cleric/Druid/Wizard Spell Secret),
            //    match against high-value cross-class spells + profile.PrioritySpells instead of taking Bane/CauseFear!
            bool isSpellParam = false;
            for (int j = 0; j < validItems.Count; j++)
            {
                if (validItems[j].Param != null && validItems[j].Param.Blueprint is BlueprintAbility)
                {
                    isSpellParam = true;
                    break;
                }
            }
            if (isSpellParam)
            {
                List<string> spellPrios = new List<string>();
                spellPrios.Add("Creeping Doom");
                spellPrios.Add("Barkskin");
                spellPrios.Add("Heal");
                spellPrios.Add("Haste");
                spellPrios.Add("Hellfire Ray");
                spellPrios.Add("Chain Lightning");
                spellPrios.Add("Sirocco");
                spellPrios.Add("Greater Heroism");
                spellPrios.Add("Legendary Proportions");
                if (profile != null && profile.PrioritySpells != null)
                {
                    for (int i = 0; i < profile.PrioritySpells.Count; i++) spellPrios.Add(profile.PrioritySpells[i]);
                }
                if (Database != null && Database.GlobalMetaFallbackSpells != null)
                {
                    for (int i = 0; i < Database.GlobalMetaFallbackSpells.Count; i++) spellPrios.Add(Database.GlobalMetaFallbackSpells[i]);
                }
                for (int i = 0; i < spellPrios.Count; i++)
                {
                    string spTok = spellPrios[i];
                    if (string.IsNullOrEmpty(spTok)) continue;
                    HashSet<string> spGuids = ResolveTokenToGuids(spTok);
                    for (int j = 0; j < validItems.Count; j++)
                    {
                        if (validItems[j].Param == null || validItems[j].Param.Blueprint == null) continue;
                        BlueprintAbility ab = validItems[j].Param.Blueprint as BlueprintAbility;
                        if (ab == null) continue;
                        string g = GetBlueprintGuid(ab);
                        if (spGuids.Contains(g) || string.Equals(ab.name, spTok, StringComparison.OrdinalIgnoreCase))
                        {
                            return validItems[j];
                        }
                        string en = GetEnglishNameByGuid(g);
                        if (!string.IsNullOrEmpty(en) && string.Equals(en, spTok, StringComparison.OrdinalIgnoreCase))
                        {
                            return validItems[j];
                        }
                    }
                }
            }

            // 3. Prefer unit's currently equipped main-hand weapon category if available
            try
            {
                if (unit != null && unit.Body != null && unit.Body.PrimaryHand != null && unit.Body.PrimaryHand.HasWeapon)
                {
                    WeaponCategory eqCat = unit.Body.PrimaryHand.Weapon.Blueprint.Category;
                    for (int j = 0; j < validItems.Count; j++)
                    {
                        if (validItems[j].Param != null &&
                            validItems[j].Param.WeaponCategory.HasValue &&
                            validItems[j].Param.WeaponCategory.Value == eqCat)
                        {
                            return validItems[j];
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        // ==================== Spellbook Spell Selection ====================

        public static BlueprintAbility ChooseBestSpell(
            List<BlueprintAbility> candidates,
            BuildProfile profile,
            bool isMythic,
            int targetLevel)
        {
            if (candidates == null || candidates.Count == 0) return null;
            if (candidates.Count == 1) return candidates[0];

            List<string> orderedSpells = new List<string>();
            if (profile != null)
            {
                Dictionary<int, LevelStepPlan> planMap = isMythic ? profile.MythicLevels : profile.NormalLevels;
                if (planMap != null)
                {
                    LevelStepPlan curStep;
                    if (planMap.TryGetValue(targetLevel, out curStep) && curStep != null && curStep.Spells != null)
                    {
                        for (int i = 0; i < curStep.Spells.Count; i++) orderedSpells.Add(curStep.Spells[i]);
                    }
                    for (int lv = 1; lv < targetLevel; lv++)
                    {
                        LevelStepPlan prevStep;
                        if (planMap.TryGetValue(lv, out prevStep) && prevStep != null && prevStep.Spells != null)
                        {
                            for (int i = 0; i < prevStep.Spells.Count; i++) orderedSpells.Add(prevStep.Spells[i]);
                        }
                    }
                }
                if (profile.PrioritySpells != null)
                {
                    for (int i = 0; i < profile.PrioritySpells.Count; i++) orderedSpells.Add(profile.PrioritySpells[i]);
                }
            }
            if (Database != null && Database.GlobalMetaFallbackSpells != null)
            {
                for (int i = 0; i < Database.GlobalMetaFallbackSpells.Count; i++)
                {
                    orderedSpells.Add(Database.GlobalMetaFallbackSpells[i]);
                }
            }

            for (int i = 0; i < orderedSpells.Count; i++)
            {
                string tok = orderedSpells[i];
                if (string.IsNullOrEmpty(tok)) continue;
                HashSet<string> guids = ResolveTokenToGuids(tok);
                for (int j = 0; j < candidates.Count; j++)
                {
                    BlueprintAbility sp = candidates[j];
                    if (sp == null) continue;
                    string g = GetBlueprintGuid(sp);
                    if (guids.Contains(g) || string.Equals(sp.name, tok, StringComparison.OrdinalIgnoreCase))
                    {
                        return sp;
                    }
                    string en = GetEnglishNameByGuid(g);
                    if (!string.IsNullOrEmpty(en) && string.Equals(en, tok, StringComparison.OrdinalIgnoreCase))
                    {
                        return sp;
                    }
                }
            }

            return candidates[0];
        }
    }
}

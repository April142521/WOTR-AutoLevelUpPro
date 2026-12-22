using System;
using System.Collections.Generic;
using System.Reflection;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.GameModes;
using Kingmaker.UI.MVVM._VM.Party;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Alignments;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.Parts;
using UnityEngine;

namespace AutoLevelUpPro
{
    public static class LevelUpEngine
    {
        private const int MaxLogEntries = 1500;
        // Natural campaign Mythic-to-CharacterLevel interleaving thresholds:
        // Ensures MR1 (e.g. Daeran Second Mystery Nature) triggers at Lv6 before Lv7 Revelation,
        // MR2 triggers at Lv11 after Greybor/Seelah Armor Focus & Ember Empower, MR4 triggers at Lv12 before Lv13 Trickster Crit!
        private static readonly int[] MythicUnlockCharLevel = new int[] { 0, 6, 11, 12, 12, 14, 16, 17, 18, 19, 20 };
        private static readonly List<string> _recentLogs = new List<string>();
        private static readonly Dictionary<string, float> _bgUnitFailCooldown =
            new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private static bool _backgroundSweepRequested;
        private static float _nextAllowedSweepTime;
        private static bool _isLevelingNow;
        private static bool _silentRespecInProgress;
        private static bool _silentRespecCommittedFlag;
        private static MethodInfo _updateLevelUpFieldMethod;
        private static bool _updateLevelUpFieldSearched;

        public static bool IsSilentRespecInProgress
        {
            get { return _silentRespecInProgress; }
        }

        public static void NotifySilentRespecCommitted(string unitName)
        {
            _silentRespecCommittedFlag = true;
            AddLog("Silent Respec completed (Level-Up UI skipped): " + (unitName ?? "Unit"));
        }

        public static bool CanSilentRespec(UnitEntityData unit)
        {
            if (unit == null || unit.Descriptor == null || unit.Progression == null) return false;
            try
            {
                if (unit.IsDisposed) return false;
                if (IsRealMainCharacter(unit) || unit.IsMainCharacter) return false;
                if (unit.IsPet) return false;
                if (UnitHelper.IsCustomCompanion(unit)) return false;
                if (unit.Descriptor.State != null && unit.Descriptor.State.IsFinallyDead) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool SilentRespecCompanion(UnitEntityData unit, Action successCallback)
        {
            if (!CanSilentRespec(unit))
            {
                AddLog("Silent Respec skipped: only Story Companions support silent respec (MC/Merc require CharGen, Pets reset with master).");
                return false;
            }
            if (_isLevelingNow || _silentRespecInProgress) return false;

            _silentRespecInProgress = true;
            _silentRespecCommittedFlag = false;
            try
            {
                UnitHelper.Respec(unit, successCallback);
                if (_silentRespecCommittedFlag)
                {
                    RefreshAllHudArrows();
                    return true;
                }
                AddLog("Silent Respec did not commit for " + unit.CharacterName + ".");
                return false;
            }
            catch (Exception ex)
            {
                AddLog("Silent Respec exception on " + unit.CharacterName + ": " + ex.Message);
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("SilentRespecCompanion error: " + ex);
                }
                return false;
            }
            finally
            {
                _silentRespecInProgress = false;
            }
        }

        private static readonly StatType[] AllSkills = new StatType[]
        {
            StatType.SkillPerception,
            StatType.SkillMobility,
            StatType.SkillAthletics,
            StatType.SkillPersuasion,
            StatType.SkillKnowledgeArcana,
            StatType.SkillKnowledgeWorld,
            StatType.SkillLoreNature,
            StatType.SkillLoreReligion,
            StatType.SkillThievery,
            StatType.SkillStealth,
            StatType.SkillUseMagicDevice
        };

        private static readonly StatType[] AllAttributes = new StatType[]
        {
            StatType.Strength,
            StatType.Dexterity,
            StatType.Constitution,
            StatType.Intelligence,
            StatType.Wisdom,
            StatType.Charisma
        };

        public static List<string> RecentLogs
        {
            get { return _recentLogs; }
        }

        public static void RequestBackgroundSweep(float delaySeconds)
        {
            _backgroundSweepRequested = true;
            float target = Time.unscaledTime + delaySeconds;
            if (target > _nextAllowedSweepTime)
            {
                _nextAllowedSweepTime = target;
            }
        }

        public static void ClearLogs()
        {
            _recentLogs.Clear();
        }

        public static string ExportLogsToFile()
        {
            try
            {
                if (Main.ModEntry == null || string.IsNullOrEmpty(Main.ModEntry.Path)) return "";
                string dir = System.IO.Path.Combine(Main.ModEntry.Path, "Builds");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "AutoLevelUpPro_LevelUpLog.txt");
                List<string> lines = new List<string>();
                lines.Add("=== AutoLevelUpPro WOTR Level-Up Log (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ") ===");
                // Export in chronological order (oldest -> newest)
                for (int i = _recentLogs.Count - 1; i >= 0; i--)
                {
                    lines.Add(_recentLogs[i]);
                }
                System.IO.File.WriteAllLines(path, lines.ToArray(), System.Text.Encoding.UTF8);
                return path;
            }
            catch
            {
                return "";
            }
        }

        public static bool IsStandardAnimalCompanion(UnitEntityData unit)
        {
            if (unit == null || !unit.IsPet) return false;
            try
            {
                UnitPartPet petPart = unit.Get<UnitPartPet>();
                if (petPart != null)
                {
                    return petPart.Type == PetType.AnimalCompanion;
                }
            }
            catch
            {
            }
            return true;
        }

        private static void AddLog(string message)
        {
            string stamped = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
            _recentLogs.Insert(0, stamped);
            while (_recentLogs.Count > MaxLogEntries)
            {
                _recentLogs.RemoveAt(_recentLogs.Count - 1);
            }
            if (Main.ModEntry != null)
            {
                Main.ModEntry.Logger.Log(message);
            }
        }

        public static bool IsRealMainCharacter(UnitEntityData u)
        {
            if (u == null) return false;
            try
            {
                if (!u.IsMainCharacter) return false;
                if (Game.HasInstance && Game.Instance.Player != null)
                {
                    UnitEntityData realMc = Game.Instance.Player.MainCharacter.Value;
                    if (realMc != null)
                    {
                        return object.ReferenceEquals(u, realMc);
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string GetUnitIdentifierKey(UnitEntityData unit)
        {
            if (unit == null) return "";
            if (IsRealMainCharacter(unit)) return "MAIN_CHARACTER";
            if (!string.IsNullOrEmpty(unit.UniqueId)) return unit.UniqueId;
            return BuildMatcher.GetBlueprintGuid(unit.Blueprint);
        }

        public static bool IsRealManageableUnit(UnitEntityData u)
        {
            return IsRealManageableUnitInternal(u, 0);
        }

        private static bool IsRealManageableUnitInternal(UnitEntityData u, int depth)
        {
            if (u == null || depth > 3) return false;
            try
            {
                if (u.IsDisposed) return false;

                // CRITICAL Owlcat engine gotcha (present in both WOTR & RT):
                // m_IsCloneOfManeCharacter / IsCloneOfMainCharacter must NEVER be checked before IsRealMainCharacter!
                if (IsRealMainCharacter(u)) return true;
                if (u.IsMainCharacter) return false; // Clone claiming IsMainCharacter
                if (u.IsCloneOfMainCharacter) return false;

                if (u.IsPet)
                {
                    UnitEntityData master = u.Master;
                    if (master == null || !IsRealManageableUnitInternal(master, depth + 1))
                    {
                        return false;
                    }
                    UnitPartPetMaster pm = master.Get<UnitPartPetMaster>();
                    if (pm != null && !string.IsNullOrEmpty(u.UniqueId) && pm.IsExPet(u.UniqueId))
                    {
                        return false;
                    }
                    return true;
                }

                UnitPartCompanion comp = u.Get<UnitPartCompanion>();
                if (comp == null) return false;
                if (comp.State != CompanionState.InParty &&
                    comp.State != CompanionState.Remote &&
                    comp.State != CompanionState.InPartyDetached)
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static List<UnitEntityData> GetAllManageableUnits()
        {
            List<UnitEntityData> result = new List<UnitEntityData>();
            if (!Game.HasInstance || Game.Instance.Player == null) return result;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Always pin Main Character first
            UnitEntityData mc = Game.Instance.Player.MainCharacter.Value;
            TryAddUnitWithPets(mc, result, seen);

            // Active party + pets
            if (Game.Instance.Player.Party != null)
            {
                for (int i = 0; i < Game.Instance.Player.Party.Count; i++)
                {
                    TryAddUnitWithPets(Game.Instance.Player.Party[i], result, seen);
                }
            }
            if (Game.Instance.Player.PartyAndPets != null)
            {
                for (int i = 0; i < Game.Instance.Player.PartyAndPets.Count; i++)
                {
                    TryAddUnitWithPets(Game.Instance.Player.PartyAndPets[i], result, seen);
                }
            }

            // Bench / Remote companions + their pets
            if (Game.Instance.Player.RemoteCompanions != null)
            {
                foreach (UnitEntityData rc in Game.Instance.Player.RemoteCompanions)
                {
                    TryAddUnitWithPets(rc, result, seen);
                }
            }

            return result;
        }

        private static void TryAddUnitWithPets(UnitEntityData u, List<UnitEntityData> list, HashSet<string> seen)
        {
            if (u == null) return;
            if (!IsRealManageableUnit(u)) return;
            string key = GetUnitIdentifierKey(u);
            if (!string.IsNullOrEmpty(key) && seen.Add(key))
            {
                list.Add(u);
            }

            // Also collect pets directly from master (even when master is on bench)
            try
            {
                if (!u.IsPet && u.Pets != null)
                {
                    for (int i = 0; i < u.Pets.Count; i++)
                    {
                        UnitEntityData pet = u.Pets[i].Entity;
                        if (pet != null && IsRealManageableUnit(pet))
                        {
                            string pKey = GetUnitIdentifierKey(pet);
                            if (!string.IsNullOrEmpty(pKey) && seen.Add(pKey))
                            {
                                list.Add(pet);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static bool CanUnitLevelUpNormal(UnitEntityData unit)
        {
            if (unit == null || unit.Descriptor == null || unit.Progression == null) return false;
            try
            {
                if (unit.Descriptor.State != null && unit.Descriptor.State.IsDead) return false;
                return LevelUpController.CanLevelUp(unit.Descriptor, false);
            }
            catch
            {
                return false;
            }
        }

        public static bool CanUnitLevelUpMythic(UnitEntityData unit)
        {
            if (unit == null || unit.Descriptor == null || unit.Progression == null) return false;
            try
            {
                if (unit.Descriptor.State != null && unit.Descriptor.State.IsDead) return false;
                return LevelUpController.CanLevelUpMythic(unit.Descriptor, false);
            }
            catch
            {
                return false;
            }
        }

        public static bool CanUnitLevelUpAny(UnitEntityData unit)
        {
            return CanUnitLevelUpNormal(unit) || CanUnitLevelUpMythic(unit);
        }

        public static bool IsSafeForBackgroundLevelUp()
        {
            if (!Game.HasInstance) return false;
            Game game = Game.Instance;
            if (game.Player == null) return false;
            if (game.Player.IsInCombat) return false;
            if (game.LevelUpController != null && !game.LevelUpController.Committed && !game.LevelUpController.Stopped) return false;

            try
            {
                if (LoadingProcess.Instance != null &&
                    (LoadingProcess.Instance.IsLoadingInProcess || LoadingProcess.Instance.IsLoadingScreenActive))
                {
                    return false;
                }
            }
            catch
            {
            }

            GameModeType mode = game.CurrentMode;
            return mode == GameModeType.Default ||
                   mode == GameModeType.GlobalMap ||
                   mode == GameModeType.Kingdom ||
                   mode == GameModeType.KingdomSettlement;
        }

        private static bool ShouldAutoLevelInBackground(UnitEntityData unit, bool isMythic)
        {
            if (unit == null || Main.Settings == null) return false;
            if (Main.Settings.IsUnitExcluded(GetUnitIdentifierKey(unit))) return false;
            if (isMythic && !Main.Settings.AutoLevelMythicInBackground) return false;

            if (IsRealMainCharacter(unit)) return Main.Settings.AutoLevelPlayerInBackground;
            if (unit.IsPet) return Main.Settings.AutoLevelPetsInBackground;
            return Main.Settings.AutoLevelCompanionsInBackground;
        }

        public static void ClearBackgroundCooldowns()
        {
            _bgUnitFailCooldown.Clear();
        }

        private static bool ShouldDoMythicNext(UnitEntityData unit, bool canNormal, bool canMythic)
        {
            if (!canMythic) return false;
            if (!canNormal) return true;
            int nextMr = unit.Progression.MythicLevel + 1;
            int curLv = unit.Progression.CharacterLevel;
            int threshold = (nextMr >= 1 && nextMr < MythicUnlockCharLevel.Length)
                ? MythicUnlockCharLevel[nextMr]
                : 20;
            return curLv >= threshold;
        }

        public static void OnUpdate()
        {
            if (!Main.Enabled || _isLevelingNow || Main.Settings == null) return;

            bool anyEnabled = Main.Settings.AutoLevelCompanionsInBackground ||
                              Main.Settings.AutoLevelPetsInBackground ||
                              Main.Settings.AutoLevelPlayerInBackground ||
                              Main.Settings.AutoLevelMythicInBackground;
            if (!anyEnabled)
            {
                _backgroundSweepRequested = false;
                return;
            }

            if (Time.unscaledTime < _nextAllowedSweepTime) return;
            if (!IsSafeForBackgroundLevelUp())
            {
                _nextAllowedSweepTime = Time.unscaledTime + 1.5f;
                return;
            }

            if (!_backgroundSweepRequested)
            {
                _nextAllowedSweepTime = Time.unscaledTime + 4.0f;
            }

            try
            {
                List<UnitEntityData> units = GetAllManageableUnits();
                bool didWork = false;
                float now = Time.unscaledTime;
                for (int i = 0; i < units.Count; i++)
                {
                    UnitEntityData u = units[i];
                    string uKey = GetUnitIdentifierKey(u);
                    float coolUntil;
                    if (!string.IsNullOrEmpty(uKey) && _bgUnitFailCooldown.TryGetValue(uKey, out coolUntil) && now < coolUntil)
                    {
                        continue;
                    }

                    bool canN = CanUnitLevelUpNormal(u) && ShouldAutoLevelInBackground(u, false);
                    bool canM = CanUnitLevelUpMythic(u) && ShouldAutoLevelInBackground(u, true);
                    if (!canN && !canM) continue;

                    bool doMythic = ShouldDoMythicNext(u, canN, canM);
                    if (LevelUpSingleStep(u, doMythic, false))
                    {
                        if (!string.IsNullOrEmpty(uKey)) _bgUnitFailCooldown.Remove(uKey);
                        didWork = true;
                        break;
                    }
                    else
                    {
                        // Back off stuck units (e.g. alignment-locked Paladin) for 60s so they never spam logs or block others
                        if (!string.IsNullOrEmpty(uKey)) _bgUnitFailCooldown[uKey] = now + 60.0f;
                    }
                }

                if (didWork)
                {
                    _backgroundSweepRequested = true;
                    _nextAllowedSweepTime = Time.unscaledTime + 0.15f;
                }
                else
                {
                    _backgroundSweepRequested = false;
                    _nextAllowedSweepTime = Time.unscaledTime + 3.0f;
                }
            }
            catch (Exception ex)
            {
                _backgroundSweepRequested = false;
                _nextAllowedSweepTime = Time.unscaledTime + 5.0f;
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("Background sweep error: " + ex);
                }
            }
        }

        public static int LevelUpAllAvailable(UnitEntityData unit, bool includeMythic)
        {
            if (unit == null) return 0;
            int count = 0;
            int safety = 0;
            while (safety < 40)
            {
                safety++;
                bool canNormal = CanUnitLevelUpNormal(unit);
                bool canMythic = includeMythic && CanUnitLevelUpMythic(unit);
                if (!canNormal && !canMythic) break;

                bool doMythicNext = ShouldDoMythicNext(unit, canNormal, canMythic);
                if (doMythicNext)
                {
                    if (!LevelUpSingleStep(unit, true, true)) break;
                    count++;
                }
                else
                {
                    if (!LevelUpSingleStep(unit, false, true)) break;
                    count++;
                }
            }
            return count;
        }

        public static int LevelUpEntireRoster(bool includePlayer, bool includeMythic)
        {
            List<UnitEntityData> units = GetAllManageableUnits();
            int total = 0;
            for (int i = 0; i < units.Count; i++)
            {
                UnitEntityData u = units[i];
                if (!includePlayer && IsRealMainCharacter(u)) continue;
                if (Main.Settings != null && Main.Settings.IsUnitExcluded(GetUnitIdentifierKey(u))) continue;
                total += LevelUpAllAvailable(u, includeMythic);
            }
            // Second pass: catch any newly spawned Lv.0 pets created during masters' level-ups!
            List<UnitEntityData> postUnits = GetAllManageableUnits();
            for (int i = 0; i < postUnits.Count; i++)
            {
                UnitEntityData u = postUnits[i];
                if (u == null || !u.IsPet) continue;
                if (Main.Settings != null && Main.Settings.IsUnitExcluded(GetUnitIdentifierKey(u))) continue;
                if (CanUnitLevelUpNormal(u))
                {
                    total += LevelUpAllAvailable(u, includeMythic);
                }
            }
            RefreshAllHudArrows();
            return total;
        }

        public static int SilentRespecAllCompanions(bool autoLevelUp, bool includeMythic, out int totalLevels)
        {
            totalLevels = 0;
            List<UnitEntityData> snapshot = GetAllManageableUnits();
            List<UnitEntityData> targets = new List<UnitEntityData>();
            for (int i = 0; i < snapshot.Count; i++)
            {
                UnitEntityData u = snapshot[i];
                if (u == null) continue;
                if (IsRealMainCharacter(u) || u.IsPet) continue;
                if (Main.Settings != null && Main.Settings.IsUnitExcluded(GetUnitIdentifierKey(u))) continue;
                if (CanSilentRespec(u))
                {
                    targets.Add(u);
                }
            }

            int respecCount = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                UnitEntityData u = targets[i];
                if (u == null || u.IsDisposed) continue;
                if (SilentRespecCompanion(u, null))
                {
                    respecCount++;
                    if (autoLevelUp)
                    {
                        totalLevels += LevelUpAllAvailable(u, includeMythic);
                    }
                }
            }

            // If auto-leveling, also level up all Animal Companions (including newly spawned Lv.0 pets!)
            if (autoLevelUp)
            {
                List<UnitEntityData> postUnits = GetAllManageableUnits();
                for (int i = 0; i < postUnits.Count; i++)
                {
                    UnitEntityData p = postUnits[i];
                    if (p == null || p.IsDisposed || !p.IsPet) continue;
                    if (Main.Settings != null && Main.Settings.IsUnitExcluded(GetUnitIdentifierKey(p))) continue;
                    if (CanUnitLevelUpNormal(p))
                    {
                        totalLevels += LevelUpAllAvailable(p, includeMythic);
                    }
                }
            }

            RefreshAllHudArrows();
            ClearBackgroundCooldowns();
            if (!autoLevelUp)
            {
                RequestBackgroundSweep(0.8f);
            }
            return respecCount;
        }

        public static bool TriggerMainCharacterVanillaRespec()
        {
            try
            {
                if (!Game.HasInstance || Game.Instance.Player == null) return false;
                UnitEntityData mc = Game.Instance.Player.MainCharacter.Value;
                if (mc == null || mc.IsDisposed) return false;
                AddLog("Opening vanilla CharGen Respec for Main Character: " + mc.CharacterName);
                UnitHelper.Respec(mc, null);
                return true;
            }
            catch (Exception ex)
            {
                AddLog("MC Respec exception: " + ex.Message);
                return false;
            }
        }

        public static bool LevelUpSingleStep(UnitEntityData unit, bool isMythic, bool isManual)
        {
            if (unit == null || _isLevelingNow) return false;
            if (!Game.HasInstance || Game.Instance.Player == null) return false;
            if (Game.Instance.LevelUpController != null &&
                !Game.Instance.LevelUpController.Committed &&
                !Game.Instance.LevelUpController.Stopped)
            {
                if (isManual) AddLog("Skipped " + unit.CharacterName + ": Level-Up UI is currently open.");
                return false;
            }

            if (isMythic)
            {
                if (!CanUnitLevelUpMythic(unit)) return false;
            }
            else
            {
                if (!CanUnitLevelUpNormal(unit)) return false;
            }

            _isLevelingNow = true;
            LevelUpController controller = null;
            try
            {
                BuildProfile profile = BuildMatcher.ResolveBuildForUnit(unit);
                LevelUpState.CharBuildMode mode = isMythic
                    ? LevelUpState.CharBuildMode.Mythic
                    : LevelUpState.CharBuildMode.LevelUp;

                int nextLevel = isMythic
                    ? (unit.Progression.MythicLevel + 1)
                    : (unit.Progression.CharacterLevel + 1);

                LevelStepPlan stepPlan = null;
                if (profile != null)
                {
                    Dictionary<int, LevelStepPlan> map = isMythic ? profile.MythicLevels : profile.NormalLevels;
                    if (map != null) map.TryGetValue(nextLevel, out stepPlan);
                }

                // CRITICAL: Drop Owlcat's built-in companion auto-level plan BEFORE starting LevelUpController,
                // and pass ignoreSettings: false so Owlcat NEVER auto-applies its vanilla pregen plan over our build!
                try
                {
                    unit.Progression.DropLevelPlans(isMythic);
                }
                catch
                {
                }

                controller = LevelUpController.Start(unit, mode, false, false);
                if (controller == null || controller.State == null)
                {
                    AddLog("Failed " + unit.CharacterName + ": LevelUpController.Start returned null.");
                    return false;
                }

                // Double-guard: if a plan was still active, clear it cleanly
                if (controller.FollowPlan)
                {
                    controller.ChangePlan(true, true, true, false);
                }

                // Handle brand-new Pet Lv.0 -> Lv.1 mandatory flags:
                // When an Animal Companion starts at CharacterLevel == 0, LevelUpState..ctor sets CharGen flags
                // (StatsDistribution / Race / Portrait / Gender / Voice / Name) even though Pets already have
                // fixed race, portrait, voice, and base stats baked into their BlueprintUnit!
                if (unit.IsPet && unit.Progression.CharacterLevel == 0)
                {
                    controller.State.CanSelectRace = false;
                    controller.State.CanSelectRaceStat = false;
                    controller.State.CanSelectPortrait = false;
                    controller.State.CanSelectGender = false;
                    controller.State.CanSelectVoice = false;
                    controller.State.CanSelectAlignment = false;
                    if (controller.State.StatsDistribution != null)
                    {
                        controller.State.StatsDistribution.Start(0);
                    }
                    if (controller.State.CanSelectName)
                    {
                        string desiredName = !string.IsNullOrEmpty(unit.CharacterName) ? unit.CharacterName : "Companion";
                        controller.SelectName(desiredName);
                        controller.State.CanSelectName = false;
                    }
                }
                else
                {
                    if (controller.State.CanSelectName)
                    {
                        string desiredName = !string.IsNullOrEmpty(unit.CharacterName) ? unit.CharacterName : "Companion";
                        controller.SelectName(desiredName);
                    }
                    if (controller.State.CanSelectAlignment && unit.Alignment != null)
                    {
                        try
                        {
                            controller.SelectAlignment(unit.Alignment.ValueRaw);
                        }
                        catch
                        {
                        }
                    }
                }

                // 1. Select Class & Optional Archetype (handles non-Lawful archetypes like Drunken Master atomically!)
                BlueprintCharacterClass chosenClass = SelectTargetClass(unit, controller, profile, stepPlan, isMythic);
                if (chosenClass == null)
                {
                    AddLog("Stopped " + unit.CharacterName + " (" + (isMythic ? "MR" : "Lv") + nextLevel + "): no valid class available.");
                    controller.Stop();
                    return false;
                }

                // 2. Spend Attribute Point (Lv 4/8/12/16/20)
                if (controller.State.AttributePoints > 0)
                {
                    SpendTargetAttributePoint(unit, controller, profile, stepPlan);
                }

                // 3. Spend Skill Points (overflow-safe for modified INT!)
                if (controller.State.SkillPointsRemaining > 0)
                {
                    SpendAllSkillPoints(unit, controller, profile);
                }

                // 4. Resolve Feature Selections iteratively (sub-selections like Domain/Secret/ParametrizedFeature spawn dynamically!)
                // Priority order per pass:
                //   0 = Child BlueprintParametrizedFeature (assign @Param immediately before any second feat slot!)
                //   1 = Child/narrow selections (sel.Parent != null or non-general feat selection, e.g. SlayerTalent/CombatStyle -> unlocks Manyshot!)
                //   2 = General feat selections (BasicFeatSelection / FighterFeatSelection / MythicFeatSelection)
                int featPass = 0;
                List<string> pickedFeatNames = new List<string>();
                while (featPass < 36)
                {
                    featPass++;
                    List<FeatureSelectionState> sels = controller.State.Selections;
                    if (sels == null) break;

                    FeatureSelectionState bestSel = null;
                    int bestPri = 99;
                    for (int i = 0; i < sels.Count; i++)
                    {
                        FeatureSelectionState sel = sels[i];
                        if (sel == null || sel.Selected) continue;
                        if (!sel.CanSelectAnything(controller.State, controller.Preview ?? unit, false))
                        {
                            continue;
                        }
                        int pri = GetSelectionPriority(sel);
                        if (pri < bestPri)
                        {
                            bestPri = pri;
                            bestSel = sel;
                            if (pri == 0) break;
                        }
                    }

                    if (bestSel == null) break;

                    IFeatureSelectionItem item = BuildMatcher.ChooseBestFeatureItem(
                        unit, controller, bestSel, profile, isMythic, nextLevel);
                    if (item != null && controller.SelectFeature(bestSel, item))
                    {
                        string fn = FormatSelectionItemName(item);
                        if (!string.IsNullOrEmpty(fn)) pickedFeatNames.Add(fn);
                    }
                    else
                    {
                        break;
                    }
                }

                // Re-check skill points in case a selected feat/class feature granted bonus skill points (e.g. Skilled)
                if (controller.State.SkillPointsRemaining > 0)
                {
                    SpendAllSkillPoints(unit, controller, profile);
                }

                // 5. Resolve Spellbook Selections
                List<string> pickedSpellNames = new List<string>();
                SelectAllSpells(unit, controller, profile, isMythic, nextLevel, pickedSpellNames);

                // CRITICAL: Every SelectClass / AddArchetype / SelectFeature triggers UpdatePreview(),
                // which reconstructs controller.State from scratch! So for Lv.0 -> Lv.1 Pets we MUST clear
                // the erroneous CharGen flags AFTER all actions are added, right before IsComplete().
                if (unit.IsPet && unit.Progression.CharacterLevel == 0)
                {
                    controller.State.CanSelectRace = false;
                    controller.State.CanSelectRaceStat = false;
                    controller.State.CanSelectPortrait = false;
                    controller.State.CanSelectGender = false;
                    controller.State.CanSelectVoice = false;
                    controller.State.CanSelectAlignment = false;
                    controller.State.CanSelectName = false;
                    if (controller.State.StatsDistribution != null)
                    {
                        controller.State.StatsDistribution.Start(0);
                    }
                }

                // 6. Verify completion & Commit
                if (!controller.State.IsComplete())
                {
                    string diag = BuildIncompleteDiagnostic(controller, unit);
                    AddLog("Incomplete " + unit.CharacterName + " " + (isMythic ? "MR" : "Lv") + nextLevel +
                           " (" + chosenClass.name + "): " + diag);
                    controller.Stop();
                    return false;
                }

                controller.Commit();
                RefreshHudLevelUpArrows(unit);

                string archSuffix = "";
                BlueprintArchetype selArch = controller.TryGetSeletedArchetype();
                if (selArch != null) archSuffix = "/" + selArch.name;

                string featSummary = pickedFeatNames.Count > 0 ? (" | +" + string.Join(", +", pickedFeatNames.ToArray())) : "";
                string spellSummary = pickedSpellNames.Count > 0 ? (" | Spells:" + string.Join(",", pickedSpellNames.ToArray())) : "";

                AddLog(string.Format(
                    "{0} -> {1}{2} ({3}{4}){5}{6} [{7}]",
                    unit.CharacterName,
                    isMythic ? "MR" : "Lv",
                    nextLevel,
                    chosenClass.name,
                    archSuffix,
                    featSummary,
                    spellSummary,
                    profile != null ? profile.Id : "fallback"));
                return true;
            }
            catch (Exception ex)
            {
                AddLog("Exception leveling " + unit.CharacterName + ": " + ex.Message);
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("LevelUpSingleStep error on " + unit.CharacterName + ": " + ex);
                }
                try
                {
                    if (controller != null && !controller.Committed && !controller.Stopped)
                    {
                        controller.Stop();
                    }
                }
                catch
                {
                }
                return false;
            }
            finally
            {
                try
                {
                    if (controller != null && Game.HasInstance && object.ReferenceEquals(Game.Instance.LevelUpController, controller))
                    {
                        Game.Instance.LevelUpController = null;
                    }
                }
                catch
                {
                }
                _isLevelingNow = false;
            }
        }

        private static BlueprintCharacterClass SelectTargetClass(
            UnitEntityData unit,
            LevelUpController controller,
            BuildProfile profile,
            LevelStepPlan stepPlan,
            bool isMythic)
        {
            // If engine already auto-selected a class (e.g. Mythic Companion / obligatory mythic), check if we should keep or override
            if (controller.State.SelectedClass != null && controller.State.IsClassAutoselect)
            {
                return controller.State.SelectedClass;
            }

            if (isMythic)
            {
                // Obligatory mythic class (e.g. MR1 Mythic Hero, MR3 chosen path, Companion Mythic)
                if (controller.State.NextObligatoryMythicClass != null)
                {
                    if (controller.SelectClass(controller.State.NextObligatoryMythicClass, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }

                // Planned mythic class
                if (stepPlan != null && !string.IsNullOrEmpty(stepPlan.Class))
                {
                    BlueprintCharacterClass mc = BuildMatcher.ResolveClass(stepPlan.Class);
                    if (mc != null && controller.SelectClass(mc, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }

                // Continue existing mythic class (e.g. Angel/Lich/MythicCompanion)
                ClassData curMythic = unit.Progression.GetCurrentMythicClass();
                if (curMythic != null && curMythic.CharacterClass != null)
                {
                    if (controller.SelectClass(curMythic.CharacterClass, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }

                // Default companion mythic class
                try
                {
                    BlueprintCharacterClass mythComp = Game.Instance.BlueprintRoot.Progression.MythicCompanionClass;
                    if (!IsRealMainCharacter(unit) && mythComp != null && controller.SelectClass(mythComp, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                    BlueprintCharacterClass mythStart = Game.Instance.BlueprintRoot.Progression.MythicStartingClass;
                    if (mythStart != null && controller.SelectClass(mythStart, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }
                catch
                {
                }
                return controller.State.SelectedClass;
            }

            // Normal level-up
            // 1. Try planned class (+ optional archetype) for this exact level
            if (stepPlan != null && !string.IsNullOrEmpty(stepPlan.Class))
            {
                BlueprintCharacterClass planned = BuildMatcher.ResolveClass(stepPlan.Class);
                if (planned != null)
                {
                    int existingLvl = unit.Progression.GetClassLevel(planned);
                    BlueprintArchetype plannedArch = (!string.IsNullOrEmpty(stepPlan.Archetype) && existingLvl == 0)
                        ? BuildMatcher.ResolveArchetype(planned, stepPlan.Archetype)
                        : null;

                    if (existingLvl == 0 && plannedArch != null)
                    {
                        // Standard attempt first
                        if (controller.SelectClass(planned, true, false))
                        {
                            if (controller.AddArchetype(planned, plannedArch))
                            {
                                return controller.State.SelectedClass;
                            }
                            AddLog("Warning " + unit.CharacterName + ": archetype " + plannedArch.name + " could not be applied.");
                            return controller.State.SelectedClass;
                        }
                        // Alignment-overriding archetype check (e.g. Drunken Master allows Non-Lawful on Monk!)
                        bool hasPrereqAlignment = false;
                        bool archMeets = false;
                        try
                        {
                            archMeets = plannedArch.MeetsPrerequisites(unit.Descriptor, controller.State, out hasPrereqAlignment);
                        }
                        catch
                        {
                        }
                        if (archMeets && hasPrereqAlignment)
                        {
                            if (controller.SelectClass(planned, true, true))
                            {
                                if (controller.AddArchetype(planned, plannedArch))
                                {
                                    return controller.State.SelectedClass;
                                }
                                // Roll back class if archetype failed to attach!
                                try { controller.RemoveClass(); } catch { }
                            }
                        }
                        // Owlcat Undetectable Alignment bug fix (e.g. Broken Trickster mask sets ValueVisible=TrueNeutral while ValueRaw is still LawfulGood!):
                        // If unit's TRUE underlying ValueRaw satisfies the class's alignment requirement, bypass the false Undetectable mask!
                        if (UnitRawAlignmentMatchesWhenUndetectable(unit, planned))
                        {
                            if (controller.SelectClass(planned, true, true))
                            {
                                if (controller.AddArchetype(planned, plannedArch))
                                {
                                    return controller.State.SelectedClass;
                                }
                                try { controller.RemoveClass(); } catch { }
                            }
                        }
                    }
                    else
                    {
                        if (controller.SelectClass(planned, true, false))
                        {
                            return controller.State.SelectedClass;
                        }
                        // Continuing an already-owned class whose attached archetype overrides base alignment (e.g. Drunken Master Lv2+)
                        if (existingLvl > 0 && ClassHasMatchingAlignmentArchetype(unit, controller.State, planned))
                        {
                            if (controller.SelectClass(planned, true, true))
                            {
                                return controller.State.SelectedClass;
                            }
                        }
                        // Owlcat Undetectable Alignment bug fix (Broken Trickster / UndetectableAlignment masking LawfulGood as TrueNeutral)
                        if (UnitRawAlignmentMatchesWhenUndetectable(unit, planned))
                        {
                            if (controller.SelectClass(planned, true, true))
                            {
                                return controller.State.SelectedClass;
                            }
                        }
                    }
                    // Planned class rejected by engine prerequisites (e.g. Alignment mismatch on Paladin/Monk!)
                    string alignStr = (unit.Alignment != null)
                        ? string.Format("{0}(Raw={1},Undetect={2})", unit.Alignment.ValueVisible, unit.Alignment.ValueRaw, (bool)unit.Alignment.Undetectable)
                        : "Unknown";
                    string archName = (plannedArch != null) ? ("/" + plannedArch.name) : "";
                    AddLog("Warning " + unit.CharacterName + " Lv" + (unit.Progression.CharacterLevel + 1) +
                           ": planned " + planned.name + archName + " rejected (Alignment=" + alignStr + "), falling back.");
                }
            }

            // 2. For pets: use AnimalCompanion / existing pet class
            if (unit.IsPet)
            {
                for (int i = 0; i < unit.Progression.Classes.Count; i++)
                {
                    ClassData cd = unit.Progression.Classes[i];
                    if (cd != null && cd.CharacterClass != null && !cd.CharacterClass.IsMythic)
                    {
                        if (controller.SelectClass(cd.CharacterClass, true, false))
                        {
                            return controller.State.SelectedClass;
                        }
                    }
                }
                try
                {
                    BlueprintCharacterClass ac = Game.Instance.BlueprintRoot.Progression.AnimalCompanion;
                    if (ac != null && controller.SelectClass(ac, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }
                catch
                {
                }
            }

            // 3. Fallback: continue highest non-mythic suitable class
            BlueprintCharacterClass maxCls = unit.Progression.GetMaxSuitableNoMythicClass(controller.State);
            if (maxCls != null && controller.SelectClass(maxCls, true, false))
            {
                return controller.State.SelectedClass;
            }

            // 4. Last resort: any existing non-mythic class
            for (int i = 0; i < unit.Progression.Classes.Count; i++)
            {
                ClassData cd = unit.Progression.Classes[i];
                if (cd != null && cd.CharacterClass != null && !cd.CharacterClass.IsMythic)
                {
                    if (controller.SelectClass(cd.CharacterClass, true, false))
                    {
                        return controller.State.SelectedClass;
                    }
                }
            }

            return controller.State.SelectedClass;
        }

        private static int GetSelectionPriority(FeatureSelectionState sel)
        {
            if (sel == null || sel.Selection == null) return 2;
            if (sel.Selection is BlueprintParametrizedFeature) return 0;
            if (sel.Parent != null) return 1;
            SimpleBlueprint bp = sel.Selection as SimpleBlueprint;
            if (bp != null && !string.IsNullOrEmpty(bp.name))
            {
                string n = bp.name;
                // FinesseTraining depends on Weapon Proficiency picked in BasicFeatSelection on the SAME level (e.g. Woljif Lv11 Sawtooth Sabre!)
                if (n.IndexOf("FinesseTraining", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return 3;
                }
                if (n.IndexOf("BasicFeatSelection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("FighterFeatSelection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("MythicFeatSelection", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return 2;
                }
            }
            return 1;
        }

        private static bool UnitRawAlignmentMatchesWhenUndetectable(UnitEntityData unit, BlueprintCharacterClass cls)
        {
            if (unit == null || unit.Alignment == null || cls == null) return false;
            try
            {
                if (!(bool)unit.Alignment.Undetectable) return false;
                Alignment raw = unit.Alignment.ValueRaw;
                bool foundAlignPrereq = false;
                if (cls.ComponentsArray != null)
                {
                    for (int i = 0; i < cls.ComponentsArray.Length; i++)
                    {
                        PrerequisiteAlignment pa = cls.ComponentsArray[i] as PrerequisiteAlignment;
                        if (pa == null) continue;
                        foundAlignPrereq = true;
                        if (!RawAlignmentMatchesMask(raw, pa.Alignment))
                        {
                            return false;
                        }
                    }
                }
                return foundAlignPrereq;
            }
            catch
            {
                return false;
            }
        }

        private static bool RawAlignmentMatchesMask(Alignment raw, AlignmentMaskType mask)
        {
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
                default: return false;
            }
        }

        private static bool ClassHasMatchingAlignmentArchetype(UnitEntityData unit, LevelUpState state, BlueprintCharacterClass cls)
        {
            if (unit == null || unit.Progression == null || cls == null) return false;
            try
            {
                ClassData cd = unit.Progression.GetClassData(cls);
                if (cd == null || cd.Archetypes == null) return false;
                for (int i = 0; i < cd.Archetypes.Count; i++)
                {
                    BlueprintArchetype a = cd.Archetypes[i];
                    if (a == null) continue;
                    bool hasAlign = false;
                    if (a.MeetsPrerequisites(unit.Descriptor, state, out hasAlign) && hasAlign)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static void SpendTargetAttributePoint(
            UnitEntityData unit,
            LevelUpController controller,
            BuildProfile profile,
            LevelStepPlan stepPlan)
        {
            // 1. Exact planned stat for this level
            if (stepPlan != null && !string.IsNullOrEmpty(stepPlan.Stat))
            {
                StatType st;
                if (BuildMatcher.TryParseStatType(stepPlan.Stat, out st) && IsAttributeStat(st))
                {
                    if (controller.SpendAttributePoint(st)) return;
                }
            }

            // 2. Profile attribute priority list
            if (profile != null && profile.Attributes != null)
            {
                for (int i = 0; i < profile.Attributes.Count; i++)
                {
                    StatType st;
                    if (BuildMatcher.TryParseStatType(profile.Attributes[i], out st) && IsAttributeStat(st))
                    {
                        if (controller.SpendAttributePoint(st)) return;
                    }
                }
            }

            // 3. Highest current base attribute fallback
            StatType best = StatType.Strength;
            int bestVal = -1;
            for (int i = 0; i < AllAttributes.Length; i++)
            {
                ModifiableValue mv = unit.Descriptor.Stats.GetStat(AllAttributes[i]);
                int val = mv != null ? mv.BaseValue : 0;
                if (val > bestVal)
                {
                    bestVal = val;
                    best = AllAttributes[i];
                }
            }
            if (controller.SpendAttributePoint(best)) return;

            for (int i = 0; i < AllAttributes.Length; i++)
            {
                if (controller.SpendAttributePoint(AllAttributes[i])) return;
            }
        }

        private static bool IsAttributeStat(StatType st)
        {
            return st == StatType.Strength ||
                   st == StatType.Dexterity ||
                   st == StatType.Constitution ||
                   st == StatType.Intelligence ||
                   st == StatType.Wisdom ||
                   st == StatType.Charisma;
        }

        private static void SpendAllSkillPoints(UnitEntityData unit, LevelUpController controller, BuildProfile profile)
        {
            List<StatType> priority = new List<StatType>();
            if (profile != null && profile.Skills != null)
            {
                for (int i = 0; i < profile.Skills.Count; i++)
                {
                    StatType sk;
                    if (BuildMatcher.TryParseStatType(profile.Skills[i], out sk) && !priority.Contains(sk))
                    {
                        priority.Add(sk);
                    }
                }
            }

            // Append class skills of currently selected class, then existing ranked skills, then all remaining skills
            if (controller.State.SelectedClass != null && controller.State.SelectedClass.ClassSkills != null)
            {
                for (int i = 0; i < controller.State.SelectedClass.ClassSkills.Length; i++)
                {
                    StatType cs = controller.State.SelectedClass.ClassSkills[i];
                    if (!priority.Contains(cs)) priority.Add(cs);
                }
            }
            for (int i = 0; i < AllSkills.Length; i++)
            {
                if (!priority.Contains(AllSkills[i])) priority.Add(AllSkills[i]);
            }

            int guard = 0;
            while (controller.State.SkillPointsRemaining > 0 && guard < 100)
            {
                guard++;
                bool spentAny = false;
                for (int i = 0; i < priority.Count; i++)
                {
                    if (controller.State.SkillPointsRemaining <= 0) break;
                    if (controller.SpendSkillPoint(priority[i]))
                    {
                        spentAny = true;
                        break;
                    }
                }
                if (!spentAny) break;
            }
        }

        private static string FormatSelectionItemName(IFeatureSelectionItem item)
        {
            if (item == null || item.Feature == null) return "";
            string baseName = !string.IsNullOrEmpty(item.Feature.Name) ? item.Feature.Name : item.Feature.name;
            if (item.Param != null && !item.Param.IsEmpty)
            {
                if (item.Param.WeaponCategory.HasValue) return baseName + "(" + item.Param.WeaponCategory.Value + ")";
                if (item.Param.SpellSchool.HasValue) return baseName + "(" + item.Param.SpellSchool.Value + ")";
                if (item.Param.StatType.HasValue) return baseName + "(" + item.Param.StatType.Value + ")";
                if (item.Param.Blueprint != null) return baseName + "(" + item.Param.Blueprint.name + ")";
            }
            return baseName;
        }

        private static int SelectAllSpells(
            UnitEntityData unit,
            LevelUpController controller,
            BuildProfile profile,
            bool isMythic,
            int targetLevel,
            List<string> pickedSpellNames)
        {
            int count = 0;
            List<SpellSelectionData> selections = controller.State.SpellSelections;
            if (selections == null || selections.Count == 0) return 0;

            UnitDescriptor previewDesc = controller.Preview != null ? controller.Preview.Descriptor : unit.Descriptor;

            for (int s = 0; s < selections.Count; s++)
            {
                SpellSelectionData sd = selections[s];
                if (sd == null || sd.Spellbook == null || sd.SpellList == null) continue;
                Spellbook book = previewDesc.GetSpellbook(sd.Spellbook);

                // A. Per-level fixed spell slots (Spontaneous casters: Oracle, Sorcerer, Bard, Skald, Hunter, Bloodrager, etc.)
                if (sd.LevelCount != null)
                {
                    for (int spLvl = 0; spLvl < sd.LevelCount.Length; spLvl++)
                    {
                        SpellSelectionData.SpellSelectionState st = sd.LevelCount[spLvl];
                        if (st == null || st.SpellSelections == null) continue;

                        for (int slotIdx = 0; slotIdx < st.SpellSelections.Length; slotIdx++)
                        {
                            if (st.SpellSelections[slotIdx] != null) continue;

                            List<BlueprintAbility> cands = CollectAvailableSpellsForLevel(sd, book, spLvl);
                            BlueprintAbility chosen = BuildMatcher.ChooseBestSpell(cands, profile, isMythic, targetLevel);
                            if (chosen != null)
                            {
                                if (controller.SelectSpell(sd.Spellbook, sd.SpellList, spLvl, chosen, slotIdx))
                                {
                                    count++;
                                    if (pickedSpellNames != null)
                                    {
                                        pickedSpellNames.Add(!string.IsNullOrEmpty(chosen.Name) ? chosen.Name : chosen.name);
                                    }
                                }
                            }
                        }
                    }
                }

                // B. Extra spells (Prepared arcane/alchemist casters: Wizard, Arcanist, Witch, Magus, Alchemist)
                if (sd.ExtraSelected != null && sd.ExtraSelected.Length > 0)
                {
                    for (int slotIdx = 0; slotIdx < sd.ExtraSelected.Length; slotIdx++)
                    {
                        if (sd.ExtraSelected[slotIdx] != null) continue;

                        int maxLvl = sd.ExtraMaxLevel;
                        if (maxLvl <= 0 && book != null) maxLvl = book.MaxSpellLevel;
                        if (maxLvl > 9) maxLvl = 9;

                        BlueprintAbility chosen = null;
                        int chosenLvl = -1;

                        List<BlueprintAbility> allUnlocked = new List<BlueprintAbility>();
                        Dictionary<BlueprintAbility, int> spellLevelLookup = new Dictionary<BlueprintAbility, int>();
                        for (int lvl = maxLvl; lvl >= 1; lvl--)
                        {
                            List<BlueprintAbility> cands = CollectAvailableSpellsForLevel(sd, book, lvl);
                            for (int c = 0; c < cands.Count; c++)
                            {
                                if (!spellLevelLookup.ContainsKey(cands[c]))
                                {
                                    spellLevelLookup[cands[c]] = lvl;
                                    allUnlocked.Add(cands[c]);
                                }
                            }
                        }

                        if (allUnlocked.Count > 0)
                        {
                            chosen = BuildMatcher.ChooseBestSpell(allUnlocked, profile, isMythic, targetLevel);
                            if (chosen != null)
                            {
                                spellLevelLookup.TryGetValue(chosen, out chosenLvl);
                            }
                        }

                        if (chosen != null && chosenLvl >= 0)
                        {
                            bool ok = controller.SelectSpell(sd.Spellbook, sd.SpellList, chosenLvl, chosen, slotIdx);
                            if (!ok)
                            {
                                ok = controller.SelectSpell(sd.Spellbook, sd.SpellList, -1, chosen, slotIdx);
                            }
                            if (ok)
                            {
                                count++;
                                if (pickedSpellNames != null)
                                {
                                    pickedSpellNames.Add(!string.IsNullOrEmpty(chosen.Name) ? chosen.Name : chosen.name);
                                }
                            }
                        }
                    }
                }
            }

            return count;
        }

        private static List<BlueprintAbility> CollectAvailableSpellsForLevel(
            SpellSelectionData sd,
            Spellbook book,
            int spellLevel)
        {
            List<BlueprintAbility> list = new List<BlueprintAbility>();
            if (sd == null || sd.SpellList == null) return list;

            List<BlueprintAbility> levelSpells = sd.SpellList.GetSpells(spellLevel);
            if (levelSpells == null) return list;

            HashSet<BlueprintAbility> alreadyPicked = new HashSet<BlueprintAbility>();
            if (sd.LevelCount != null)
            {
                for (int l = 0; l < sd.LevelCount.Length; l++)
                {
                    if (sd.LevelCount[l] != null && sd.LevelCount[l].SpellSelections != null)
                    {
                        for (int k = 0; k < sd.LevelCount[l].SpellSelections.Length; k++)
                        {
                            if (sd.LevelCount[l].SpellSelections[k] != null)
                            {
                                alreadyPicked.Add(sd.LevelCount[l].SpellSelections[k]);
                            }
                        }
                    }
                }
            }
            if (sd.ExtraSelected != null)
            {
                for (int k = 0; k < sd.ExtraSelected.Length; k++)
                {
                    if (sd.ExtraSelected[k] != null) alreadyPicked.Add(sd.ExtraSelected[k]);
                }
            }

            for (int i = 0; i < levelSpells.Count; i++)
            {
                BlueprintAbility sp = levelSpells[i];
                if (sp == null) continue;
                if (alreadyPicked.Contains(sp)) continue;
                if (book != null && sd.SpellbookContainsSpell(book, spellLevel, sp)) continue;
                if (book != null && book.IsKnown(sp)) continue;
                list.Add(sp);
            }
            return list;
        }

        private static string BuildIncompleteDiagnostic(LevelUpController controller, UnitEntityData unit)
        {
            List<string> reasons = new List<string>();
            LevelUpState st = controller.State;
            if (st.SelectedClass == null) reasons.Add("NoClass");
            if (st.StatsDistribution != null && !st.StatsDistribution.IsComplete()) reasons.Add("StatsDist");
            if (st.CanSelectName) reasons.Add("CanSelectName");
            if (st.CanSelectRace) reasons.Add("CanSelectRace");
            if (st.CanSelectRaceStat) reasons.Add("CanSelectRaceStat");
            if (st.CanSelectAlignment) reasons.Add("CanSelectAlignment");
            if (st.CanSelectPortrait) reasons.Add("CanSelectPortrait");
            if (st.CanSelectGender) reasons.Add("CanSelectGender");
            if (st.CanSelectVoice) reasons.Add("CanSelectVoice");
            if (st.AttributePoints > 0) reasons.Add("AttrPts=" + st.AttributePoints);
            if (!st.IsSkillPointsComplete()) reasons.Add("SkillPts=" + st.SkillPointsRemaining);
            if (st.Selections != null)
            {
                for (int i = 0; i < st.Selections.Count; i++)
                {
                    FeatureSelectionState sel = st.Selections[i];
                    if (sel != null && !sel.Selected)
                    {
                        string sName = sel.Selection != null ? sel.Selection.ToString() : "null";
                        bool canSel = sel.CanSelectAnything(st, controller.Preview ?? unit, false);
                        reasons.Add("Feat(" + sName + ",can=" + canSel + ")");
                    }
                }
            }
            if (st.SpellSelections != null)
            {
                for (int i = 0; i < st.SpellSelections.Count; i++)
                {
                    SpellSelectionData sd = st.SpellSelections[i];
                    if (sd != null && sd.HasEmpty())
                    {
                        reasons.Add("Spell(" + (sd.Spellbook != null ? sd.Spellbook.name : "null") + ")");
                    }
                }
            }
            return reasons.Count > 0 ? string.Join(", ", reasons.ToArray()) : "Unknown";
        }

        public static void RefreshAllHudArrows()
        {
            try
            {
                List<UnitEntityData> units = GetAllManageableUnits();
                for (int i = 0; i < units.Count; i++)
                {
                    RefreshHudLevelUpArrows(units[i]);
                }
            }
            catch
            {
            }
        }

        public static void RefreshHudLevelUpArrows(UnitEntityData unit)
        {
            if (unit == null || !Game.HasInstance) return;
            try
            {
                if (!_updateLevelUpFieldSearched)
                {
                    _updateLevelUpFieldSearched = true;
                    _updateLevelUpFieldMethod = typeof(PartyCharacterVM).GetMethod(
                        "UpdateLevelUpField",
                        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance,
                        null,
                        new Type[] { typeof(UnitEntityData) },
                        null);
                }

                if (_updateLevelUpFieldMethod == null) return;
                if (Game.Instance.RootUiContext == null ||
                    Game.Instance.RootUiContext.InGameVM == null ||
                    Game.Instance.RootUiContext.InGameVM.StaticPartVM == null ||
                    Game.Instance.RootUiContext.InGameVM.StaticPartVM.PartyVM == null)
                {
                    return;
                }

                PartyVM partyVm = Game.Instance.RootUiContext.InGameVM.StaticPartVM.PartyVM;
                InvokeUpdateOnList(partyVm.CharactersVM, unit);
                InvokeUpdateOnList(partyVm.FullCharactersVM, unit);
            }
            catch
            {
            }
        }

        private static void InvokeUpdateOnList(List<PartyCharacterVM> list, UnitEntityData unit)
        {
            if (list == null || _updateLevelUpFieldMethod == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                PartyCharacterVM vm = list[i];
                if (vm != null)
                {
                    try
                    {
                        _updateLevelUpFieldMethod.Invoke(vm, new object[] { unit });
                    }
                    catch
                    {
                    }
                }
            }
        }
    }
}

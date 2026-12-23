using System;
using System.Collections.Generic;
using Kingmaker.Localization;
using Kingmaker.Localization.Shared;

namespace AutoLevelUpPro
{
    public class ModSettings
    {
        public bool AutoLevelCompanionsInBackground = false;
        public bool AutoLevelMythicInBackground = false;
        public bool AutoLevelPetsInBackground = false;
        public bool AutoLevelPlayerInBackground = false;
        public bool AntiSoftlockDeadlockBreaker = true;
        public bool SilentRespecSkipLevelUpUI = true;
        public string SelectedPcBuildId = "";
        public string DefaultPetPreset = "pet_dps_bully"; // pet_dps_bully or pet_tank_bulwark
        public Dictionary<string, string> SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SelectedPetBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string LanguageOverride = "Auto"; // Auto, zhCN, enGB
        public List<string> ExcludedUnitGuids = new List<string>();
        // Phase 3: PF1e Smart Auto-Equip settings
        public bool EquipIncludeMainCharacter = true;
        public bool EquipIncludeBench = false;
        public bool EquipFillEmptyOnly = false;
        public bool EquipAssumePartyBuffs = true;
        public bool EquipSecondaryWeaponSet = false;
        public string EquipWeaponGroupFocusMode = "Auto"; // Auto (detect Weapon Focus Plus), On, Off

        public string GetSelectedCompanionBuildId(string companionKey)
        {
            if (string.IsNullOrEmpty(companionKey) || SelectedCompanionBuildIds == null)
            {
                return null;
            }
            string id;
            if (SelectedCompanionBuildIds.TryGetValue(companionKey, out id))
            {
                return id;
            }
            return null;
        }

        public void SetSelectedCompanionBuildId(string companionKey, string buildId)
        {
            if (string.IsNullOrEmpty(companionKey)) return;
            if (SelectedCompanionBuildIds == null)
            {
                SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            if (string.IsNullOrEmpty(buildId))
            {
                SelectedCompanionBuildIds.Remove(companionKey);
            }
            else
            {
                SelectedCompanionBuildIds[companionKey] = buildId;
            }
        }

        public string GetSelectedPetBuildId(string petKey)
        {
            if (string.IsNullOrEmpty(petKey) || SelectedPetBuildIds == null)
            {
                return null;
            }
            string id;
            if (SelectedPetBuildIds.TryGetValue(petKey, out id))
            {
                return id;
            }
            return null;
        }

        public void SetSelectedPetBuildId(string petKey, string buildId)
        {
            if (string.IsNullOrEmpty(petKey)) return;
            if (SelectedPetBuildIds == null)
            {
                SelectedPetBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            if (string.IsNullOrEmpty(buildId))
            {
                SelectedPetBuildIds.Remove(petKey);
            }
            else
            {
                SelectedPetBuildIds[petKey] = buildId;
            }
        }

        public bool IsUnitExcluded(string unitGuid)
        {
            if (string.IsNullOrEmpty(unitGuid) || ExcludedUnitGuids == null)
            {
                return false;
            }
            for (int i = 0; i < ExcludedUnitGuids.Count; i++)
            {
                if (string.Equals(ExcludedUnitGuids[i], unitGuid, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void SetUnitExcluded(string unitGuid, bool excluded)
        {
            if (string.IsNullOrEmpty(unitGuid)) return;
            if (ExcludedUnitGuids == null)
            {
                ExcludedUnitGuids = new List<string>();
            }
            for (int i = ExcludedUnitGuids.Count - 1; i >= 0; i--)
            {
                if (string.Equals(ExcludedUnitGuids[i], unitGuid, StringComparison.OrdinalIgnoreCase))
                {
                    ExcludedUnitGuids.RemoveAt(i);
                }
            }
            if (excluded)
            {
                ExcludedUnitGuids.Add(unitGuid);
            }
        }
    }

    public class LevelStepPlan
    {
        public string Class;
        public string Archetype;
        public string Stat;
        public List<string> Picks = new List<string>();
        public List<string> Spells = new List<string>();
    }

    public class BuildProfile
    {
        public string Id;
        public string CompanionKey;
        public string PresetSlot; // "A" (cRPG Bro / Classic), "B" (aaathl / Unfair), "PC", "Pet", "Fallback"
        public string NameEn;
        public string NameZh;
        public string DescriptionEn;
        public string DescriptionZh;
        public string SourceTag;
        public string Role;
        public List<string> UnitGuids = new List<string>();
        public List<string> Attributes = new List<string>();
        public List<string> Skills = new List<string>();
        public Dictionary<int, LevelStepPlan> NormalLevels = new Dictionary<int, LevelStepPlan>();
        public Dictionary<int, LevelStepPlan> MythicLevels = new Dictionary<int, LevelStepPlan>();
        public List<string> PriorityFeatures = new List<string>();
        public List<string> PrioritySpells = new List<string>();

        public string GetDisplayName(bool isZh)
        {
            if (isZh && !string.IsNullOrEmpty(NameZh)) return NameZh;
            if (!string.IsNullOrEmpty(NameEn)) return NameEn;
            return Id ?? "Default";
        }

        public string GetDescription(bool isZh)
        {
            if (isZh && !string.IsNullOrEmpty(DescriptionZh)) return DescriptionZh;
            return DescriptionEn ?? "";
        }
    }

    public class BuildsDatabase
    {
        public string Version = "0.1.0";
        public List<BuildProfile> PcBuilds = new List<BuildProfile>();
        public Dictionary<string, BuildProfile> CompanionBuildsA = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, BuildProfile> CompanionBuildsB = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, BuildProfile> PetBuilds = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, BuildProfile> ClassFallbacks = new Dictionary<string, BuildProfile>(StringComparer.OrdinalIgnoreCase);
        public List<string> GlobalMetaFallbackFeatures = new List<string>();
        public List<string> GlobalMetaFallbackMythic = new List<string>();
        public List<string> GlobalMetaFallbackSpells = new List<string>();
    }

    public static class UiText
    {
        public static bool IsChinese()
        {
            if (Main.Settings != null)
            {
                if (string.Equals(Main.Settings.LanguageOverride, "zhCN", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (string.Equals(Main.Settings.LanguageOverride, "enGB", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            try
            {
                return LocalizationManager.CurrentLocale == Locale.zhCN;
            }
            catch
            {
            }
            return false;
        }

        public static string T(string en, string zh)
        {
            return IsChinese() ? zh : en;
        }
    }
}

using System;
using System.Reflection;
using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.MVVM._VM.CharGen;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;

namespace AutoLevelUpPro
{
    public static class Patches
    {
        public static int PatchedCount { get; private set; }

        public static void ApplyAll(Harmony harmony)
        {
            PatchedCount = 0;

            // 1. ToyBox / Modded Class Anti-Softlock Deadlock Breaker on LevelUpState.IsComplete()
            MethodInfo isComplete = typeof(LevelUpState).GetMethod(
                "IsComplete",
                BindingFlags.Public | BindingFlags.Instance);
            if (isComplete != null)
            {
                MethodInfo postfix = typeof(Patches).GetMethod(
                    "LevelUpState_IsComplete_Postfix",
                    BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(isComplete, postfix: new HarmonyMethod(postfix));
                PatchedCount++;
            }

            // 2. Silent Respec Intercept #1: LevelUpConfig.OpenUI() -> commit RespecOnCommit silently without opening CharGen/LevelUp UI
            MethodInfo openUi = typeof(LevelUpConfig).GetMethod(
                "OpenUI",
                BindingFlags.Public | BindingFlags.Instance);
            if (openUi != null)
            {
                MethodInfo prefix = typeof(Patches).GetMethod(
                    "LevelUpConfig_OpenUI_Prefix",
                    BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(openUi, prefix: new HarmonyMethod(prefix));
                PatchedCount++;
            }

            // 3. Silent Respec Intercept #2: CharGenContextVM.HandleRespecInitiate -> bypass RespecWindowVM popup for Story Companions (ToyBox / Hilor)
            MethodInfo respecInit = typeof(CharGenContextVM).GetMethod(
                "HandleRespecInitiate",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new Type[] { typeof(UnitEntityData), typeof(Action) },
                null);
            if (respecInit != null)
            {
                MethodInfo prefix = typeof(Patches).GetMethod(
                    "CharGenContextVM_HandleRespecInitiate_Prefix",
                    BindingFlags.Public | BindingFlags.Static);
                harmony.Patch(respecInit, prefix: new HarmonyMethod(prefix));
                PatchedCount++;
            }

            // 4. Background XP Trigger: UnitProgressionData.GainExperience
            PatchAllOverloads(harmony, typeof(UnitProgressionData), "GainExperience", "Progression_ExperienceChanged_Postfix");

            // 5. Background XP Trigger: UnitProgressionData.AdvanceExperienceTo
            PatchAllOverloads(harmony, typeof(UnitProgressionData), "AdvanceExperienceTo", "Progression_ExperienceChanged_Postfix");

            // 6. Background Mythic XP Trigger: UnitProgressionData.GainMythicExperience
            PatchAllOverloads(harmony, typeof(UnitProgressionData), "GainMythicExperience", "Progression_ExperienceChanged_Postfix");

            // 7. Background Mythic XP Trigger: UnitProgressionData.AdvanceMythicExperience
            PatchAllOverloads(harmony, typeof(UnitProgressionData), "AdvanceMythicExperience", "Progression_ExperienceChanged_Postfix");
        }

        private static void PatchAllOverloads(Harmony harmony, Type targetType, string methodName, string postfixName)
        {
            MethodInfo postfix = typeof(Patches).GetMethod(postfixName, BindingFlags.Public | BindingFlags.Static);
            if (postfix == null) return;

            MethodInfo[] methods = targetType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == methodName)
                {
                    harmony.Patch(methods[i], postfix: new HarmonyMethod(postfix));
                    PatchedCount++;
                }
            }
        }

        public static void LevelUpState_IsComplete_Postfix(LevelUpState __instance, ref bool __result)
        {
            if (__result || __instance == null || !Main.Enabled || Main.Settings == null || !Main.Settings.AntiSoftlockDeadlockBreaker)
            {
                return;
            }

            try
            {
                // Only intervene during normal/mythic level-up (never during full CharGen where race/name/alignment are required)
                if (__instance.Mode != LevelUpState.CharBuildMode.LevelUp &&
                    __instance.Mode != LevelUpState.CharBuildMode.Mythic)
                {
                    return;
                }

                if (__instance.SelectedClass == null) return;
                if (__instance.AttributePoints > 0) return;
                if (!__instance.IsSkillPointsComplete()) return;

                // Check every unselected feature slot: allow completion ONLY if every remaining unselected slot has ZERO valid choices
                if (__instance.Selections != null)
                {
                    for (int i = 0; i < __instance.Selections.Count; i++)
                    {
                        FeatureSelectionState sel = __instance.Selections[i];
                        if (sel == null || sel.Selected) continue;
                        if (__instance.Unit == null || __instance.Unit.Unit == null) return;
                        if (sel.CanSelectAnything(__instance, __instance.Unit.Unit, false))
                        {
                            return; // Still has genuinely selectable choices
                        }
                    }
                }

                // Check every spell selection: allow completion ONLY if every remaining empty spell selection has ZERO selectable spells
                if (__instance.SpellSelections != null)
                {
                    for (int i = 0; i < __instance.SpellSelections.Count; i++)
                    {
                        SpellSelectionData sd = __instance.SpellSelections[i];
                        if (sd == null || !sd.HasEmpty()) continue;
                        if (__instance.Unit == null) return;
                        if (sd.CanSelectAnything(__instance.Unit))
                        {
                            return; // Still has selectable spells
                        }
                    }
                }

                __result = true;
            }
            catch
            {
            }
        }

        public static bool CharGenContextVM_HandleRespecInitiate_Prefix(UnitEntityData character, Action successAction)
        {
            if (!Main.Enabled || Main.Settings == null || !Main.Settings.SilentRespecSkipLevelUpUI)
            {
                return true;
            }
            if (character == null || !LevelUpEngine.CanSilentRespec(character))
            {
                return true; // Let MC / Mercenary open vanilla CharGen UI safely
            }

            try
            {
                bool ok = LevelUpEngine.SilentRespecCompanion(character, successAction);
                if (ok)
                {
                    return false; // Skip RespecWindowVM & Level-Up UI completely
                }
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("HandleRespecInitiate silent intercept error: " + ex);
                }
            }
            return true;
        }

        public static bool LevelUpConfig_OpenUI_Prefix(LevelUpConfig __instance)
        {
            if (__instance == null || __instance.Mode != LevelUpState.CharBuildMode.Respec)
            {
                return true;
            }

            bool wantSilent = LevelUpEngine.IsSilentRespecInProgress ||
                              (Main.Enabled && Main.Settings != null && Main.Settings.SilentRespecSkipLevelUpUI);
            if (!wantSilent)
            {
                return true;
            }

            // Only silently commit units whose vacuum respec template already has CharacterLevel >= 1 (Story Companions).
            // Lv.0 units (Main Character / Custom Mercenaries) require full CharGen (race/portrait/point-buy stats).
            UnitEntityData tempUnit = __instance.Unit;
            if (tempUnit == null || tempUnit.Progression == null || tempUnit.Progression.CharacterLevel < 1)
            {
                return true;
            }

            if (__instance.OnCommit == null)
            {
                return true;
            }

            try
            {
                __instance.OnCommit.Invoke(null);
                if (!tempUnit.IsInState && !tempUnit.IsDisposed)
                {
                    try { tempUnit.Dispose(); } catch { }
                }
                LevelUpEngine.NotifySilentRespecCommitted(tempUnit.CharacterName);
                LevelUpEngine.RefreshAllHudArrows();
                return false;
            }
            catch (Exception ex)
            {
                if (Main.ModEntry != null)
                {
                    Main.ModEntry.Logger.Error("LevelUpConfig.OpenUI silent respec error: " + ex);
                }
                return true;
            }
        }

        public static void Progression_ExperienceChanged_Postfix()
        {
            if (!Main.Enabled || Main.Settings == null) return;
            if (Main.Settings.AutoLevelCompanionsInBackground ||
                Main.Settings.AutoLevelMythicInBackground ||
                Main.Settings.AutoLevelPetsInBackground ||
                Main.Settings.AutoLevelPlayerInBackground)
            {
                LevelUpEngine.RequestBackgroundSweep(1.2f);
            }
        }
    }
}

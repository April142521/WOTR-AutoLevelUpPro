using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Newtonsoft.Json;
using UnityEngine;
using UnityModManagerNet;

namespace AutoLevelUpPro
{
    public static class Main
    {
        public const string HarmonyId = "com.miyaz.wotr.autoleveluppro";

        public static bool Enabled { get; private set; }
        public static UnityModManager.ModEntry ModEntry { get; private set; }
        public static ModSettings Settings { get; private set; }

        private static Harmony _harmony;
        private static string _settingsPath;
        private static bool _showPcPresets = false;
        private static bool _showDualPresets = true;
        private static bool _showCustomImport = false;
        private static bool _showAutoEquip = true;
        private static bool _showEquipLogs = true;
        private static bool _showLogs = true;
        private static Vector2 _equipLogScrollPos = Vector2.zero;
        private static Vector2 _logScrollPos = Vector2.zero;
        private static Vector2 _importBoxScrollPos = Vector2.zero;
        private static string _importInputText = "";
        private static ImportPreviewResult _importPreview = null;
        private static string _selectedImportTargetKey = "MC";
        private static string _selectedImportTargetLabel = "MC";
        private static string _importStatusEn = "";
        private static string _importStatusZh = "";
        private static string _actionStatusEn = "";
        private static string _actionStatusZh = "";
        private static string _lastGuiError = "";
        private static float _lastGuiErrorLogTime = -100f;
        private const string WebBuilderUrl = "https://april142521.github.io/WOTR-AutoLevelUpPro/";

        private static readonly Dictionary<string, string> CompanionNamesZh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Seelah", "席拉" },
            { "Camellia", "科米丽雅" },
            { "Lann", "兰恩" },
            { "Wenduag", "雯朵格" },
            { "Woljif", "沃尔吉夫" },
            { "Ember", "小烬" },
            { "Nenio", "聂纽" },
            { "Daeran", "岱兰" },
            { "Sosiel", "索希尔" },
            { "Regill", "雷吉尔" },
            { "Arueshalae", "爱露莎蕾" },
            { "Greybor", "葛雷博" },
            { "Ulbrig", "乌布里格" },
            { "Trever", "特雷弗" }
        };

        private static string GetCompanionLabel(string key, bool zh)
        {
            if (zh && !string.IsNullOrEmpty(key))
            {
                string zhName;
                if (CompanionNamesZh.TryGetValue(key, out zhName))
                {
                    return zhName;
                }
            }
            return key ?? "";
        }

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;
            Enabled = modEntry.Enabled;
            _settingsPath = Path.Combine(modEntry.Path, "Settings.json");

            // Register UMM callbacks first so Options UI always opens safely
            modEntry.OnToggle = OnToggle;
            modEntry.OnUnload = OnUnload;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;

            try { LoadSettings(); }
            catch (Exception ex)
            {
                Settings = new ModSettings();
                modEntry.Logger.Error("LoadSettings error: " + ex);
            }

            try { BuildMatcher.Initialize(modEntry.Path); }
            catch (Exception ex) { modEntry.Logger.Error("BuildMatcher.Initialize error: " + ex); }

            try { AutoEquipEngine.Initialize(modEntry.Path); }
            catch (Exception ex) { modEntry.Logger.Error("AutoEquipEngine.Initialize error: " + ex); }

            try
            {
                _harmony = new Harmony(HarmonyId);
                Patches.ApplyAll(_harmony);
                modEntry.Logger.Log(string.Format(
                    "AutoLevelUpPro (WOTR) loaded successfully. Harmony patches active: {0}.",
                    Patches.PatchedCount));
                return true;
            }
            catch (Exception ex)
            {
                modEntry.Logger.Error("Failed to initialize AutoLevelUpPro: " + ex);
                return false;
            }
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            Enabled = value;
            if (value)
            {
                LevelUpEngine.RequestBackgroundSweep(1.0f);
            }
            return true;
        }

        private static bool OnUnload(UnityModManager.ModEntry modEntry)
        {
            SaveSettings();
            try
            {
                if (_harmony != null)
                {
                    _harmony.UnpatchAll(HarmonyId);
                }
            }
            catch (Exception ex)
            {
                modEntry.Logger.Error("Error unpatching AutoLevelUpPro: " + ex);
            }
            return true;
        }

        private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            LevelUpEngine.OnUpdate();
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            SaveSettings();
        }

        private static void LoadSettings()
        {
            try
            {
                if (!string.IsNullOrEmpty(_settingsPath) && File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath, Encoding.UTF8);
                    ModSettings parsed = JsonConvert.DeserializeObject<ModSettings>(json);
                    if (parsed != null)
                    {
                        if (parsed.ExcludedUnitGuids == null)
                            parsed.ExcludedUnitGuids = new List<string>();
                        if (parsed.SelectedCompanionBuildIds == null)
                            parsed.SelectedCompanionBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        else
                            parsed.SelectedCompanionBuildIds = new Dictionary<string, string>(parsed.SelectedCompanionBuildIds, StringComparer.OrdinalIgnoreCase);
                        if (parsed.SelectedPetBuildIds == null)
                            parsed.SelectedPetBuildIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        else
                            parsed.SelectedPetBuildIds = new Dictionary<string, string>(parsed.SelectedPetBuildIds, StringComparer.OrdinalIgnoreCase);
                        Settings = parsed;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                if (ModEntry != null)
                {
                    ModEntry.Logger.Warning("Failed to read Settings.json, using defaults: " + ex.Message);
                }
            }
            Settings = new ModSettings();
        }

        public static void SaveSettings()
        {
            try
            {
                if (!string.IsNullOrEmpty(_settingsPath) && Settings != null)
                {
                    string json = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                    File.WriteAllText(_settingsPath, json, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                if (ModEntry != null)
                {
                    ModEntry.Logger.Warning("Failed to save Settings.json: " + ex.Message);
                }
            }
        }

        private static bool IsSafeInGameForUI()
        {
            try
            {
                if (!Game.HasInstance) return false;
                Game game = Game.Instance;
                if (game == null || game.Player == null) return false;
                if (game.CurrentMode == GameModeType.None) return false;
                if (game.Player.MainCharacter.Value == null) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            if (Settings == null) Settings = new ModSettings();

            try
            {
                DrawMainGui(modEntry);
            }
            catch (Exception ex)
            {
                _lastGuiError = ex.GetType().Name + ": " + ex.Message;
                if (modEntry != null && Time.unscaledTime - _lastGuiErrorLogTime > 5.0f)
                {
                    _lastGuiErrorLogTime = Time.unscaledTime;
                    modEntry.Logger.Error("OnGUI exception caught safely: " + ex);
                }
                try
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label("<color=#ff6666><b>AutoLevelUpPro UI Recovery</b></color>");
                    GUILayout.Label("Safely caught UI error: " + _lastGuiError);
                    if (GUILayout.Button("Clear Error", GUILayout.ExpandWidth(false)))
                    {
                        _lastGuiError = "";
                    }
                    GUILayout.EndVertical();
                }
                catch
                {
                }
            }
        }

        private static void DrawMainGui(UnityModManager.ModEntry modEntry)
        {
            bool zh = UiText.IsChinese();
            bool inGame = IsSafeInGameForUI();

            List<UnitEntityData> roster = new List<UnitEntityData>();
            if (inGame)
            {
                try
                {
                    roster = LevelUpEngine.GetAllManageableUnits();
                }
                catch (Exception ex)
                {
                    inGame = false;
                    _lastGuiError = "Roster error: " + ex.Message;
                }
            }

            GUILayout.BeginVertical();
            try
            {
                // Header & Language switcher
                string ver = (modEntry != null && modEntry.Info != null && !string.IsNullOrEmpty(modEntry.Info.Version))
                    ? modEntry.Info.Version
                    : "0.1.0";
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.T(
                    "<b>AutoLevelUpPro WOTR v" + ver + "</b> (Lv.1-20 + Mythic 1-10 + Pets + PF1e Smart Auto-Equip)",
                    "<b>正义之怒智能自动加点与分装 v" + ver + "</b>（Lv.1–20 + 神话 1–10 + 宠物 + PF1e 智能分装）"));
                GUILayout.FlexibleSpace();
                GUILayout.Label(UiText.T("UI Language:", "界面语言:"), GUILayout.ExpandWidth(false));
                if (GUILayout.Button("Auto", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "Auto"; SaveSettings(); }
                if (GUILayout.Button("中文", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "zhCN"; SaveSettings(); }
                if (GUILayout.Button("EN", GUILayout.ExpandWidth(false))) { Settings.LanguageOverride = "enGB"; SaveSettings(); }
                GUILayout.EndHorizontal();

                // Section 1: Automation & Safety Toggles
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(UiText.T("<b>1. Automation & Safety</b>", "<b>1. 自动加点与防卡死设置</b>"));

                bool cBg = GUILayout.Toggle(Settings.AutoLevelCompanionsInBackground, UiText.T(
                    " Auto-level Companions in background (Lv.1-20)",
                    " 后台自动升级队友（普通等级 Lv.1–20）"));
                bool mBg = GUILayout.Toggle(Settings.AutoLevelMythicInBackground, UiText.T(
                    " Auto-level Mythic Ranks in background (MR 1-10)",
                    " 后台自动升级神话道途等级（MR 1–10）"));
                bool pBg = GUILayout.Toggle(Settings.AutoLevelPetsInBackground, UiText.T(
                    " Auto-level Animal Companions / Pets in background",
                    " 后台自动升级动物伙伴 / 坐骑"));
                bool mcBg = GUILayout.Toggle(Settings.AutoLevelPlayerInBackground, UiText.T(
                    " Auto-level Main Character in background (off by default)",
                    " 后台自动升级主角（默认关闭，建议先确认主角预设）"));
                bool anti = GUILayout.Toggle(Settings.AntiSoftlockDeadlockBreaker, UiText.T(
                    " ToyBox / Modded Class Anti-Softlock Deadlock Breaker",
                    " 兼容 ToyBox / Mod 职业防升级卡死保护"));
                bool silentRespec = GUILayout.Toggle(Settings.SilentRespecSkipLevelUpUI, UiText.T(
                    " Silent Respec Mode: Skip Level-Up UI after Respec (Story Companions, ToyBox & Hilor compatible)",
                    " 静默洗点模式：队友洗点后不弹出加点界面（保留全部经验/神话经验，兼容百宝袋与海勒）"));

                if (cBg != Settings.AutoLevelCompanionsInBackground ||
                    mBg != Settings.AutoLevelMythicInBackground ||
                    pBg != Settings.AutoLevelPetsInBackground ||
                    mcBg != Settings.AutoLevelPlayerInBackground ||
                    anti != Settings.AntiSoftlockDeadlockBreaker ||
                    silentRespec != Settings.SilentRespecSkipLevelUpUI)
                {
                    Settings.AutoLevelCompanionsInBackground = cBg;
                    Settings.AutoLevelMythicInBackground = mBg;
                    Settings.AutoLevelPetsInBackground = pBg;
                    Settings.AutoLevelPlayerInBackground = mcBg;
                    Settings.AntiSoftlockDeadlockBreaker = anti;
                    Settings.SilentRespecSkipLevelUpUI = silentRespec;
                    SaveSettings();
                    if (cBg || mBg || pBg || mcBg)
                    {
                        LevelUpEngine.RequestBackgroundSweep(1.0f);
                    }
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.T("Reload Builds & Gear JSON", "热重载加点与装备 JSON"), GUILayout.ExpandWidth(false)))
                {
                    BuildMatcher.ReloadDatabase();
                    ImportedBuildsManager.Reload();
                    AutoEquipEngine.ReloadDatabases();
                    _actionStatusEn = BuildMatcher.LastLoadMessage + " | " + ImportedBuildsManager.LastStatus + " | " + AutoEquipEngine.LastLoadStatus;
                    _actionStatusZh = "已重载: " + BuildMatcher.LastLoadMessage + " | " + ImportedBuildsManager.LastStatus + " | " + AutoEquipEngine.LastLoadStatus;
                }
                GUILayout.Label(" " + (BuildMatcher.LastLoadMessage ?? "") + " | " + (ImportedBuildsManager.LastStatus ?? "") + " | " + (AutoEquipEngine.LastLoadStatus ?? ""));
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();

                // Section 2: Main Character (PC) Mythic Build Preset
                List<BuildProfile> pcBuilds = BuildMatcher.GetAllPcBuilds();
                if (pcBuilds.Count > 0)
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.BeginHorizontal();
                    _showPcPresets = GUILayout.Toggle(_showPcPresets, UiText.T(
                        "<b>2. Main Character (MC) Mythic Build Presets (" + pcBuilds.Count + ")</b>",
                        "<b>2. 主角主流神话 BD 预设（共 " + pcBuilds.Count + " 套）</b>"), GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    string curPcLabel = UiText.T("Current: Auto Class Fallback", "当前：原职业兜底");
                    if (!string.IsNullOrEmpty(Settings.SelectedPcBuildId))
                    {
                        for (int i = 0; i < pcBuilds.Count; i++)
                        {
                            if (string.Equals(pcBuilds[i].Id, Settings.SelectedPcBuildId, StringComparison.OrdinalIgnoreCase))
                            {
                                curPcLabel = UiText.T("Current: ", "当前：") + pcBuilds[i].GetDisplayName(zh);
                                break;
                            }
                        }
                    }
                    GUILayout.Label(curPcLabel, GUILayout.ExpandWidth(false));
                    GUILayout.EndHorizontal();

                    if (_showPcPresets)
                    {
                        bool isNone = string.IsNullOrEmpty(Settings.SelectedPcBuildId);
                        if (GUILayout.Button((isNone ? "[*] " : "") + UiText.T("Auto Class Fallback (Continue MC's current class)", "原职业自动兜底（顺延主角当前职业）"), GUILayout.ExpandWidth(false)))
                        {
                            Settings.SelectedPcBuildId = "";
                            SaveSettings();
                        }
                        for (int i = 0; i < pcBuilds.Count; i++)
                        {
                            BuildProfile pb = pcBuilds[i];
                            bool sel = string.Equals(Settings.SelectedPcBuildId, pb.Id, StringComparison.OrdinalIgnoreCase);
                            if (GUILayout.Button((sel ? "[*] " : "") + pb.GetDisplayName(zh), GUILayout.ExpandWidth(false)))
                            {
                                Settings.SelectedPcBuildId = pb.Id;
                                SaveSettings();
                            }
                            if (sel)
                            {
                                string desc = pb.GetDescription(zh);
                                if (!string.IsNullOrEmpty(desc))
                                {
                                    GUILayout.Label("    " + desc);
                                }
                            }
                        }
                    }
                    GUILayout.EndVertical();
                }

                // Section 3: Companion Dual Presets (Preset A: cRPG Bro Classic vs Preset B: aaathl Unfair)
                List<string> dualKeys = BuildMatcher.GetAllDualPresetCompanionKeys();
                if (dualKeys.Count > 0)
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.BeginHorizontal();
                    _showDualPresets = GUILayout.Toggle(_showDualPresets, UiText.T(
                        "<b>3. Companion Dual Build Presets (" + dualKeys.Count + " Companions: Preset A Classic / Preset B Unfair)</b>",
                        "<b>3. 全队友双流派二选一预设（" + dualKeys.Count + " 位主力：预设 A cRPG Bro 经典线 / 预设 B aaathl 不公进阶线）</b>"), GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(UiText.T("All Preset A", "全选预设 A"), GUILayout.ExpandWidth(false)))
                    {
                        for (int i = 0; i < dualKeys.Count; i++)
                        {
                            Settings.SetSelectedCompanionBuildId(dualKeys[i], BuildMatcher.Database.CompanionBuildsA[dualKeys[i]].Id);
                        }
                        SaveSettings();
                    }
                    if (GUILayout.Button(UiText.T("All Preset B", "全选预设 B"), GUILayout.ExpandWidth(false)))
                    {
                        for (int i = 0; i < dualKeys.Count; i++)
                        {
                            Settings.SetSelectedCompanionBuildId(dualKeys[i], BuildMatcher.Database.CompanionBuildsB[dualKeys[i]].Id);
                        }
                        SaveSettings();
                    }
                    GUILayout.EndHorizontal();

                    if (_showDualPresets)
                    {
                        for (int i = 0; i < dualKeys.Count; i++)
                        {
                            string key = dualKeys[i];
                            BuildProfile pA = BuildMatcher.Database.CompanionBuildsA[key];
                            BuildProfile pB = BuildMatcher.Database.CompanionBuildsB[key];
                            string curId = Settings.GetSelectedCompanionBuildId(key);
                            bool isB = !string.IsNullOrEmpty(curId) && string.Equals(curId, pB.Id, StringComparison.OrdinalIgnoreCase);

                            GUILayout.BeginHorizontal();
                            GUILayout.Label("<b>" + GetCompanionLabel(key, zh) + "</b>:", GUILayout.ExpandWidth(false));
                            string labelA = (!isB ? "[*] " : "") + "A: " + pA.GetDisplayName(zh);
                            string labelB = (isB ? "[*] " : "") + "B: " + pB.GetDisplayName(zh);
                            if (GUILayout.Button(labelA, GUILayout.ExpandWidth(false)))
                            {
                                Settings.SetSelectedCompanionBuildId(key, pA.Id);
                                SaveSettings();
                            }
                            if (GUILayout.Button(labelB, GUILayout.ExpandWidth(false)))
                            {
                                Settings.SetSelectedCompanionBuildId(key, pB.Id);
                                SaveSettings();
                            }
                            GUILayout.EndHorizontal();
                        }
                        GUILayout.Label(UiText.T(
                            "  + Lich Companions (Staunton, Delamere, Ciar, Kestoglyr), Evil Arueshalae, and Queen Galfrey auto-matched automatically.",
                            "  + 巫妖亡灵队友（斯陶顿/德拉米尔/希亚尔/凯斯托格里尔）、堕落爱露莎蕾与加尔弗雷女王自动匹配内置专属 BD。"));
                    }
                    GUILayout.EndVertical();
                }

                // Section 4: Default Pet Preset
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.T("<b>4. Default Animal Companion Role:</b>", "<b>4. 默认动物伙伴定位:</b>"), GUILayout.ExpandWidth(false));
                bool petTank = string.Equals(Settings.DefaultPetPreset, "pet_tank_bulwark", StringComparison.OrdinalIgnoreCase);
                if (GUILayout.Button((!petTank ? "[*] " : "") + UiText.T("DPS (Bully)", "输出型 (恶霸 Bully)"), GUILayout.ExpandWidth(false)))
                {
                    Settings.DefaultPetPreset = "pet_dps_bully";
                    SaveSettings();
                }
                if (GUILayout.Button((petTank ? "[*] " : "") + UiText.T("Tank (Bulwark)", "坦克型 (壁垒 Bulwark)"), GUILayout.ExpandWidth(false)))
                {
                    Settings.DefaultPetPreset = "pet_tank_bulwark";
                    SaveSettings();
                }
                GUILayout.Label(UiText.T(" (Horse/Leopard auto-default to Tank)", "（战马/豹子默认自动选坦克型）"));
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();

                // Section 5: Custom Build Import / Export & ALUP1 Share Codes
                DrawCustomImportSection(zh, inGame, roster);

                // Section 6: Roster & One-Click Level-Up
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(UiText.T("<b>6. Party & Bench Roster (One-Click Level-Up, Silent Respec & Export)</b>", "<b>6. 队伍与营地花名册（一键手动升级、静默洗点与导出 BD）</b>"));

                if (!inGame)
                {
                    GUILayout.Label(UiText.T(
                        "Load a save game to inspect your party and trigger one-click level-ups.",
                        "请先加载存档，即可查看全队/宠物状态并一键升级。"));
                }
                else
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(UiText.T("Level Up All (incl. MC)", "一键升满全队（含主角）"), GUILayout.ExpandWidth(false)))
                    {
                        int n = LevelUpEngine.LevelUpEntireRoster(true, true);
                        _actionStatusEn = "Leveled up " + n + " step(s) across entire roster (incl. MC).";
                        _actionStatusZh = "已为全队（含主角与宠物）完成 " + n + " 次升级。";
                    }
                    if (GUILayout.Button(UiText.T("Level Up Companions & Pets (Skip MC)", "一键升满队友与宠物（跳过主角）"), GUILayout.ExpandWidth(false)))
                    {
                        int n = LevelUpEngine.LevelUpEntireRoster(false, true);
                        _actionStatusEn = "Leveled up " + n + " step(s) across companions & pets (MC skipped).";
                        _actionStatusZh = "已为队友与宠物完成 " + n + " 次升级（已跳过主角）。";
                    }
                    if (GUILayout.Button(UiText.T("Normal Only (Skip Mythic)", "仅升普通等级（跳过神话）"), GUILayout.ExpandWidth(false)))
                    {
                        int n = LevelUpEngine.LevelUpEntireRoster(false, false);
                        _actionStatusEn = "Leveled up " + n + " normal level(s).";
                        _actionStatusZh = "已完成 " + n + " 次普通升级。";
                    }
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(UiText.T("Silent Respec + Max All (Skip MC)", "一键静默洗点并升满（跳过主角）"), GUILayout.ExpandWidth(false)))
                    {
                        int lvlCount;
                        int respecCount = LevelUpEngine.SilentRespecAllCompanions(true, true, out lvlCount);
                        _actionStatusEn = "Silent-respecced " + respecCount + " companion(s) and applied " + lvlCount + " level/mythic step(s) (incl. pets; MC skipped).";
                        _actionStatusZh = "已一键静默洗点 " + respecCount + " 位队友并完成 " + lvlCount + " 次升满（含新召唤宠物；已跳过主角）。";
                    }
                    if (GUILayout.Button(UiText.T("Silent Respec Only (Skip MC)", "一键静默洗点（跳过主角）"), GUILayout.ExpandWidth(false)))
                    {
                        int lvlCount;
                        int respecCount = LevelUpEngine.SilentRespecAllCompanions(false, false, out lvlCount);
                        _actionStatusEn = "Silent-respecced " + respecCount + " companion(s) to base level (MC skipped).";
                        _actionStatusZh = "已一键静默洗点 " + respecCount + " 位队友至初始等级（已跳过主角）。";
                    }
                    if (GUILayout.Button(UiText.T("Silent Respec All + MC CharGen", "一键静默洗点全队（含主角进捏人）"), GUILayout.ExpandWidth(false)))
                    {
                        int lvlCount;
                        int respecCount = LevelUpEngine.SilentRespecAllCompanions(false, false, out lvlCount);
                        bool mcOk = LevelUpEngine.TriggerMainCharacterVanillaRespec();
                        _actionStatusEn = "Silent-respecced " + respecCount + " companion(s)" + (mcOk ? " and opened MC CharGen Respec." : ".");
                        _actionStatusZh = "已静默洗点 " + respecCount + " 位队友" + (mcOk ? "，并已打开主角捏人洗点界面。" : "。");
                    }
                    GUILayout.EndHorizontal();

                    if (!string.IsNullOrEmpty(_actionStatusEn) || !string.IsNullOrEmpty(_actionStatusZh))
                    {
                        GUILayout.Label("<color=#88ff88>" + UiText.T(_actionStatusEn, _actionStatusZh) + "</color>");
                    }

                    for (int i = 0; i < roster.Count; i++)
                    {
                        UnitEntityData u = roster[i];
                        if (u == null) continue;
                        string key = LevelUpEngine.GetUnitIdentifierKey(u);
                        bool excluded = Settings.IsUnitExcluded(key);
                        bool canN = LevelUpEngine.CanUnitLevelUpNormal(u);
                        bool canM = LevelUpEngine.CanUnitLevelUpMythic(u);
                        BuildProfile matched = BuildMatcher.ResolveBuildForUnit(u);

                        string roleTag = LevelUpEngine.IsRealMainCharacter(u)
                            ? UiText.T("[MC]", "[主角]")
                            : (u.IsPet ? UiText.T("[Pet]", "[宠物]") : "");

                        string classSummary = BuildClassSummary(u);
                        bool isCustomOverride = (matched != null && string.Equals(matched.PresetSlot, "Custom", StringComparison.OrdinalIgnoreCase));
                        string presetName = matched != null
                            ? (isCustomOverride ? "<color=#66ddff>[" + UiText.T("Custom", "自定义") + "] " + matched.GetDisplayName(zh) + "</color>" : matched.GetDisplayName(zh))
                            : UiText.T("Class Fallback", "原职业兜底");

                        GUILayout.BeginHorizontal();
                        GUILayout.Label(
                            string.Format("<b>{0}</b> {1} Lv.{2} MR.{3} ({4}) — {5}",
                                u.CharacterName,
                                roleTag,
                                u.Progression != null ? u.Progression.CharacterLevel : 0,
                                u.Progression != null ? u.Progression.MythicLevel : 0,
                                classSummary,
                                presetName));

                        if (canN)
                        {
                            if (GUILayout.Button(UiText.T("+1 Lv", "+1 级"), GUILayout.ExpandWidth(false)))
                            {
                                bool ok = LevelUpEngine.LevelUpSingleStep(u, false, true);
                                _actionStatusEn = u.CharacterName + (ok ? " leveled +1." : " could not level up (see log).");
                                _actionStatusZh = u.CharacterName + (ok ? " 已升 1 级。" : " 升级未完成，请查看日志。");
                            }
                        }
                        if (canM)
                        {
                            if (GUILayout.Button(UiText.T("+1 MR", "+1 神话"), GUILayout.ExpandWidth(false)))
                            {
                                bool ok = LevelUpEngine.LevelUpSingleStep(u, true, true);
                                _actionStatusEn = u.CharacterName + (ok ? " gained +1 Mythic Rank." : " could not level Mythic (see log).");
                                _actionStatusZh = u.CharacterName + (ok ? " 已升 1 级神话。" : " 神话升级未完成，请查看日志。");
                            }
                        }
                        if (canN || canM)
                        {
                            if (GUILayout.Button(UiText.T("Max", "升满"), GUILayout.ExpandWidth(false)))
                            {
                                int cnt = LevelUpEngine.LevelUpAllAvailable(u, true);
                                _actionStatusEn = u.CharacterName + ": +" + cnt + " level/mythic step(s).";
                                _actionStatusZh = u.CharacterName + ": 共完成 " + cnt + " 次升级。";
                            }
                        }

                        if (LevelUpEngine.CanSilentRespec(u))
                        {
                            if (GUILayout.Button(UiText.T("Respec", "静默洗点"), GUILayout.ExpandWidth(false)))
                            {
                                bool ok = LevelUpEngine.SilentRespecCompanion(u, null);
                                _actionStatusEn = u.CharacterName + (ok ? " silently respec'd (no Level-Up UI)." : " respec failed (see log).");
                                _actionStatusZh = u.CharacterName + (ok ? " 已静默洗点（未弹出加点界面，经验已保留）。" : " 静默洗点失败，请查看日志。");
                            }
                            if (GUILayout.Button(UiText.T("Respec+Max", "洗点并升满"), GUILayout.ExpandWidth(false)))
                            {
                                bool ok = LevelUpEngine.SilentRespecCompanion(u, null);
                                if (ok)
                                {
                                    int cnt = LevelUpEngine.LevelUpAllAvailable(u, true);
                                    _actionStatusEn = u.CharacterName + ": silent respec + " + cnt + " level/mythic step(s).";
                                    _actionStatusZh = u.CharacterName + ": 已静默洗点并自动升满（共 " + cnt + " 次升级）。";
                                }
                                else
                                {
                                    _actionStatusEn = u.CharacterName + " silent respec failed (see log).";
                                    _actionStatusZh = u.CharacterName + " 静默洗点失败，请查看日志。";
                                }
                            }
                        }

                        if (u.IsPet && LevelUpEngine.IsStandardAnimalCompanion(u))
                        {
                            bool isPetTank = matched != null && string.Equals(matched.Id, "pet_tank_bulwark", StringComparison.OrdinalIgnoreCase);
                            if (GUILayout.Button(isPetTank ? UiText.T("Switch:DPS", "切输出") : UiText.T("Switch:Tank", "切坦克"), GUILayout.ExpandWidth(false)))
                            {
                                Settings.SetSelectedPetBuildId(key, isPetTank ? "pet_dps_bully" : "pet_tank_bulwark");
                                SaveSettings();
                            }
                        }

                        if (GUILayout.Button(UiText.T("Equip", "分装"), GUILayout.ExpandWidth(false)))
                        {
                            string eqEn, eqZh;
                            AutoEquipEngine.AutoEquipSingleUnit(u, Settings.EquipFillEmptyOnly, out eqEn, out eqZh);
                            _actionStatusEn = eqEn;
                            _actionStatusZh = eqZh;
                        }

                        if (GUILayout.Button(UiText.T("Export", "导出BD"), GUILayout.ExpandWidth(false)))
                        {
                            string sc, expPath, exEn, exZh;
                            if (BuildImportExport.ExportUnitAndCopy(u, out sc, out expPath, out exEn, out exZh))
                            {
                                _actionStatusEn = exEn;
                                _actionStatusZh = exZh;
                            }
                            else
                            {
                                _actionStatusEn = exEn;
                                _actionStatusZh = exZh;
                            }
                        }

                        bool newEx = GUILayout.Toggle(excluded, UiText.T("Skip", "跳过"), GUILayout.ExpandWidth(false));
                        if (newEx != excluded)
                        {
                            Settings.SetUnitExcluded(key, newEx);
                            SaveSettings();
                        }
                        GUILayout.EndHorizontal();
                    }
                }
                GUILayout.EndVertical();

                // Section 7: PF1e Smart Auto-Equip & Diagnostics
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.BeginHorizontal();
                _showAutoEquip = GUILayout.Toggle(_showAutoEquip, UiText.T(
                    "<b>7. PF1e Smart Auto-Equip Engine (Hungarian Global Optimal + Non-Stacking Descriptors)</b>",
                    "<b>7. PF1e 一键智能分装引擎（匈牙利全局最优 + 同类加值不叠加 + 防 ASF / 睡衣 T / Bug 装备避坑）</b>"), GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();

                if (_showAutoEquip)
                {
                    bool eqMc = GUILayout.Toggle(Settings.EquipIncludeMainCharacter, UiText.T(
                        " Include Main Character (MC) in Party Auto-Equip",
                        " 全队分装包含主角（取消勾选则仅给队友与宠物分装）"));
                    bool eqBench = GUILayout.Toggle(Settings.EquipIncludeBench, UiText.T(
                        " Also equip Bench Companions after Active 6 + Pets (Active 6 always get first pick!)",
                        " 首发 6 人组与宠物分完后，顺延给营地替补队友分装（首发永远优先拿顶级装）"));
                    bool eqEmpty = GUILayout.Toggle(Settings.EquipFillEmptyOnly, UiText.T(
                        " Fill Empty Slots Only (keep all currently equipped gear untouched)",
                        " 仅填充空槽位（保留当前身上所有已穿装备不替换）"));
                    bool eqBuffs = GUILayout.Toggle(Settings.EquipAssumePartyBuffs, UiText.T(
                        " Assume Standard Party Buffs (Barkskin / Shield of Faith / Mage Armor — avoids redundant AC slots)",
                        " 假定常驻队伍 Buff（树肤 / 虔诚护盾 / 法师护甲 — 避免低阶同类防装占槽）"));
                    bool eqSet2 = GUILayout.Toggle(Settings.EquipSecondaryWeaponSet, UiText.T(
                        " Also optimize Weapon Set 2 (off by default to keep your manual backup set)",
                        " 同时优化第 2 套武器栏（默认关闭，保留你的手动备用武器）"));

                    if (eqMc != Settings.EquipIncludeMainCharacter ||
                        eqBench != Settings.EquipIncludeBench ||
                        eqEmpty != Settings.EquipFillEmptyOnly ||
                        eqBuffs != Settings.EquipAssumePartyBuffs ||
                        eqSet2 != Settings.EquipSecondaryWeaponSet)
                    {
                        Settings.EquipIncludeMainCharacter = eqMc;
                        Settings.EquipIncludeBench = eqBench;
                        Settings.EquipFillEmptyOnly = eqEmpty;
                        Settings.EquipAssumePartyBuffs = eqBuffs;
                        Settings.EquipSecondaryWeaponSet = eqSet2;
                        SaveSettings();
                    }

                    // Fighter Weapon Group Focus Mode (Soft compatibility with Weapon Focus Plus)
                    string wgMode = string.IsNullOrEmpty(Settings.EquipWeaponGroupFocusMode) ? "Auto" : Settings.EquipWeaponGroupFocusMode;
                    bool wfpDetected = AutoEquipEngine.IsWeaponFocusPlusDetected();
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(UiText.T(
                        " Weapon Group Focus (for Weapon Focus Plus):",
                        " 按战士武器组扩展武器专攻评分（兼容 Weapon Focus Plus）："), GUILayout.ExpandWidth(false));
                    bool isAuto = string.Equals(wgMode, "Auto", StringComparison.OrdinalIgnoreCase);
                    bool isOn = string.Equals(wgMode, "On", StringComparison.OrdinalIgnoreCase);
                    bool isOff = string.Equals(wgMode, "Off", StringComparison.OrdinalIgnoreCase);
                    string autoLbl = (isAuto ? "[*] " : "") + UiText.T(
                        wfpDetected ? "Auto (WFP Active)" : "Auto (Off)",
                        wfpDetected ? "自动(已检测到 WFP)" : "自动(未检测到)");
                    if (GUILayout.Button(autoLbl, GUILayout.ExpandWidth(false))) { Settings.EquipWeaponGroupFocusMode = "Auto"; SaveSettings(); }
                    if (GUILayout.Button((isOn ? "[*] " : "") + UiText.T("On", "强制开启"), GUILayout.ExpandWidth(false))) { Settings.EquipWeaponGroupFocusMode = "On"; SaveSettings(); }
                    if (GUILayout.Button((isOff ? "[*] " : "") + UiText.T("Off", "关闭"), GUILayout.ExpandWidth(false))) { Settings.EquipWeaponGroupFocusMode = "Off"; SaveSettings(); }
                    GUILayout.EndHorizontal();

                    if (!inGame)
                    {
                        GUILayout.Label(UiText.T("Load a save game to run Smart Auto-Equip.", "请先读取存档再使用智能分装。"));
                    }
                    else
                    {
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button(UiText.T("One-Click Smart Auto-Equip Party", "一键智能分装全队（首发优先）"), GUILayout.ExpandWidth(false)))
                        {
                            string sEn, sZh;
                            AutoEquipEngine.AutoEquipParty(Settings.EquipIncludeMainCharacter, Settings.EquipIncludeBench, Settings.EquipFillEmptyOnly, out sEn, out sZh);
                            _actionStatusEn = sEn;
                            _actionStatusZh = sZh;
                        }
                        if (AutoEquipEngine.CanUndo)
                        {
                            if (GUILayout.Button(UiText.T("Undo Last Auto-Equip", "一键撤回上次分装"), GUILayout.ExpandWidth(false)))
                            {
                                string uEn, uZh;
                                AutoEquipEngine.UndoLastAutoEquip(out uEn, out uZh);
                                _actionStatusEn = uEn;
                                _actionStatusZh = uZh;
                            }
                        }
                        if (GUILayout.Button(UiText.T("Export Read-Only Diagnostics", "导出只读诊断报告"), GUILayout.ExpandWidth(false)))
                        {
                            string dEn, dZh;
                            AutoEquipEngine.ExportDiagnosticReport(out dEn, out dZh);
                            _actionStatusEn = dEn;
                            _actionStatusZh = dZh;
                        }
                        GUILayout.EndHorizontal();

                        if (!string.IsNullOrEmpty(_actionStatusEn) || !string.IsNullOrEmpty(_actionStatusZh))
                        {
                            GUILayout.Label("<color=#88ff88>" + UiText.T(_actionStatusEn, _actionStatusZh) + "</color>");
                        }

                        GUILayout.BeginHorizontal();
                        _showEquipLogs = GUILayout.Toggle(_showEquipLogs, UiText.T(
                            " Auto-Equip Change Log (" + AutoEquipEngine.RecentLogs.Count + ")",
                            " 换装明细日志（共 " + AutoEquipEngine.RecentLogs.Count + " 条）"), GUILayout.ExpandWidth(false));
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button(UiText.T("Clear Equip Logs", "清空换装日志"), GUILayout.ExpandWidth(false)))
                        {
                            AutoEquipEngine.ClearLogs();
                        }
                        GUILayout.EndHorizontal();

                        if (_showEquipLogs && AutoEquipEngine.RecentLogs.Count > 0)
                        {
                            _equipLogScrollPos = GUILayout.BeginScrollView(_equipLogScrollPos, GUILayout.Height(180f));
                            int eCount = AutoEquipEngine.RecentLogs.Count > 100 ? 100 : AutoEquipEngine.RecentLogs.Count;
                            for (int i = 0; i < eCount; i++)
                            {
                                GUILayout.Label(AutoEquipEngine.RecentLogs[i]);
                            }
                            GUILayout.EndScrollView();
                        }
                    }
                }
                GUILayout.EndVertical();

                // Section 8: Recent Level-Up Logs (Scrollable + Exportable)
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.BeginHorizontal();
                _showLogs = GUILayout.Toggle(_showLogs, UiText.T(
                    "<b>8. Recent Auto-Level Logs (" + LevelUpEngine.RecentLogs.Count + ")</b>",
                    "<b>8. 最近升级日志（共 " + LevelUpEngine.RecentLogs.Count + " 条）</b>"), GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(UiText.T("Export Full Log", "导出完整日志"), GUILayout.ExpandWidth(false)))
                {
                    string exported = LevelUpEngine.ExportLogsToFile();
                    if (!string.IsNullOrEmpty(exported))
                    {
                        _actionStatusEn = "Exported full log to: " + exported;
                        _actionStatusZh = "已导出完整日志到: " + exported;
                    }
                }
                if (GUILayout.Button(UiText.T("Clear Logs", "清空日志"), GUILayout.ExpandWidth(false)))
                {
                    LevelUpEngine.ClearLogs();
                }
                GUILayout.EndHorizontal();

                if (_showLogs)
                {
                    List<string> logs = LevelUpEngine.RecentLogs;
                    if (logs.Count == 0)
                    {
                        GUILayout.Label(UiText.T("No level-ups recorded yet.", "暂无升级记录。"));
                    }
                    else
                    {
                        _logScrollPos = GUILayout.BeginScrollView(_logScrollPos, GUILayout.Height(260f));
                        int displayCount = logs.Count > 120 ? 120 : logs.Count;
                        for (int i = 0; i < displayCount; i++)
                        {
                            GUILayout.Label(logs[i]);
                        }
                        if (logs.Count > displayCount)
                        {
                            GUILayout.Label(UiText.T(
                                "... (" + (logs.Count - displayCount) + " older lines omitted in UI — click 'Export Full Log' for all " + logs.Count + " entries)",
                                "... （界面仅显示最新 120 条，完整 " + logs.Count + " 条请点击「导出完整日志」）"));
                        }
                        GUILayout.EndScrollView();
                    }
                }
                GUILayout.EndVertical();
            }
            finally
            {
                GUILayout.EndVertical();
            }
        }

        private static void DrawCustomImportSection(bool zh, bool inGame, List<UnitEntityData> roster)
        {
            List<ImportedBuildBinding> bindings = ImportedBuildsManager.GetAllBindings();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            _showCustomImport = GUILayout.Toggle(_showCustomImport, UiText.T(
                "<b>5. Custom Build Import / Export (" + bindings.Count + " active custom build(s) — ALUP1 Share Code / EN & ZH Plain Text / JSON)</b>",
                "<b>5. 自定义 BD 导入与导出（当前已绑定 " + bindings.Count + " 套 — 支持 ALUP1 分享码 / 中英文纯文本 / JSON）</b>"), GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.T("Open Web Builder", "打开网页可视化编辑器"), GUILayout.ExpandWidth(false)))
            {
                try { Application.OpenURL(WebBuilderUrl); } catch { }
            }
            GUILayout.EndHorizontal();

            if (_showCustomImport)
            {
                GUILayout.Label(UiText.T(
                    "Paste an ALUP1:... share code, EN/ZH plain-text build (e.g. 'Lv1: Paladin | Power Attack, Weapon Focus(Scimitar)'), or JSON.\nCustom bindings override built-in presets and are saved in Builds/imported_builds.json (preserved across mod updates).",
                    "支持粘贴 ALUP1:... 分享码、中英文逐级纯文本（例：Lv1: 圣武士 | 猛力攻击, 武器专攻(弯刀)）或 JSON。\n自定义绑定优先级高于内置预设，自动保存于 Builds/imported_builds.json（更新 Mod 不丢失）。"));

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.T("Paste Clipboard & Preview", "从剪贴板粘贴并校验预览"), GUILayout.ExpandWidth(false)))
                {
                    string clip = "";
                    try { clip = GUIUtility.systemCopyBuffer ?? ""; } catch { }
                    _importInputText = clip;
                    RunImportPreview(_importInputText, zh);
                }
                if (GUILayout.Button(UiText.T("Load Builds/import.txt", "读取 Builds/import.txt"), GUILayout.ExpandWidth(false)))
                {
                    string fpath = ImportedBuildsManager.GetImportTextFilePath();
                    if (!string.IsNullOrEmpty(fpath) && File.Exists(fpath))
                    {
                        try
                        {
                            _importInputText = File.ReadAllText(fpath, Encoding.UTF8);
                            RunImportPreview(_importInputText, zh);
                        }
                        catch (Exception ex)
                        {
                            _importStatusEn = "Failed to read import.txt: " + ex.Message;
                            _importStatusZh = "读取 import.txt 失败：" + ex.Message;
                        }
                    }
                    else
                    {
                        _importStatusEn = "File not found: " + fpath + " (create it or paste directly below).";
                        _importStatusZh = "未找到文件：" + fpath + "（可新建该文件，或直接粘贴到下方输入框）。";
                    }
                }
                if (GUILayout.Button(UiText.T("Preview Box", "校验下方内容"), GUILayout.ExpandWidth(false)))
                {
                    RunImportPreview(_importInputText, zh);
                }
                if (GUILayout.Button(UiText.T("Clear", "清空"), GUILayout.ExpandWidth(false)))
                {
                    _importInputText = "";
                    _importPreview = null;
                    _importStatusEn = "";
                    _importStatusZh = "";
                }
                GUILayout.EndHorizontal();

                _importBoxScrollPos = GUILayout.BeginScrollView(_importBoxScrollPos, GUILayout.Height(92f));
                _importInputText = GUILayout.TextArea(_importInputText ?? "", GUILayout.ExpandHeight(true));
                GUILayout.EndScrollView();

                if (!string.IsNullOrEmpty(_importStatusEn) || !string.IsNullOrEmpty(_importStatusZh))
                {
                    GUILayout.Label("<color=#88ff88>" + UiText.T(_importStatusEn, _importStatusZh) + "</color>");
                }

                // Dry-Run Preview & Target Binding UI
                if (_importPreview != null)
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    if (!_importPreview.Success)
                    {
                        GUILayout.Label("<color=#ff7777>" + UiText.T(_importPreview.ErrorEn, _importPreview.ErrorZh) + "</color>");
                    }
                    else
                    {
                        BuildProfile p = _importPreview.Profile;
                        string statusColor = _importPreview.UnresolvedCount == 0 ? "#88ff88" : "#ffdd66";
                        GUILayout.Label(string.Format(
                            "<color={0}><b>[{1}] {2}</b> — {3} Lv, {4} MR | {5}: {6}, {7}: {8}</color>",
                            statusColor,
                            _importPreview.SourceFormat,
                            p.GetDisplayName(zh),
                            _importPreview.NormalLevelCount,
                            _importPreview.MythicLevelCount,
                            UiText.T("Resolved", "已识别"),
                            _importPreview.ResolvedCount,
                            UiText.T("Unresolved", "未识别"),
                            _importPreview.UnresolvedCount));

                        if (_importPreview.UnresolvedItems.Count > 0)
                        {
                            for (int uIdx = 0; uIdx < _importPreview.UnresolvedItems.Count; uIdx++)
                            {
                                UnresolvedTokenInfo uInfo = _importPreview.UnresolvedItems[uIdx];
                                string sug = (uInfo.Suggestions != null && uInfo.Suggestions.Count > 0)
                                    ? (" -> " + UiText.T("Did you mean: ", "建议修改为：") + string.Join(" / ", uInfo.Suggestions.ToArray()))
                                    : "";
                                GUILayout.Label("<color=#ffdd66>  [?] " + uInfo.Location + " \"" + uInfo.RawToken + "\"" + sug + "</color>");
                            }
                        }

                        // Target Binding Picker
                        GUILayout.Label(UiText.T(
                            "Bind to Target (current: <b>" + _selectedImportTargetLabel + "</b>):",
                            "选择要绑定的目标角色（当前：<b>" + _selectedImportTargetLabel + "</b>）："));

                        List<KeyValuePair<string, string>> targets = BuildImportTargetOptions(zh, inGame, roster);
                        int perRow = 7;
                        for (int tIdx = 0; tIdx < targets.Count; tIdx += perRow)
                        {
                            GUILayout.BeginHorizontal();
                            for (int j = tIdx; j < tIdx + perRow && j < targets.Count; j++)
                            {
                                string tk = targets[j].Key;
                                string tl = targets[j].Value;
                                bool sel = string.Equals(_selectedImportTargetKey, tk, StringComparison.OrdinalIgnoreCase);
                                if (GUILayout.Button((sel ? "[*] " : "") + tl, GUILayout.ExpandWidth(false)))
                                {
                                    _selectedImportTargetKey = tk;
                                    _selectedImportTargetLabel = tl;
                                }
                            }
                            GUILayout.EndHorizontal();
                        }

                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button(UiText.T("Save & Bind Custom Build", "保存并绑定到所选角色"), GUILayout.ExpandWidth(false)))
                        {
                            ImportedBuildsManager.SetBinding(_selectedImportTargetKey, _selectedImportTargetLabel, _importPreview.Profile, _importPreview.SourceFormat);
                            _importStatusEn = "Bound '" + _importPreview.Profile.GetDisplayName(false) + "' to [" + _selectedImportTargetLabel + "]!";
                            _importStatusZh = "已将「" + _importPreview.Profile.GetDisplayName(true) + "」绑定到【" + _selectedImportTargetLabel + "】！可在下方花名册直接洗点升满。";
                        }
                        if (!string.IsNullOrEmpty(_importPreview.ShareCode))
                        {
                            if (GUILayout.Button(UiText.T("Copy ALUP1 Share Code", "复制 ALUP1 分享码"), GUILayout.ExpandWidth(false)))
                            {
                                try { GUIUtility.systemCopyBuffer = _importPreview.ShareCode; } catch { }
                                _importStatusEn = "Copied ALUP1 share code (" + _importPreview.ShareCode.Length + " chars) to clipboard!";
                                _importStatusZh = "已复制 ALUP1 分享码到剪贴板（" + _importPreview.ShareCode.Length + " 字符）！";
                            }
                        }
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.EndVertical();
                }

                // Active Custom Bindings List
                if (bindings.Count > 0)
                {
                    GUILayout.Label(UiText.T("<b>Active Custom Build Bindings:</b>", "<b>当前生效的自定义 BD 绑定：</b>"));
                    for (int bIdx = bindings.Count - 1; bIdx >= 0; bIdx--)
                    {
                        ImportedBuildBinding b = bindings[bIdx];
                        if (b == null || b.Profile == null) continue;
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(string.Format(
                            "  <color=#66ddff>[{0}]</color> <b>{1}</b> ({2} Lv, {3} MR, {4}, {5})",
                            b.TargetLabel ?? b.TargetKey,
                            b.Profile.GetDisplayName(zh),
                            b.Profile.NormalLevels != null ? b.Profile.NormalLevels.Count : 0,
                            b.Profile.MythicLevels != null ? b.Profile.MythicLevels.Count : 0,
                            b.SourceFormat ?? "Custom",
                            b.ImportedAt ?? ""));
                        if (GUILayout.Button(UiText.T("Copy ALUP1", "复制分享码"), GUILayout.ExpandWidth(false)))
                        {
                            string sc = BuildImportExport.EncodeShareCode(b.Profile);
                            try { GUIUtility.systemCopyBuffer = sc; } catch { }
                            _importStatusEn = "Copied ALUP1 share code for " + b.TargetLabel + " (" + sc.Length + " chars).";
                            _importStatusZh = "已复制【" + b.TargetLabel + "】的 ALUP1 分享码（" + sc.Length + " 字符）。";
                        }
                        if (GUILayout.Button(UiText.T("Unbind", "解绑删除"), GUILayout.ExpandWidth(false)))
                        {
                            ImportedBuildsManager.RemoveBinding(b.TargetKey);
                            _importStatusEn = "Removed custom build binding for " + b.TargetLabel + " (reverted to built-in preset).";
                            _importStatusZh = "已解除【" + b.TargetLabel + "】的自定义绑定（已恢复内置预设）。";
                        }
                        GUILayout.EndHorizontal();
                    }
                }
            }
            GUILayout.EndVertical();
        }

        private static void RunImportPreview(string text, bool zh)
        {
            try
            {
                _importPreview = BuildImportExport.ParseAnyInput(text);
            }
            catch (Exception ex)
            {
                _importPreview = new ImportPreviewResult();
                _importPreview.Success = false;
                _importPreview.ErrorEn = "Preview exception: " + ex.Message;
                _importPreview.ErrorZh = "校验解析异常：" + ex.Message;
                if (ModEntry != null) ModEntry.Logger.Error("RunImportPreview error: " + ex);
            }
            if (_importPreview != null && _importPreview.Success)
            {
                if (!string.IsNullOrEmpty(_importPreview.SuggestedTargetKey))
                {
                    _selectedImportTargetKey = _importPreview.SuggestedTargetKey;
                    _selectedImportTargetLabel = _selectedImportTargetKey == "MC"
                        ? UiText.T("MC", "主角")
                        : (_selectedImportTargetKey == "Pet:All" ? UiText.T("All Pets", "全体宠物") : GetCompanionLabel(_selectedImportTargetKey, zh));
                }
                _importStatusEn = "Preview ready! Confirm target below and click 'Save & Bind Custom Build'.";
                _importStatusZh = "校验预览完成！请确认下方绑定目标后点击「保存并绑定到所选角色」。";
            }
            else
            {
                _importStatusEn = "";
                _importStatusZh = "";
            }
        }

        private static List<KeyValuePair<string, string>> BuildImportTargetOptions(bool zh, bool inGame, List<UnitEntityData> roster)
        {
            List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            list.Add(new KeyValuePair<string, string>("MC", zh ? "主角 (MC)" : "Main Character (MC)"));
            added.Add("MC");

            string[] stdComps = new string[]
            {
                "Seelah", "Camellia", "Lann", "Wenduag", "Woljif", "Ember", "Nenio",
                "Daeran", "Sosiel", "Regill", "Arueshalae", "Greybor", "Ulbrig", "Trever"
            };
            for (int i = 0; i < stdComps.Length; i++)
            {
                string ck = stdComps[i];
                if (added.Add(ck))
                {
                    list.Add(new KeyValuePair<string, string>(ck, GetCompanionLabel(ck, zh)));
                }
            }

            // Include live custom mercenaries / undead companions / specific pets from current roster
            if (inGame && roster != null)
            {
                for (int i = 0; i < roster.Count; i++)
                {
                    UnitEntityData u = roster[i];
                    if (u == null || LevelUpEngine.IsRealMainCharacter(u)) continue;
                    string ck = !u.IsPet ? BuildMatcher.FindCompanionKeyForUnit(u) : null;
                    if (!string.IsNullOrEmpty(ck))
                    {
                        if (added.Add(ck))
                        {
                            list.Add(new KeyValuePair<string, string>(ck, u.CharacterName));
                        }
                    }
                    else
                    {
                        string uk = "Unit:" + LevelUpEngine.GetUnitIdentifierKey(u);
                        if (added.Add(uk))
                        {
                            string tag = u.IsPet ? (zh ? "[宠物]" : "[Pet]") : (zh ? "[佣兵]" : "[Merc]");
                            list.Add(new KeyValuePair<string, string>(uk, tag + u.CharacterName));
                        }
                    }
                }
            }

            list.Add(new KeyValuePair<string, string>("Pet:All", zh ? "全体宠物 (默认)" : "All Pets (Default)"));
            return list;
        }

        private static string BuildClassSummary(UnitEntityData u)
        {
            if (u == null || u.Progression == null || u.Progression.Classes == null) return "-";
            List<string> parts = new List<string>();
            for (int i = 0; i < u.Progression.Classes.Count; i++)
            {
                ClassData cd = u.Progression.Classes[i];
                if (cd == null || cd.CharacterClass == null || cd.CharacterClass.IsMythic) continue;
                string name = !string.IsNullOrEmpty(cd.CharacterClass.Name) ? cd.CharacterClass.Name : cd.CharacterClass.name;
                parts.Add(name + " " + cd.Level);
            }
            return parts.Count > 0 ? string.Join(" / ", parts.ToArray()) : "-";
        }
    }
}

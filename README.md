# AutoLevelUpPro — Pathfinder: Wrath of the Righteous (v2.7+ / DLC1–DLC6)

> **Language / 语言**: [English](#english) | [简体中文](#简体中文)

**Smart Auto Level-Up (Lv.1–20 + Mythic Ranks 1–10 + Spellbooks + Animal Companions + Silent Respec) & PF1e Global Smart Auto-Equip Engine** for *Pathfinder: Wrath of the Righteous* (Unity Mod Manager + Harmony).

- **Author / 作者**: Miyaz (GitHub: `April142521` / Nexus: `142521asd`)
- **Nexus Mods / N 网发布页**: https://www.nexusmods.com/pathfinderwrathoftherighteous/mods/1328
- **Game Version / 适配版本**: WOTR `v2.6+` / `v2.7.0x` (Base Game + DLC1–DLC6)
- **UI & Locale / 界面与多语言**: Full Bilingual UI (`Auto` / `中文` / `English`), 100% Blueprint GUID-indexed — works identically on every game language client.

---

<a id="english"></a>
## English

### 1. Smart Auto Level-Up (Zero-Respec Respecting Base Levels)
- **Dual Companion Presets (A/B Switchable per Companion)**:
  - **Preset A (cRPG Bro Classic — 20 builds)**: Pure/light-multiclass lore-friendly builds covering all 14 main companions, Evil Arueshalae, Queen/Lich Galfrey, and all 4 Lich undead companions (Staunton, Delamere, Ciar, Kestoglyr).
  - **Preset B (aaathl DLC6 Unfair Meta — 14 builds)**: Unfair-difficulty optimized multiclass builds for all 14 main companions, switchable per-companion or all-at-once.
  - **6 Flagship Main Character Mythic Builds**: Angel Merged Oracle, Lich Merged Sorcerer Gish, Sword Saint Fauchard, Trickster Spawn Slayer, Demon Shifter, Legend 2H Fighter — plus safe Auto Class Fallback.
  - **2 Animal Companion / Mount Builds (Lv.0 → 20)**: DPS (`Bully` — Outflank, Tandem Trip, Shatter Defenses) & Tank (`Bulwark` — Dodge, Crane Style/Wing/Riposte), with automatic Lv.4 Intelligence `2 -> 3` unlock.
- **Campaign-Paced Normal / Mythic Interleaving**: Interleaves Mythic Ranks 1–10 at exact campaign unlock levels in both 1-click and background auto-leveling (e.g., MR1 at Lv.6 so Daeran gets *Second Mystery: Nature* before Lv.7 Wolf and Sosiel gets *Impossible Domain: Animal* before Lv.7 Boon Companion).
- **Silent Respec (Skip Level-Up UI)**: Respec single or all companions (skipping MC) back to base level without opening the Level-Up UI popup, preserving 100% of XP and Mythic XP — compatible with Hilor & ToyBox.
- **Owlcat Engine Guardrails**: 3-depth nested `BlueprintFeatureSelection` auto-peek, non-Lawful Monk archetype support (*Drunken Master*), Broken Trickster `Undetectable` raw-alignment fix, and ToyBox/Mod class anti-softlock deadlock breaker.

### 2. PF1e Smart Auto-Equip Engine (Global Hungarian Optimal)
- **Hungarian (Kuhn-Munkres) Connected-Component Global Solver**: Maximizes total party gear value across all 12 non-weapon slots + Weapon Sets, with strict tier priority: **Active 6 Heroes → Active Pets → Bench Heroes → Bench Pets**.
- **PF1e Non-Stacking `ModifierDescriptor` Marginal Gain**: Tracks `Enhancement`, `Deflection`, `NaturalArmorEnhancement`, `Resistance`, `Morale`, `Sacred`, `Profane`, `Insight`, `Luck`, `Competence`, `Alchemical`, `Armor`, and `Shield` separately from stackable bonuses (`Dodge`, `Racial`, `NaturalArmor`, `UntypedStackable`), with optional *Assume Standard Party Buffs* (Mage Armor / Barkskin / Shield of Faith) and duplicate-ring prevention on the same unit.
- **Hard PF1e Guardrails**:
  - **Arcane Spell Failure (ASF > 0) Hard Gate** (respects Bard/Skald/Magus/Bloodrager/Signifer/Mithral/0% ASF Haramaki).
  - **Unarmored Defense ("Pyjama Tank") vs. Armor Focus**: Monk/Scaled Fist/Instinctual Warrior/Shifter/Sword Saint stay strictly naked; *Armor Focus + Mythic Armor Focus* builds never get stripped by *Archmage Armor* and properly score Mithral Heavy Armor as Medium.
  - **Weapon Synergy**: Honors *Weapon Focus*, *Improved Critical*, *Weapon Training* (+ *Gloves of Dueling* / *Fencer's Gift*), *Weapon Finesse*, *TWF* light offhands & Gnome Hooked Hammer double weapons, *Shield Bash*, Archery/Throwing Axes, Caster Staves, and Ulbrig natural-weapon safety.
  - **Pet / Barding Isolation**: Restricts `*Barding` strictly to proficient Animal Companions and skips disabled/polymorphed slots.
  - **Known Bug-Item Avoidance**: Offline database of 3,535 Base + DLC1–6 items (`Builds/item_db.json`) automatically avoids broken/self-damaging traps (e.g., broken *Zaoris's Beauty* ring, *Cloak of Blood Scent* on Instinctual Warriors, self-burning gloves).
  - **ToyBox "Ignore Equipment Restrictions" Immunity**: Explicitly validates all 7 `EquipmentRestriction*` components & proficiencies before equipping.
- **1-Click Undo & Read-Only Diagnostics**: Instant lossless Undo snapshot + 1-click read-only `Builds/AutoLevelUpPro_Diagnostics.txt` export.

### Installation
1. Install [Unity Mod Manager (UMM)](https://www.nexusmods.com/site/mods/21) for *Pathfinder: Wrath of the Righteous*.
2. Download `AutoLevelUpPro_WOTR_1.0.0.zip` from [Releases](https://github.com/April142521/WOTR-AutoLevelUpPro/releases) and drop it into UMM's **Mods** tab.
3. Launch the game and press `Ctrl + F10` to open the AutoLevelUpPro menu.

---

<a id="简体中文"></a>
## 简体中文

《战锤 40K：行商浪人》旗舰 Mod **AutoLevelUpPro** 正统续作，专为《开拓者：正义之怒》（`v2.7+` / 全 DLC1–DLC6，UMM + Harmony）从底层重写。内置全简体中文界面（对齐官方中文译名），全蓝图 100% GUID 精准索引，全语言客户端一致生效。

### 1. 智能自动加点（零洗点，严格尊重队友初始等级与专长）
- **全队友双流派二选一预设（支持逐人或一键切换）**：
  - **预设 A（海外 cRPG Bro 经典/原味线，20 套）**：覆盖全部 14 位主力队友 + 堕落爱露莎蕾 + 加尔弗雷女王 + 4 位巫妖亡灵队友（斯陶顿、德拉米尔、希亚尔、凯斯托格里尔）。
  - **预设 B（中文 aaathl 不公进阶兼职线，14 套）**：针对 DLC6 最新机制打磨的不公平难度进阶构筑。
  - **6 套主角主流神话 BD**：天使合书先知、巫妖合书魔武术士、大砍刀/长刀剑圣、诡计大师巨嗣杀手、恶魔化形师、传奇双手战士，亦支持原职业自动兜底。
  - **动物伙伴 / 坐骑自动升级（Lv.0 → 20）**：内置 **输出型（恶霸 Bully）** 与 **坦克型（壁垒 Bulwark，鹤形拳三件套）**，自动在 4 级补智力 `2 → 3` 解锁包抄 / 接力绊摔 / 粉碎防御。
- **战役节奏普通 / 神话穿插升级**：一键升满与后台自动升级均严格按战役节点穿插普通与神话等级（如 6 级穿插 MR1，确保岱兰先拿自然秘示域再 7 级招狼、索希尔先拿动物领域再 7 级拿好伙伴）。
- **静默洗点模式（跳过加点弹窗）**：支持单人或一键批量静默洗点（默认跳过主角）回初始等级，完整保留 100% 普通与神话经验，兼容百宝袋（ToyBox）与海勒。
- **Owlcat 引擎防卡死护栏**：3 层嵌套专长容器自动透视、非守序武僧（醉拳大师）阵营兼容、**「残缺诡术师」无法侦测阵营 Bug 免疫**，以及百宝袋 / 扩展职业防升级卡死保护。

### 2. PF1e 一键智能分装引擎（匈牙利全局最优 + 一键撤回）
- **匈牙利（Kuhn-Munkres）全局最优分配**：全局求解全队 12 个非武器槽位 + 武器盾牌栏，严格分级优先：**首发 6 人人物 → 首发宠物 → 替补人物 → 替补宠物**（战马绝不会抢主力人物的 +8 极致体能腰带或决斗手套！）。
- **真 PF1e 同类加值不叠加（边际收益计算）**：实时追踪每个角色的增强、偏斜、天生防御增强、抗力、士气、崇圣、亵渎、洞察、运气、表现、炼金、盔甲与盾牌加值上限，与可叠加加值（闪避、种族、天生防御、未命名）严格分离；支持「假定常驻队伍 Buff（树肤 / 虔诚护盾 / 法师护甲）」，并强制拦截同人双戒戴重复/低阶同类防护戒指。
- **硬核 PF1e 护栏**：
  - **奥术施法失败率（ASF > 0）硬拦截**（自动识别诗人/歌者/魔战士/血怒者/秘银甲/零 ASF 腹卷）。
  - **睡衣坦克 vs 盔甲专攻分流**：武僧 / 鳞拳 / 先觉斗士 / 化形师 / 剑圣严格裸甲不持盾；点出 `盔甲专攻 + 神话盔甲专攻` 的穿甲流绝不会被 `大法师护甲` 误判脱甲，且正确将秘银重甲按中甲计分。
  - **武器与流派精准适配**：尊重武器专攻、精通重击、武器训练（自动分配 `决斗手套` / `剑师之赐`）、武器娴熟、双持轻型副手与侏儒勾锤双头武器、盾击、弓箭/双飞斧、纯法术杖及乌布里格天然武器保护。
  - **宠物与马铠完全隔离**：马铠仅分配给具备马铠擅长的动物伙伴，自动跳过变形中单位、禁用槽位、快捷栏、不可卸装与未鉴定物品。
  - **已知失效 / Bug 装备自动避坑**：内置全本体 + DLC1–DLC6 共 3,535 件装备离线库（`Builds/item_db.json`），自动避开失效的「札欧瑞丝的美丽」戒指、先觉斗士无效的「嗅血斗篷」与自伤 2d6 火焰的「燃火之物的呼唤（手套版）」。
  - **免疫 ToyBox「无视装备限制」**：显式复核全部 7 类 `EquipmentRestriction` 组件与武器/护甲擅长。
- **一键无损撤回（Undo）+ 只读诊断报告**：不满意一键还原所有槽位，支持一键导出 `Builds/AutoLevelUpPro_Diagnostics.txt` 排查配装。

### 安装与使用
1. 为《开拓者：正义之怒》安装 [Unity Mod Manager (UMM)](https://www.nexusmods.com/site/mods/21)。
2. 前往 [Releases](https://github.com/April142521/WOTR-AutoLevelUpPro/releases) 下载 `AutoLevelUpPro_WOTR_1.0.0.zip`，直接拖入 UMM 的 **Mods** 标签页安装。
3. 进入游戏后按 `Ctrl + F10` 呼出面板（顶部可切换 `Auto` / `中文` / `EN`）。
4. `Builds/` 目录下的 `builds.json`、`gear_profiles.json`、`item_db.json` 均为外置可编辑 JSON，支持游戏内一键热重载。

---

## Credits / 致谢
- **cRPG Bro**: Inspiration & reference for Preset A Classic, Lich Companions & MC builds.
- **aaathl**: Inspiration & reference for Preset B DLC6 Unfair builds, PF1e stacking rules, and bug-item avoidance list.

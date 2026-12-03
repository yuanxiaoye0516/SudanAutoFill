using System;
using System.Collections.Generic;
using SudanAutoFill.UI;

namespace SudanAutoFill;

/// <summary>
/// 控制页的行定义：每个功能一个开关（或整数调节）。这是「每种情况都写一个开关按钮」的唯一来源，
/// 新增功能时在这里加一行即可。
/// </summary>
internal static class ControlRows
{
    internal static List<ControlRow> Build(AutoFillConfig cfg, Action changed)
    {
        List<ControlRow> rows = new List<ControlRow>();

        void Toggle(string key, string label, string hint, Func<bool> get, Action<bool> set)
        {
            rows.Add(new ControlRow
            {
                Key = key,
                Label = label,
                Hint = hint,
                Get = () => get(),
                Set = v => { set(v); cfg.Save(); changed(); }
            });
        }

        void IntRow(string key, string label, string hint, Func<int> get, Action<int> set, int min, int max)
        {
            rows.Add(new ControlRow
            {
                Key = key,
                Label = label,
                Hint = hint,
                IsInt = true,
                GetInt = () => get(),
                SetInt = v => { set(Math.Clamp(v, min, max)); cfg.Save(); changed(); },
                Min = min,
                Max = max,
                Get = () => false
            });
        }

        // ---- 基础 ----
        Toggle("Enabled", "自动填充总开关", "关掉后 F7/F8 手动仍可用", () => cfg.Enabled, v => cfg.Enabled = v);
        Toggle("FillAtDayStart", "天亮时自动填充", "", () => cfg.FillAtDayStart, v => cfg.FillAtDayStart = v);
        Toggle("FillOnNewRite", "新仪式出现时自动填充", "", () => cfg.FillOnNewRite, v => cfg.FillOnNewRite = v);
        Toggle("FillOptionalSlots", "也填可留空的槽位", "关掉只填必填槽", () => cfg.FillOptionalSlots, v => cfg.FillOptionalSlots = v);
        Toggle("IncludeItems", "允许自动放道具", "默认只放人物卡", () => cfg.IncludeItems, v => cfg.IncludeItems = v);
        Toggle("AutoPayCosts", "自动支付仪式费用槽", "金币/消耗品（默认开，只限本模组仪式）", () => cfg.AutoPayCosts, v => cfg.AutoPayCosts = v);
        Toggle("AutoPayAllCosts", "对所有仪式自动付费用", "默认关；打开后会像以前一样给所有仪式付金币/消耗品", () => cfg.AutoPayAllCosts, v => cfg.AutoPayAllCosts = v);
        Toggle("InjectSettingsRow", "在游戏设置里也加开关", "默认关（控制页 F6 已足够；减少 UI 冲突风险）", () => cfg.InjectSettingsRow, v => cfg.InjectSettingsRow = v);
        Toggle("IncludeProtagonist", "允许自动放主角卡", "", () => cfg.IncludeProtagonist, v => cfg.IncludeProtagonist = v);
        Toggle("SkipEnemyRites", "跳过敌人仪式", "心灵之战等", () => cfg.SkipEnemyRites, v => cfg.SkipEnemyRites = v);
        Toggle("SkipEnemySlots", "跳过敌人槽位", "部分仪式里标了对手/目标的槽；默认不跳", () => cfg.SkipEnemySlots, v => cfg.SkipEnemySlots = v);
        Toggle("SkipAdsorbSlots", "跳过开仪式自动吸附的槽", "", () => cfg.SkipAdsorbSlots, v => cfg.SkipAdsorbSlots = v);
        Toggle("SkipLlmDialogueRites", "跳过密语已覆盖的日常仪式", "避免和苏丹的密语抢卡", () => cfg.SkipLlmDialogueRites, v => cfg.SkipLlmDialogueRites = v);
        Toggle("LogDetails", "记录详细日志", "每次放了谁都会写日志；默认开", () => cfg.LogDetails, v => cfg.LogDetails = v);

        // ---- 1 食客 ----
        Toggle("ExcludeGuestFollowers", "【1】食客不参与仪式", "罪犯的投奔招募的食客（默认排除）", () => cfg.ExcludeGuestFollowers, v => cfg.ExcludeGuestFollowers = v);

        // ---- 2 自动俺寻思 ----
        Toggle("AutoThinkGold", "【2】自动俺寻思：金币", "用金币开日常赚钱仪式，再按属性排人", () => cfg.AutoThinkGold, v => cfg.AutoThinkGold = v);
        Toggle("AutoThinkIntel", "【2】自动俺寻思：情报", "用情报开日常情报仪式，再按属性排人", () => cfg.AutoThinkIntel, v => cfg.AutoThinkIntel = v);
        Toggle("SpendThinkMaterials", "【2】俺寻思时消耗金币/情报", "和游戏内手动俺寻思一致", () => cfg.SpendThinkMaterials, v => cfg.SpendThinkMaterials = v);

        // ---- 3 追随者仪式 ----
        Toggle("AutoThinkFollowers", "【3】自动俺寻思：追随者个人仪式", "默认关闭；金币不足时不会触发", () => cfg.AutoThinkFollowers, v => cfg.AutoThinkFollowers = v);
        Toggle("RequireGoldForThink", "【3】金币不足不触发俺寻思", "需要金币的仪式先检查金币够不够", () => cfg.RequireGoldForThink, v => cfg.RequireGoldForThink = v);
        Toggle("MakeupDifferentTargets", "【3.1】化妆：每次换没画过妆的人", "马尔基娜", () => cfg.MakeupDifferentTargets, v => cfg.MakeupDifferentTargets = v);
        Toggle("PreferMakeupLab", "【3.1】优先「妆客的研究所」", "手牌有合适的人时，不派马尔基娜去化妆", () => cfg.PreferMakeupLab, v => cfg.PreferMakeupLab = v);
        IntRow("MakeupResearchChoice", "【3.1】妆容研究自动选项", "0=不自动/手动 1=善人 2=恶人 3=权贵 4=侠义", () => cfg.MakeupResearchChoice, v => cfg.MakeupResearchChoice = v, 0, 4);
        Toggle("TattooDifferentTargets", "【3.2】刺青：每次换没刺过青的人", "拜玲耶", () => cfg.TattooDifferentTargets, v => cfg.TattooDifferentTargets = v);
        Toggle("AutoJewelryDesign", "【3.3】热娜：灵感够了自动珠宝设计", "", () => cfg.AutoJewelryDesign, v => cfg.AutoJewelryDesign = v);
        IntRow("JewelryInspirationThreshold", "【3.3】热娜灵感阈值", "默认 10", () => cfg.JewelryInspirationThreshold, v => cfg.JewelryInspirationThreshold = v, 0, 99);
        Toggle("JewelryIncludeWisdom", "【3.3】阈值也算智慧", "数据里珠宝设计用 智慧+灵感；默认只按灵感", () => cfg.JewelryIncludeWisdom, v => cfg.JewelryIncludeWisdom = v);
        Toggle("AutoWritePoem", "【3.4】哈桑：灵感够了自动写诗", "", () => cfg.AutoWritePoem, v => cfg.AutoWritePoem = v);
        IntRow("PoemInspirationThreshold", "【3.4】哈桑灵感阈值", "默认 10", () => cfg.PoemInspirationThreshold, v => cfg.PoemInspirationThreshold = v, 0, 99);
        Toggle("PoemPreferWorstIntel", "【3.4】写诗优先用属性最劣的情报", "关掉则优先属性最好的情报", () => cfg.PoemPreferWorstIntel, v => cfg.PoemPreferWorstIntel = v);
        Toggle("AutoLongTermResearch", "【3.5】玛希尔：自动长期研究", "", () => cfg.AutoLongTermResearch, v => cfg.AutoLongTermResearch = v);
        Toggle("AutoCook", "【3.6】哈比卜：自动填 5 金币和食材", "可做菜的书籍/物品", () => cfg.AutoCook, v => cfg.AutoCook = v);

        // ---- 4 读书 ----
        Toggle("AutoReadBooks", "【4】自动俺寻思书籍并填读书仪式", "填完仪式后按剩余人手属性针对性选书", () => cfg.AutoReadBooks, v => cfg.AutoReadBooks = v);
        Toggle("AllBooksToRumeila", "【4】所有书都给鲁梅拉读", "特殊开关", () => cfg.AllBooksToRumeila, v => cfg.AllBooksToRumeila = v);

        // ---- 5 特殊偏好 ----
        Toggle("PowerGamePreferBecky", "【5】权力的游戏优先贝姬夫人", "反对>支持时会换人", () => cfg.PowerGamePreferBecky, v => cfg.PowerGamePreferBecky = v);
        Toggle("PowerGamePreferXiaoLiu", "【5】权力的游戏优先小留", "反对>支持时会换人", () => cfg.PowerGamePreferXiaoLiu, v => cfg.PowerGamePreferXiaoLiu = v);
        Toggle("KeepHotnaInBath", "【5】热娜常驻浴池", "让她持续涨灵感", () => cfg.KeepHotnaInBath, v => cfg.KeepHotnaInBath = v);
        Toggle("KeepHassanInGovernS2", "【5】哈桑常驻治理家业 s2", "让他持续涨灵感", () => cfg.KeepHassanInGovernS2, v => cfg.KeepHassanInGovernS2 = v);

        return rows;
    }
}
using System;
using Il2Cpp;
using MelonLoader;
using SudanAutoFill.Api;

namespace SudanAutoFill;

/// <summary>
/// 【3】俺寻思追随者后会出现的个人仪式（默认关闭；每项独立开关；金币不足不触发）。
/// 已知映射（来自基础配置 cfg/rite/5000002.json 的俺寻思分支）：
///   玛希尔 2000352 → 5000734 长期研究（金币 5 起）
///   热娜   2000019 → 5000100 珠宝设计（金币 5；消耗灵感）
///   马尔基娜 2000459 → 5000101 裁缝店/化妆（金币 5；每人只能化一次）
///   哈桑   2000460 → loot 6000058 诗兴大发（消耗灵感，随机 5000105-08）
///   拜铃耶 2000022 → 刺青仪式（待数据确认）
///   哈比卜 2000014 → 「能吃吗？怎么吃？好吃吗？」（待数据确认）
/// </summary>
internal static class FollowerThink
{
    private const int CardMashir = 2000352;
    private const int CardHotna = 2000019;
    private const int CardMarjina = 2000459;
    private const int CardHassan = 2000460;
    private const int CardBailingye = 2000022;
    private const int CardHabbib = 2000014;
    private const int CardMakeupStudy = 2001298; // 「妆容的研究」

    private const int RiteLongResearch = 5000734;
    private const int RiteJewelry = 5000100;
    private const int RiteMakeup = 5000101;
    private const int LootPoem = 6000058;

    internal static void RunDaily(AutoFillConfig cfg)
    {
        try
        {
            if (Common.Player == null) return;
            TryLongResearch(cfg);
            TryJewelry(cfg);
            TryMakeup(cfg);
            TryPoem(cfg);
            TryCook(cfg);
            TryTattoo(cfg);
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 追随者俺寻思出错：" + e.Message);
        }
    }

    private static void TryLongResearch(AutoFillConfig cfg)
    {
        if (!cfg.AutoThinkFollowers || !cfg.AutoLongTermResearch) return;
        int key = Counters.FollowerThinkBase + 0;
        if (Counters.DoneToday(key)) return;
        Card? card = FindInHand(CardMashir);
        if (card == null) return;
        if (!GoldOk(cfg, RiteLongResearch)) return;
        if (OperationRunner.OpenRite(RiteLongResearch))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 玛希尔：自动俺寻思「长期研究」。");
        }
        else MelonLogger.Warning("[自动填充] 玛希尔：开启长期研究失败（可能前置条件不满足）。");
    }

    private static void TryJewelry(AutoFillConfig cfg)
    {
        if (!cfg.AutoThinkFollowers || !cfg.AutoJewelryDesign) return;
        int key = Counters.FollowerThinkBase + 1;
        if (Counters.DoneToday(key)) return;
        Card? card = FindInHand(CardHotna);
        if (card == null) return;
        int inspiration = Res.TagValue(card, Res.InspirationCode);
        if (cfg.JewelryIncludeWisdom) inspiration += Res.TagValue(card, "wisdom");
        if (inspiration < cfg.JewelryInspirationThreshold) return;
        if (!GoldOk(cfg, RiteJewelry)) return;
        if (OperationRunner.OpenRite(RiteJewelry))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 热娜：灵感达标，自动俺寻思「珠宝设计」。");
        }
    }

    private static void TryMakeup(AutoFillConfig cfg)
    {
        if (!cfg.AutoThinkFollowers || !cfg.MakeupDifferentTargets) return;
        int key = Counters.FollowerThinkBase + 2;
        if (Counters.DoneToday(key)) return;
        if (FindInHand(CardMarjina) == null) return;
        if (cfg.PreferMakeupLab && FindInHand(CardMakeupStudy) != null)
        {
            int choice = cfg.MakeupResearchChoice;
            if (choice >= 1 && choice <= 4)
            {
                if (Counters.Get(7000808) >= 1 && Counters.Get(7000812) < 1 && Counters.Get(7100004) >= 8)
                {
                    int loot = choice == 1 ? 6000301 : choice == 2 ? 6000204 : choice == 3 ? 6000205 : 6000206;
                    if (OperationRunner.OpenLoot(loot))
                    {
                        Card? study = FindInHand(CardMakeupStudy);
                        if (study != null) Cards.RemovePermanent(study);
                        Cards.RefreshHand();
                        Counters.MarkToday(key);
                        MelonLogger.Msg("[自动填充] 马尔基娜：自动触发「妆容的研究」选项 " + choice + "（loot " + loot + "）。");
                        return;
                    }
                }
                else
                {
                    MelonLogger.Msg("[自动填充] 马尔基娜：妆容的研究条件未满足（计数不足），本次不冒险触发。");
                }
            }
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 马尔基娜：「妆容的研究」在手，按开关优先走研究所（当前为不自动/手动选项，今天先不化妆）。");
            return;
        }
        if (!GoldOk(cfg, RiteMakeup)) return;
        if (OperationRunner.OpenRite(RiteMakeup))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 马尔基娜：自动俺寻思「裁缝店（化妆）」。");
        }
    }

    private static void TryPoem(AutoFillConfig cfg)
    {
        if (!cfg.AutoThinkFollowers || !cfg.AutoWritePoem) return;
        int key = Counters.FollowerThinkBase + 3;
        if (Counters.DoneToday(key)) return;
        Card? card = FindInHand(CardHassan);
        if (card == null) return;
        if (Res.TagValue(card, Res.InspirationCode) < cfg.PoemInspirationThreshold) return;
        if (OperationRunner.OpenLoot(LootPoem))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 哈桑：灵感达标，自动俺寻思「诗兴大发」。");
        }
    }

    private static void TryCook(AutoFillConfig cfg)
    {
        // 3.6 默认开：哈比卜「能吃吗？怎么吃？好吃吗？」= 5008132（配置需要 10 金币）。
        if (!cfg.AutoCook) return;
        int key = Counters.FollowerThinkBase + 4;
        if (Counters.DoneToday(key)) return;
        if (FindInHand(CardHabbib) == null) return;
        if (Counters.Get(7000520) > 0) return; // 已有在途的大餐
        if (Res.CoinCount() < 10) { MelonLogger.Msg("[自动填充] 哈比卜大餐需要 10 金币，现有 " + Res.CoinCount() + "，跳过。"); return; }
        if (OperationRunner.OpenRite(5008132))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 哈比卜：自动俺寻思「能吃吗？好吃吗？怎么吃？」。");
        }
        else MelonLogger.Warning("[自动填充] 哈比卜：开启大餐失败（可能前置条件不满足）。");
    }

    private static void TryTattoo(AutoFillConfig cfg)
    {
        // 3.2 拜铃耶刺青 = 5008178（需要 5 金币；计数 7000643 为在途闸门）。
        if (!cfg.AutoThinkFollowers || !cfg.TattooDifferentTargets) return;
        int key = Counters.FollowerThinkBase + 5;
        if (Counters.DoneToday(key)) return;
        if (FindInHand(CardBailingye) == null) return;
        if (Counters.Get(7000643) > 0) return;
        if (!GoldOk(cfg, 5008178)) return;
        if (OperationRunner.OpenRite(5008178))
        {
            Counters.MarkToday(key);
            MelonLogger.Msg("[自动填充] 拜铃耶：自动俺寻思「刺肉者（刺青）」。");
        }
        else MelonLogger.Warning("[自动填充] 拜铃耶：开启刺肉者失败（可能前置条件不满足）。");
    }

    private static Card? FindInHand(int cardId)
    {
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return null;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c != null && c.id == cardId) return c;
        }
        return null;
    }

    private static bool GoldOk(AutoFillConfig cfg, int riteId)
    {
        if (!cfg.RequireGoldForThink) return true;
        int need = Math.Max(1, Res.GoldCostMin(riteId));
        int coins = Res.CoinCount();
        if (coins < need)
        {
            MelonLogger.Msg($"[自动填充] 金币不足（需要 {need}，现有 {coins}），跳过仪式 {riteId}。");
            return false;
        }
        return true;
    }
}
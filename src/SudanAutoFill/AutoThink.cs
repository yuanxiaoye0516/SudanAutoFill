using System;
using Il2Cpp;
using MelonLoader;
using SudanAutoFill.Api;

namespace SudanAutoFill;

/// <summary>
/// 【2】自动俺寻思：金币 / 情报。
/// 做法（按 api 调研）：用游戏自己的 Operations 执行 {"loot":6000501/6000502, "counter+7000115/116":1}，
/// 走游戏原生随机池开出日常仪式；开出的仪式由 AddRite 钩子按属性自动排人。
/// 注意：7000115/116 是「在途信号量」，不是次数；每天最多一次用自建 counter 记录 player.round。
/// </summary>
internal static class AutoThink
{
    internal static readonly int[] GoldRites = { 5003020, 5003022, 5003024, 5003025, 5003026 };
    internal static readonly int[] IntelRites = { 5003021, 5003023 };
    internal const int GoldSemaphore = 7000115;
    internal const int IntelSemaphore = 7000116;
    internal const int GoldLootId = 6000501;
    internal const int IntelLootId = 6000502;
    internal const int GoldCardId = 2000029;

    internal static void RunDaily(AutoFillConfig cfg)
    {
        try
        {
            Player? player = Common.Player;
            if (player == null) return;
            Counters.RepairThinkSemaphore(GoldSemaphore, GoldRites);
            Counters.RepairThinkSemaphore(IntelSemaphore, IntelRites);
            if (cfg.AutoThinkGold) TryGold(cfg);
            if (cfg.AutoThinkIntel) TryIntel(cfg);
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 自动俺寻思出错：" + e.Message);
        }
    }

    private static void TryGold(AutoFillConfig cfg)
    {
        if (Counters.DoneToday(Counters.ThinkGoldDay)) return;
        if (Counters.Get(GoldSemaphore) > 0)
        {
            MelonLogger.Msg("[自动填充] 自动俺寻思（金币）：上一次的仪式还没结算，今天先不触发。");
            return;
        }
        int coins = Res.CoinCount();
        if (coins <= 0) return;

        if (OperationRunner.OpenLoot(GoldLootId, GoldSemaphore))
        {
            Counters.MarkToday(Counters.ThinkGoldDay);
            if (cfg.SpendThinkMaterials) Cards.SpendStack(GoldCardId, 1);
            Cards.RefreshHand();
            MelonLogger.Msg($"[自动填充] 自动俺寻思（金币）：已开出日常赚钱仪式（剩余金币 {Res.CoinCount()}）。");
        }
    }

    private static void TryIntel(AutoFillConfig cfg)
    {
        if (Counters.DoneToday(Counters.ThinkIntelDay)) return;
        if (Counters.Get(IntelSemaphore) > 0)
        {
            MelonLogger.Msg("[自动填充] 自动俺寻思（情报）：上一次的仪式还没结算，今天先不触发。");
            return;
        }
        var intel = Res.IntelCards();
        if (intel.Count == 0) return;

        if (OperationRunner.OpenLoot(IntelLootId, IntelSemaphore))
        {
            Counters.MarkToday(Counters.ThinkIntelDay);
            if (cfg.SpendThinkMaterials && intel[0] != null) Cards.SpendStack(intel[0].id, 1);
            Cards.RefreshHand();
            MelonLogger.Msg($"[自动填充] 自动俺寻思（情报）：已开出日常情报仪式（剩余情报 {Res.IntelCount()}）。");
        }
    }
}
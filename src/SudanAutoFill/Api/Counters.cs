using System;
using Il2Cpp;
using MelonLoader;

namespace SudanAutoFill.Api;

/// <summary>计数器读写 + 「每天只做一次」+ 金币/情报俺寻思的在途信号量处理。</summary>
internal static class Counters
{
    // 自用段：避开官方 7000xxx/71xxxxx/72xxxxx、密语 7888001~7888064。
    internal const int MineBase = 7888200;
    internal const int ThinkGoldDay = 7888210;
    internal const int ThinkIntelDay = 7888211;
    internal const int FollowerThinkBase = 7888212; // + index
    internal const int ReadBookDay = 7888230;

    internal static int Get(int id)
    {
        Player? p = Common.Player;
        if (p == null) return 0;
        try { return PlayerExtensions.GetCounter(p, id); }
        catch { try { return p.counter != null && p.counter.ContainsKey(id) ? p.counter[id] : 0; } catch { return 0; } }
    }

    internal static void Set(int id, int value)
    {
        Player? p = Common.Player;
        if (p == null) return;
        try { PlayerExtensions.SetCounter(p, id, value); }
        catch { try { if (p.counter != null) p.counter[id] = value; } catch { } }
    }

    internal static void Add(int id, int delta)
    {
        Player? p = Common.Player;
        if (p == null) return;
        try
        {
            if (delta >= 0) PlayerExtensions.AddCounter(p, id, delta);
            else PlayerExtensions.SubCounter(p, id, -delta);
        }
        catch { try { if (p.counter != null) p.counter[id] = Get(id) + delta; } catch { } }
    }

    /// <summary>今天是否已经做过（用 counter 存 player.round，回档/读档不重复）。
    /// 注意 round=0（新局开场）要按第 1 天算，否则 0>=0 恒真会导致功能静默跳过。</summary>
    private static int TodayRound => Math.Max(1, Common.Player?.round ?? 0);

    internal static bool DoneToday(int key) => Get(key) >= TodayRound;

    internal static void MarkToday(int key) => Set(key, TodayRound);

    /// <summary>修「金币/情报俺寻思在途信号量」：计数器 >0 但场上已经没有对应仪式时，复位成 0。</summary>
    internal static void RepairThinkSemaphore(int semaphoreId, int[] riteIds)
    {
        if (Get(semaphoreId) <= 0) return;
        Player? p = Common.Player;
        if (p?.rites == null) return;
        for (int i = 0; i < p.rites.Count; i++)
        {
            Rite? r = p.rites[i];
            if (r == null) continue;
            if (Array.IndexOf(riteIds, r.id) >= 0) return; // 还在途，别动
        }
        MelonLogger.Warning("[自动填充] 修复俺寻思信号量 " + semaphoreId + "（场上已无对应仪式）。");
        Set(semaphoreId, 0);
    }
}
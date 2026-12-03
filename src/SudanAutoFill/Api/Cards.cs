extern alias GameAsm;
using System;
using Il2Cpp;

namespace SudanAutoFill.Api;

/// <summary>安全地消耗/移出手牌卡（金币堆叠、情报卡等）。</summary>
internal static class Cards
{
    internal static bool SpendStack(int cardId, int n)
    {
        Player? p = Common.Player;
        if (p == null || n <= 0) return false;
        Il2CppSystem.Collections.Generic.List<Card>? hand = PlayerExtensions.GetHandCards(p);
        if (hand == null) return false;
        int left = n;
        for (int i = hand.Count - 1; i >= 0 && left > 0; i--)
        {
            Card? c = hand[i];
            if (c == null || c.id != cardId) continue;
            int have = Math.Max(1, c.count);
            if (c.count > left)
            {
                c.count -= left;
                left = 0;
            }
            else
            {
                left -= have;
                RemovePermanent(c);
            }
        }
        return left <= 0;
    }

    /// <summary>从手牌里移除一张指定 uid 的卡（不消灭，可用于放回仪式/换人）。</summary>
    internal static Card? Detach(Card card)
    {
        Player? p = Common.Player;
        if (p == null || card == null) return null;
        try { return PlayerExtensions.RemoveCard(p, card.uid); } catch { return null; }
    }

    internal static void RemovePermanent(Card card)
    {
        if (card == null) return;
        try
        {
            GameAsm::Il2Cpp.GameController? game = GameAsm::Il2Cpp.GameController.Inst;
            if (game != null) game.RemoveCard(card);
            else
            {
                Player? p = Common.Player;
                if (p != null) PlayerExtensions.RemoveCard(p, card.uid);
            }
        }
        catch { }
    }

    internal static void RefreshHand()
    {
        try
        {
            GameAsm::Il2Cpp.GameController? game = GameAsm::Il2Cpp.GameController.Inst;
            if (game == null) return;
            game.UpdateHandCards(false);
            game.CheckUseableHandCards();
            game.RequestSavePlayer();
        }
        catch { }
    }
}
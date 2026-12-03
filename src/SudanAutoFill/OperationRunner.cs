extern alias GameAsm;
using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using MelonLoader;

namespace SudanAutoFill;

/// <summary>
/// 用游戏自己的 Operations 执行器做「开仪式 / 加计数器 / 发卡」等操作（参考苏丹的密语的 EffectExecutor）。
/// 例：Run("{\"rite\":5003020,\"counter+7000115\":1}") 会直接开出「俺寻思金币」对应的日常仪式。
/// </summary>
internal static class OperationRunner
{
    internal static bool Run(string json)
    {
        try
        {
            Operations operations = Parse<Operations>(json);
            GameAsm::Il2Cpp.OperationsExtensions.Start(operations, new OperationContext(), false, false);
            return true;
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 执行操作失败（" + json + "）：" + e.Message);
            return false;
        }
    }

    /// <summary>开一个仪式（可选：顺手给某个计数器 +1，让游戏认为今天已经用过该途径）。</summary>
    internal static bool OpenRite(int riteId, int? counterId = null)
    {
        string json = "{\"rite\":" + riteId;
        if (counterId.HasValue) json += ",\"counter+" + counterId.Value + "\":1";
        json += "}";
        return Run(json);
    }

    /// <summary>用游戏的随机池开一个俺寻思分支（如金币池 6000501 / 情报池 6000502 / 诗兴大发 6000058）。</summary>
    internal static bool OpenLoot(int lootId, int? counterId = null)
    {
        string json = "{\"loot\":" + lootId;
        if (counterId.HasValue) json += ",\"counter+" + counterId.Value + "\":1";
        json += "}";
        return Run(json);
    }

    /// <summary>用游戏 JSON 反序列化构造一张卡（调试/补卡用），并尝试 Init 填充卡数据。</summary>
    internal static Card? NewCard(int id, int uid)
    {
        try
        {
            Card card = Parse<Card>("{\"uid\":" + uid + ",\"id\":" + id + ",\"count\":1}");
            try { card.Init(); } catch { }
            return card;
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 构造卡失败 id=" + id + "：" + e.Message);
            return null;
        }
    }

    private static T Parse<T>(string json) where T : Il2CppObjectBase
    {
        List<ITagSync> synced = new List<ITagSync>();
        Il2CppSystem.Action<ITagSync>? previous = CommonFunction.AddTagSync;
        CommonFunction.AddTagSync = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ITagSync>>(new Action<ITagSync>(synced.Add));
        try
        {
            Il2CppSystem.Object? obj = Il2CppDataNode.Json.JsonSerializer.DeserializeByType(json, Il2CppType.Of<T>(), null);
            T? result = obj != null ? obj.TryCast<T>() : null;
            if (result == null) throw new InvalidOperationException("无法解析为 " + typeof(T).Name + "：" + json);
            foreach (ITagSync item in synced) item.SyncTag();
            return result;
        }
        finally
        {
            CommonFunction.AddTagSync = previous;
        }
    }
}
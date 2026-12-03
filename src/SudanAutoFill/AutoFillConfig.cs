using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MelonLoader.Utils;

namespace SudanAutoFill;

/// <summary>
/// 配置。文件位置：&lt;游戏目录&gt;\UserData\SudanAutoFill\config.json（首次运行自动生成）。
/// 每个功能都有独立开关，控制页（F6）会读写同一份配置。
/// </summary>
internal sealed class AutoFillConfig
{
    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // ---------------- 基础 ----------------
    /// <summary>总开关。关闭后 F7/F8 手动仍可用。</summary>
    public bool Enabled { get; set; } = true;
    public bool FillAtDayStart { get; set; } = true;
    public bool FillOnNewRite { get; set; } = true;
    public bool IncludeItems { get; set; } = false;
    public bool IncludeProtagonist { get; set; } = false;
    public bool FillOptionalSlots { get; set; } = true;
    public bool SkipEnemySlots { get; set; } = false;
    public bool SkipEnemyRites { get; set; } = true;
    public bool SkipAdsorbSlots { get; set; } = true;
    public int[] SkipRiteIds { get; set; } = Array.Empty<int>();
    public bool SkipLlmDialogueRites { get; set; } = false;
    public bool LogDetails { get; set; } = true;
    /// <summary>不自动放进仪式的卡牌标签（高级项）。</summary>
    public string[] ExcludeTags { get; set; } = Array.Empty<string>();

    // ---------------- 1. 食客 ----------------
    /// <summary>【1】从「罪犯的投奔」招募的食客默认不参与仪式（默认开）。</summary>
    public bool ExcludeGuestFollowers { get; set; } = true;

    // ---------------- 2. 自动俺寻思金币 / 情报 ----------------
    /// <summary>【2】自动用金币俺寻思（开日常赚钱仪式），默认开。</summary>
    public bool AutoThinkGold { get; set; } = true;
    /// <summary>【2】自动用情报俺寻思（开日常情报仪式），默认开。</summary>
    public bool AutoThinkIntel { get; set; } = true;

    // ---------------- 3. 俺寻思追随者仪式 ----------------
    /// <summary>【3】俺寻思追随者会出现的个人仪式，默认关。</summary>
    public bool AutoThinkFollowers { get; set; } = false;
    /// <summary>是否对所有仪式的费用槽自动支付（默认关：只自动支付本模组功能仪式）。</summary>
    public bool AutoPayAllCosts { get; set; } = false;

    /// <summary>是否在游戏原生设置里再插入一个开关行（默认关，减少与游戏 UI 的交互风险）。</summary>
    public bool InjectSettingsRow { get; set; } = false;

    /// <summary>自动支付仪式费用槽（金币/消耗品），默认开；范围默认只限本模组功能仪式。</summary>
    public bool AutoPayCosts { get; set; } = true;

    /// <summary>【2】自动俺寻思时消耗手牌里的金币/情报（默认开，和游戏里手动俺寻思一致）。</summary>
    public bool SpendThinkMaterials { get; set; } = true;

    /// <summary>【3】金币不够时不触发需要金币的俺寻思仪式（默认开）。</summary>
    public bool RequireGoldForThink { get; set; } = true;
    /// <summary>【3.1】马尔基娜化妆：每次填不同的、没画过妆的人（默认开）。</summary>
    public bool MakeupDifferentTargets { get; set; } = true;
    /// <summary>【3.1】「妆容的研究」事件自动选项：0=不自动（跳过化妆等手动），1=善人，2=恶人，3=权贵，4=侠义之士。</summary>
    public int MakeupResearchChoice { get; set; } = 0;

    /// <summary>【3.1】手牌有符合条件的人时，优先俺寻思「妆客的研究所」而不是让马尔基娜去化妆（默认开）。</summary>
    public bool PreferMakeupLab { get; set; } = true;
    /// <summary>【3.2】拜玲耶刺青：每次填不同的、没刺过青的人（默认开）。</summary>
    public bool TattooDifferentTargets { get; set; } = true;
    /// <summary>【3.3】热娜灵感达到阈值时自动俺寻思开启「珠宝设计」（默认开）。</summary>
    public bool AutoJewelryDesign { get; set; } = true;
    /// <summary>【3.3】判定阈值时是否把「智慧」也算进去（数据里珠宝设计实际用 智慧+灵感；默认只按灵感）。</summary>
    public bool JewelryIncludeWisdom { get; set; } = false;

    /// <summary>【3.3】热娜灵感阈值，默认 10。</summary>
    public int JewelryInspirationThreshold { get; set; } = 10;
    /// <summary>【3.4】哈桑灵感达到阈值时自动俺寻思「开始写诗」（默认开）。</summary>
    public bool AutoWritePoem { get; set; } = true;
    /// <summary>【3.4】哈桑灵感阈值，默认 10。</summary>
    public int PoemInspirationThreshold { get; set; } = 10;
    /// <summary>【3.4】写诗需要填充不同属性的情报：true=优先属性最劣的，false=优先属性最好的（默认 true）。</summary>
    public bool PoemPreferWorstIntel { get; set; } = true;
    /// <summary>【3.5】玛希尔俺寻思后自动开启「长期研究」（默认开）。</summary>
    public bool AutoLongTermResearch { get; set; } = true;
    /// <summary>【3.6】哈比卜俺寻思后自动填 5 金币和可做菜的书籍/物品（默认开）。</summary>
    public bool AutoCook { get; set; } = true;

    // ---------------- 4. 读书仪式 ----------------
    /// <summary>【4】俺寻思书籍开启读书仪式；仪式填完后按剩余人手属性针对性选书（默认开）。</summary>
    public bool AutoReadBooks { get; set; } = true;
    /// <summary>【4】特殊开关：所有读书仪式都填鲁梅拉（默认关）。</summary>
    public bool AllBooksToRumeila { get; set; } = false;

    // ---------------- 5. 特殊仪式人员偏好 ----------------
    /// <summary>【5】权力的游戏：优先贝姬夫人（默认关）。</summary>
    public bool PowerGamePreferBecky { get; set; } = true;
    /// <summary>【5】权力的游戏：优先小留（默认关）。</summary>
    public bool PowerGamePreferXiaoLiu { get; set; } = true;
    /// <summary>【5】热娜默认常驻浴池仪式（涨灵感，默认开）。</summary>
    public bool KeepHotnaInBath { get; set; } = true;
    /// <summary>【5】哈桑默认常驻治理家业的 s2 位（涨灵感，默认开）。</summary>
    public bool KeepHassanInGovernS2 { get; set; } = true;

    [JsonIgnore]
    public static string Directory => Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill");

    [JsonIgnore]
    public static string FilePath => Path.Combine(Directory, "config.json");

    public static AutoFillConfig Load(out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(FilePath))
            {
                AutoFillConfig? cfg = JsonSerializer.Deserialize<AutoFillConfig>(File.ReadAllText(FilePath), Options);
                if (cfg != null)
                {
                    cfg.Normalize();
                    return cfg;
                }
                error = "配置为空";
            }
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        AutoFillConfig def = new AutoFillConfig();
        def.Save();
        return def;
    }

    public void Save()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch
        {
            // 配置保存失败不影响填充。
        }
    }

    private void Normalize()
    {
        if (SkipRiteIds == null) SkipRiteIds = Array.Empty<int>();
        if (ExcludeTags == null) ExcludeTags = Array.Empty<string>();
        if (JewelryInspirationThreshold < 0) JewelryInspirationThreshold = 10;
        if (PoemInspirationThreshold < 0) PoemInspirationThreshold = 10;
    }
}
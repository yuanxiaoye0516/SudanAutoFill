# UI 控制窗口套件（WindowKit）

给《苏丹的游戏》独立版自动填充模组用的「原生风格控制窗口」精简实现。
从「苏丹的密语」的 `UiKit.cs` / `UiTheme.cs` 反编译代码里只抽出做窗口必需的部分重写，
不再全量移植（旧半成品已停用，见文末「文件状态」）。

- **状态**：`powershell -File <repo-dir>\variants\standalone\build.ps1` 编译通过（0 error）。
- **未实机验证**：任务要求不启动游戏，本文档末尾列出所有「只能进游戏确认」的点。

---

## 1. 文件

| 文件 | 作用 |
|---|---|
| `UI/WindowKit.cs` | 唯一交付文件：`ControlRow` + `WindowKit`（画布/窗口/列表/开关/整数行/字体与圆角贴图采集） |
| `UI/README.md` | 本文件 |

旧的半成品已由 Lead 改名停用，不参与编译，原样保留在 `UI/_wip/`：
`UiKit.cs.bak`、`UiTheme.cs.bak`、`GameContextShim.cs.bak`。
临时占桩 `UI/WindowKitStub.cs` 已删除（避免 `WindowKit` 类型重复）。

---

## 2. API

```csharp
namespace SudanAutoFill.UI;

internal sealed class ControlRow
{
    public string Key = "";       // 配置键名，仅用于日志/调试
    public string Label = "";     // 显示文字（中文）
    public string Hint = "";      // 可选说明（灰色小字，显示在 Label 下方），可为空
    public Func<bool> Get = () => false;
    public Action<bool> Set = _ => { };

    // 整数调节行（可选）：IsInt = true 时渲染成「文字 + [- 数值 +]」
    public bool IsInt;
    public Func<int>? GetInt;
    public Action<int>? SetInt;
    public int Min;
    public int Max;
}

internal static class WindowKit
{
    internal static bool IsOpen { get; }                                  // 窗口是否打开
    internal static void Open(string title, IReadOnlyList<ControlRow> rows); // 打开/刷新（重复调用会重建）
    internal static void Close();                                          // 关闭
    internal static void Tick();                                           // 每帧调用：Esc、分辨率、状态刷新、滚动条
}
```

### 行为约定

- **布尔行**：每行 `Label`（+ 可选 `Hint`）+ 右侧圆角开关。点击整行调用 `Set(!Get())`，随后这一行**立即**重画；
  另外 `Tick()` 每帧读一次 `Get()`（带缓存，只有值变了才重绘），外部改配置也能同步显示。
- **整数行**：`IsInt = true` 时右侧渲染 `[-] 数值 [+]` 三个可点区域，点一下调用 `SetInt(值 ± 1)`（夹在 `[Min, Max]` 内），
  到边界时对应按钮变灰不可点。`Max <= Min` 时视为不可调。
- **回调保护**：`Get/Set/GetInt/SetInt` 抛异常会被 `try/catch` 包住，每个 `Key` 只打一条 warning，不会刷屏、不会炸 UI。
- **空列表**：显示「（没有可显示的配置项）」，不会报错。
- 纯 UI：只调回调和读配置对象，**不写存档、不改游戏状态**（`cfg.Save()` 由调用方在 Set 里自己决定，见 ControlRows）。

---

## 3. 当前接线（Lead 侧，已确认能编译）

```csharp
// ControlPage.cs
internal static bool Visible => WindowKit.IsOpen;

internal static void Toggle()
{
    if (WindowKit.IsOpen) Close();
    else Open();
}

internal static void Open()
{
    WindowKit.Open("仪式自动填充 · 控制页", ControlRows.Build(SudanAutoFillMod.Cfg, () => { }));
}

internal static void Close() => WindowKit.Close();
internal static void Tick() => WindowKit.Tick();   // 由 SudanAutoFillMod.OnUpdate 每帧调用
```

`ControlRows.Build` 里每项就是 `new ControlRow { Key, Label, Hint, Get, Set }`，
整数行再加 `IsInt/GetInt/SetInt/Min/Max`（例：热娜/哈桑灵感阈值 0–99，默认 10）。

---

## 4. 实现要点

1. **独立画布（置顶、不暂停游戏）**
   `new GameObject` + `Canvas`（`RenderMode.ScreenSpaceOverlay`，`sortingOrder = 32000`）+ `CanvasScaler`
   （参考分辨率 1920×1080、`matchWidthOrHeight = 0.5`）+ `GraphicRaycaster`，并 `DontDestroyOnLoad`。
   不暂停游戏、不改游戏输入；点击靠游戏已有的 `EventSystem` 走标准 UGUI 事件。

2. **原生观感**
   - 两层 Image：金色描边（`Gold = (0.80, 0.66, 0.38)`）+ 半透明深色底（`(0.10, 0.08, 0.06, 0.96)`）；
     行底是淡淡的金色半透明，按钮/开关也是金色系 —— 配色取自密语 `UiTheme`。
   - 圆角贴图**运行时生成**：`Texture2D` + 逐像素圆角 alpha + `Sprite.Create`（9-slice border），
     不依赖游戏贴图素材；生成失败会自动退化成直角（仍有描边），日志会提示。
   - 标题金色 38px、正文米色 30px、Hint 灰米色 22px。

3. **字体采集（保证中文）**
   打开窗口时用 `Resources.FindObjectsOfTypeAll<TextMeshProUGUI>()`（兜底再找 `TMP_Text`）遍历场景里已加载的
   TMP 文本，优先挑 `HasCharacter()` 能过「中开关关闭自动填充设置」这些字的 `TMP_FontAsset`；
   找不到就退回 `TMP_Settings.defaultFontAsset`。字体只抓一次并缓存；若对象被销毁，下次 `Open` 会重新抓。
   日志会打印用了哪个字体、是否含中文。

4. **布局与尺寸**
   - 窗口锚在屏幕**右侧、垂直居中**（右边距 40），宽度最多 900，高度按行数自适应，
     上限 `屏幕高度 - 80`（1920×1080 下最高 1000），超出就滚动 —— 1080p 下能完整看全。
   - 行高：布尔 66 / 布尔+Hint 96 / 整数 70 / 整数+Hint 100，行距 8；Hint 在 Label 下方一行。
   - 内容多时用 `ScrollRect` + `RectMask2D`（`viewport` 即列表自身矩形，`content` 顶部对齐、固定总高），
     `MovementType.Clamped`，滚轮和拖拽都可滚动；右侧自绘一条细指示条（不是 `Scrollbar` 组件）。
   - 屏幕分辨率变化时 `Tick()` 下一帧自动按新尺寸重建。

5. **每帧刷新**
   `Tick()` 顺序：窗口被外部销毁 → 复位；Esc → 关；分辨率变化 → 重建；`RefreshAll()`（读缓存比对后只改变化的行）；
   `UpdateScrollIndicator()`。开销很小（27 行左右，每帧几次属性读）。

6. **关闭方式**
   右上角「关闭」按钮（金色调小按钮）和 **Esc** 都会调用 `Close()`；`Close()` 用 `Object.Destroy` 销毁窗口根节点、
   清空监听引用，画布保留给下次复用。

---

## 5. 已知限制 / 未实机验证（进游戏要确认的点）

> 按任务要求没有启动游戏，以下均为静态实现判断，需要在游戏里点一遍确认：

1. **UI 点击与滚动**：依赖游戏 `EventSystem` 正常工作。若游戏在某个界面禁用了 EventSystem/输入模块，
   窗口会显示但点不动（日志会在没有 EventSystem 时警告一次）。
2. **Esc**：`Keyboard.current.escapeKey.wasPressedThisFrame`（新 Input System）。按下时窗口会关，
   但**游戏自己的 ESC 菜单可能同时打开**——没有改游戏输入，无法单独拦截。如果体验上冲突，
   可以改成只认 F6 或加一个「关闭」键位参数。
3. **字体**：抓字体依赖场景里已有 TMP 文本；若在游戏还没加载出任何 TMP 文本时打开（极早期），
   会退回 TMP 默认字体，中文可能显示为方框 —— 关掉重开（F6）会重新采集。日志会打印字体名。
4. **圆角贴图**：运行时 `Texture2D.SetPixel`/`Sprite.Create`，逻辑上稳定（失败有 try/catch 兜底成直角），
   但未在 IL2CPP 运行时实跑验证；若失败只影响圆角，不影响功能。
5. **非模态**：窗口只挡住自己矩形范围，**窗口外的游戏画面仍可点击**（有意为之：不暂停、不拦输入）。
   如果希望打开控制页时禁止操作游戏，需要另加全屏半透明 backdrop（不建议顺手加，会挡游戏）。
6. **窗口化/改分辨率**：监听 `Screen.width/height` 自动重建，但 DPI 缩放、`CanvasScaler` 在非 16:9 下的
   实际坐标换算只做了数学对齐，未实机核对。
7. **字体/贴图生命周期**：`DontDestroyOnLoad` 画布跨场景保留；若游戏切换场景后销毁了字体资源，
   窗口文字可能失效，重新按 F6 打开会重新采集（窗口文字资源未跨场景强引用）。
8. **多语言**：游戏切换语言不会自动刷新窗口文字（文字来自 `ControlRows` 传入的固定中文）。
9. **排序**：`sortingOrder = 32000` 理论上压过游戏 UI；若别的 mod 用了更高 sortingOrder 可能盖住本窗口。
10. **列表很长时**：27 行（当前 ControlRows 的量）在 1080p 下会滚动；滚动条只是位置指示，不可拖动。

---

## 6. 如何回归验证

```powershell
powershell -File <repo-dir>\variants\standalone\build.ps1
```

进游戏后：主界面按 **F6** → 右侧应出现「仪式自动填充 · 控制页」窗口；
点开关应立即变色并保存（`config.json` 对应项变化）；整数行点 `+/-` 数值变化且到边界变灰；
滚轮/拖拽可滚动列表；右上「关闭」和 **Esc** 可关窗；再按 F6 能重新打开。

如果窗口打开但画面没反应，看 MelonLoader 日志里 `[界面]` 开头的行（创建画布、字体、失败原因都会打出来）。

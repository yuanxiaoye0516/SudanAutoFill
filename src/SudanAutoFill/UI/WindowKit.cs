using System;
using System.Collections.Generic;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SudanAutoFill.UI;

/// <summary>
/// 控制窗口里的一行。
/// 默认是「文字 + 开关」的布尔行；把 <see cref="IsInt"/> 设为 true 后变成整数调节行
/// （文字 + 「- 数值 +」），使用 <see cref="GetInt"/>/<see cref="SetInt"/>/<see cref="Min"/>/<see cref="Max"/>。
/// </summary>
internal sealed class ControlRow
{
    /// <summary>配置键名，只用于日志/调试。</summary>
    public string Key = "";

    /// <summary>显示文字（中文）。</summary>
    public string Label = "";

    /// <summary>可选说明（灰色小字，显示在 Label 下方）。可为空。</summary>
    public string Hint = "";

    /// <summary>布尔行的读取器。</summary>
    public Func<bool> Get = () => false;

    /// <summary>布尔行的写入器；点击开关时调用。</summary>
    public Action<bool> Set = _ => { };

    // ---------------- 整数调节行（可选） ----------------

    /// <summary>true 时这一行是整数调节行。</summary>
    public bool IsInt;

    /// <summary>整数行的读取器（IsInt=true 时必须有）。</summary>
    public Func<int>? GetInt;

    /// <summary>整数行的写入器（IsInt=true 时必须有）。</summary>
    public Action<int>? SetInt;

    /// <summary>整数行下限（含）。</summary>
    public int Min;

    /// <summary>整数行上限（含）；若 &lt;= Min 则视为只有一个值、不可调。</summary>
    public int Max;
}

/// <summary>
/// 「原生观感」控制窗口套件（精简版，从「苏丹的密语」UiKit/UiTheme 移植并重写）。
///
/// 用法：
///   每帧调用 <see cref="Tick"/>（一般由 ControlPage.Tick 调）；
///   打开时调用 <see cref="Open"/> 传标题和若干 <see cref="ControlRow"/>；
///   关闭键（右上角「关闭」/Esc）会调用 <see cref="Close"/>。
///
/// 设计要点：
///  - 新建一个 ScreenSpaceOverlay 的 Canvas（sortingOrder 很高）并且 DontDestroyOnLoad，不暂停游戏、不改游戏输入；
///  - 窗口用两层 Image 做「金色描边 + 半透明深色底」，圆角贴图在运行时用 Texture2D 生成（失败则退化成直角）；
///  - 列表是标准 ScrollRect + RectMask2D，滚轮/拖拽都能滚，右侧有一条自绘的细滚动条；
///  - 字体从场景里已加载的 TMP 文本上抓一个含中文的 TMP_FontAsset（抓不到就用 TMP_Settings 默认字体）；
///  - 纯 UI：只调用 Get/Set 回调，不写存档、不改游戏状态。
/// </summary>
internal static class WindowKit
{
    // ---------------- 常量 ----------------

    private const string LogPrefix = "[界面] ";
    private const string CanvasName = "SudanAutoFill_WindowKit";
    private const string WindowName = "SudanAutoFill_ControlWindow";

    /// <summary>画布排序值：压过游戏自带 UI。</summary>
    private const int CanvasSortingOrder = 32000;

    /// <summary>CanvasScaler 参考分辨率（与「苏丹的密语」一致，1920×1080 下 1:1）。</summary>
    private const float RefWidth = 1920f;
    private const float RefHeight = 1080f;

    private const float MaxWindowWidth = 900f;
    private const float RightMargin = 40f;
    private const float BorderWidth = 3f;
    private const float PadX = 24f;
    private const float PadTop = 96f;
    private const float PadBottom = 24f;
    private const float RowSpacing = 8f;

    private const float RowHeightBool = 66f;
    private const float RowHeightBoolHint = 96f;
    private const float RowHeightInt = 70f;
    private const float RowHeightIntHint = 100f;

    private const float LabelFontSize = 30f;
    private const float HintFontSize = 22f;
    private const float TitleFontSize = 38f;
    private const float SmallFontSize = 30f;

    // ---------------- 配色（取自「苏丹的密语」UiTheme，金色/米色） ----------------

    private static readonly Color Gold = new Color(0.80f, 0.66f, 0.38f, 1.00f);
    private static readonly Color Cream = new Color(0.91f, 0.86f, 0.75f, 1.00f);
    private static readonly Color Muted = new Color(0.91f, 0.86f, 0.75f, 0.55f);
    private static readonly Color PanelTint = new Color(0.10f, 0.08f, 0.06f, 0.96f);
    private static readonly Color ListTint = new Color(0.00f, 0.00f, 0.00f, 0.22f);
    private static readonly Color RowTint = new Color(0.80f, 0.66f, 0.38f, 0.07f);
    private static readonly Color RowHover = new Color(0.80f, 0.66f, 0.38f, 0.15f);
    private static readonly Color ButtonTint = new Color(0.80f, 0.66f, 0.38f, 0.18f);
    private static readonly Color DividerTint = new Color(0.80f, 0.66f, 0.38f, 0.35f);
    private static readonly Color TrackOn = new Color(0.80f, 0.66f, 0.38f, 0.95f);
    private static readonly Color TrackOff = new Color(0.38f, 0.34f, 0.28f, 0.90f);
    private static readonly Color KnobTint = new Color(0.91f, 0.86f, 0.75f, 1.00f);
    private static readonly Color KnobDim = new Color(0.91f, 0.86f, 0.75f, 0.72f);
    private static readonly Color ScrollTint = new Color(0.80f, 0.66f, 0.38f, 0.55f);
    private static readonly Color ScrollTrackTint = new Color(1.00f, 1.00f, 1.00f, 0.06f);

    // ---------------- 运行时状态 ----------------

    private static GameObject? _canvasGo;
    private static Transform? _canvasTf;

    private static GameObject? _windowGo;
    private static ScrollRect? _scroll;
    private static RectTransform? _contentRt;
    private static Image? _scrollTrack;
    private static Image? _scrollHandle;

    private static float _contentHeight;
    private static float _viewportHeight;

    private static Sprite? _rectSprite;
    private static Sprite? _circleSprite;
    private static bool _spritesTried;

    private static TMP_FontAsset? _font;
    private static bool _fontLogged;

    private static int _lastScreenW = -1;
    private static int _lastScreenH = -1;

    private static bool _warnedEventSystem;
    private static bool _warnedEscape;
    private static readonly HashSet<string> WarnedKeys = new HashSet<string>();

    private static readonly List<ControlRow> Rows = new List<ControlRow>();
    private static readonly List<RowView> Views = new List<RowView>();
    private static readonly List<UnityAction> Actions = new List<UnityAction>();

    private static string _title = "";

    // ---------------- 公开 API ----------------

    /// <summary>窗口当前是否打开。</summary>
    internal static bool IsOpen { get; private set; }

    /// <summary>
    /// 打开/刷新窗口。<paramref name="rows"/> 会渲染成可滚动列表，每行是「文字 + 开关」（或整数调节）。
    /// 重复调用会按新内容重建窗口。
    /// </summary>
    internal static void Open(string title, IReadOnlyList<ControlRow> rows)
    {
        try
        {
            _title = title ?? "";
            Rows.Clear();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    ControlRow? row = rows[i];
                    if (row != null) Rows.Add(row);
                }
            }

            EnsureFont();
            EnsureCanvas();
            if (_windowGo != null)
            {
                // 重要：窗口只建一次，之后只做显隐切换。
                // 反复 Destroy 会在 TMP_UpdateManager 里留下悬空引用，导致游戏仪式面板/结算时空引用崩溃（卡死）。
                try { _windowGo.SetActive(true); } catch { }
                IsOpen = true;
                RefreshAll(false);
                UpdateScrollIndicator();
                MelonLogger.Msg(LogPrefix + "控制窗口已打开：「" + _title + "」，共 " + Rows.Count + " 项。");
                return;
            }
            IsOpen = true;
            Rebuild();
            if (!IsOpen) return; // Rebuild 失败时已经 Close 过
            MelonLogger.Msg(LogPrefix + "控制窗口已打开：「" + _title + "」，共 " + Rows.Count + " 项。");
        }
        catch (Exception e)
        {
            MelonLogger.Error(LogPrefix + "打开控制窗口失败：" + e);
            Close();
        }
    }

    /// <summary>关闭窗口（右上角「关闭」按钮和 Esc 都会走这里）。</summary>
    internal static void Close()
    {
        bool wasOpen = IsOpen;
        IsOpen = false;
        // 只隐藏、不销毁：避免 TMP 更新列表出现悬空对象（会导致游戏仪式面板/结算崩溃卡死）。
        if (_windowGo != null)
        {
            try { _windowGo.SetActive(false); } catch { }
        }
        Rows.Clear();
        if (wasOpen) MelonLogger.Msg(LogPrefix + "控制窗口已关闭。");
    }

    /// <summary>每帧调用：处理 Esc、分辨率变化、开关状态刷新和滚动条。</summary>
    internal static void Tick()
    {
        if (!IsOpen) return;

        // 窗口对象被外部销毁（切场景等）时回到关闭状态。
        if (_windowGo == null)
        {
            ResetState();
            return;
        }

        if (HandleEscape())
        {
            Close();
            return;
        }

        // 分辨率变化时只刷新状态（CanvasScaler 会自适应；不再销毁重建 TMP 对象）。
        if (Screen.width != _lastScreenW || Screen.height != _lastScreenH)
        {
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
            RefreshAll(false);
            UpdateScrollIndicator();
            return;
        }

        RefreshAll(false);
        UpdateScrollIndicator();
    }

    // ---------------- 画布 / 窗口构建 ----------------

    private static void EnsureCanvas()
    {
        if (_canvasGo != null) return;

        GameObject go = new GameObject(CanvasName);
        UnityEngine.Object.DontDestroyOnLoad(go);

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
        scaler.matchWidthOrHeight = 0.5f;
        scaler.referencePixelsPerUnit = 100f;

        go.AddComponent<GraphicRaycaster>();

        _canvasGo = go;
        _canvasTf = go.transform;
        MelonLogger.Msg(LogPrefix + "已创建控制窗口画布（sortingOrder=" + CanvasSortingOrder + "）。");
    }

    private static void Rebuild()
    {
        if (_windowGo != null)
        {
            try { _windowGo.SetActive(true); } catch { }
            RefreshAll(false);
            return;
        }
        if (_canvasTf == null) return;
        try
        {
            BuildWindow();
        }
        catch (Exception e)
        {
            MelonLogger.Error(LogPrefix + "构建控制窗口失败：" + e);
            Close();
        }
    }

    private static void DestroyWindow()
    {
        Views.Clear();
        Actions.Clear();
        _scroll = null;
        _contentRt = null;
        _scrollTrack = null;
        _scrollHandle = null;

        if (_windowGo != null)
        {
            // 不再使用 Object.Destroy（TMP 悬空引用会弄崩游戏）；这里只解除引用。
            try { _windowGo.SetActive(false); } catch { }
            _windowGo = null;
        }
    }

    private static void ResetState()
    {
        IsOpen = false;
        DestroyWindow();
        Rows.Clear();
    }

    private static void BuildWindow()
    {
        EnsureSprites();
        Vector2 canvasSize = CanvasSize();
        float maxWidth = Mathf.Max(360f, canvasSize.x - 2f * RightMargin);
        float maxHeight = Mathf.Max(240f, canvasSize.y - 80f);
        float windowWidth = Mathf.Min(MaxWindowWidth, maxWidth);

        float contentHeight = 16f;
        for (int i = 0; i < Rows.Count; i++)
        {
            contentHeight += RowHeight(Rows[i]);
            if (i < Rows.Count - 1) contentHeight += RowSpacing;
        }
        if (Rows.Count == 0) contentHeight = 88f;

        float windowHeight = Mathf.Min(maxHeight, PadTop + PadBottom + contentHeight);
        windowHeight = Mathf.Max(windowHeight, 220f);

        _contentHeight = contentHeight;
        _viewportHeight = Mathf.Max(60f, windowHeight - PadTop - PadBottom);
        _lastScreenW = Screen.width;
        _lastScreenH = Screen.height;

        RectTransform window = NewRect(WindowName, _canvasTf!);
        window.anchorMin = new Vector2(1f, 0.5f);
        window.anchorMax = new Vector2(1f, 0.5f);
        window.pivot = new Vector2(1f, 0.5f);
        window.anchoredPosition = new Vector2(-RightMargin, 0f);
        window.sizeDelta = new Vector2(windowWidth, windowHeight);
        _windowGo = window.gameObject;

        // 第 1 层：金色描边。
        Image border = NewImage("Border", window, Gold, _rectSprite, true);
        Stretch(border.rectTransform, 0f, 0f, 0f, 0f);
        border.raycastTarget = true;

        // 第 2 层：半透明深色底（挡住窗口下面的游戏点击）。
        Image panel = NewImage("Panel", window, PanelTint, _rectSprite, true);
        Stretch(panel.rectTransform, BorderWidth, BorderWidth, BorderWidth, BorderWidth);
        panel.raycastTarget = true;

        // 标题。
        TextMeshProUGUI title = NewText("Title", window, _title, TitleFontSize, Gold, TextAlignmentOptions.MidlineLeft);
        Stretch(title.rectTransform, 26f, windowHeight - 78f, 250f, 14f);

        // 右上角「关闭」按钮。
        BuildCloseButton(window);

        // 标题下的分隔线。
        Image divider = NewImage("Divider", window, DividerTint, null, false);
        RectTransform dividerRt = divider.rectTransform;
        dividerRt.anchorMin = new Vector2(0f, 1f);
        dividerRt.anchorMax = new Vector2(1f, 1f);
        dividerRt.pivot = new Vector2(0.5f, 1f);
        dividerRt.anchoredPosition = new Vector2(0f, -84f);
        dividerRt.sizeDelta = new Vector2(-2f * PadX, 2f);

        // 可滚动列表。
        RectTransform viewport = NewRect("ScrollView", window);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.pivot = new Vector2(0.5f, 0.5f);
        viewport.offsetMin = new Vector2(PadX, PadBottom);
        viewport.offsetMax = new Vector2(-PadX, -PadTop);

        Image listBackground = NewImage("ListBackground", viewport, ListTint, _rectSprite, true);
        Stretch(listBackground.rectTransform, 0f, 0f, 0f, 0f);
        listBackground.raycastTarget = true;

        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = NewRect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, _contentHeight);
        _contentRt = content;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;
        scroll.scrollSensitivity = 32f;
        _scroll = scroll;

        // 列表内容。
        if (Rows.Count == 0)
        {
            TextMeshProUGUI empty = NewText("Empty", content, "（没有可显示的配置项）", LabelFontSize, Muted, TextAlignmentOptions.Center);
            RectTransform emptyRt = empty.rectTransform;
            emptyRt.anchorMin = new Vector2(0f, 1f);
            emptyRt.anchorMax = new Vector2(1f, 1f);
            emptyRt.pivot = new Vector2(0.5f, 1f);
            emptyRt.anchoredPosition = new Vector2(0f, -20f);
            emptyRt.sizeDelta = new Vector2(0f, 52f);
        }
        else
        {
            float y = -8f;
            for (int i = 0; i < Rows.Count; i++)
            {
                ControlRow row = Rows[i];
                float height = RowHeight(row);
                RowView view = BuildRow(row, content, y, height);
                Views.Add(view);
                y -= height + RowSpacing;
            }
        }

        BuildScrollIndicator(viewport);
        RefreshAll(true);
        WarnIfNoEventSystem();
    }

    private static void BuildCloseButton(RectTransform window)
    {
        RectTransform closeRt = NewRect("CloseButton", window);
        closeRt.anchorMin = new Vector2(1f, 1f);
        closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(1f, 1f);
        closeRt.anchoredPosition = new Vector2(-20f, -18f);
        closeRt.sizeDelta = new Vector2(118f, 52f);

        Image background = closeRt.gameObject.AddComponent<Image>();
        background.color = ButtonTint;
        background.raycastTarget = true;
        SetRounded(background, _rectSprite);

        Button button = closeRt.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        StyleButton(button);
        UnityAction action = new Action(Close);
        Actions.Add(action);
        button.onClick.AddListener(action);

        TextMeshProUGUI label = NewText("Label", closeRt, "关闭", 28f, Gold, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 0f, 0f, 0f, 0f);
    }

    private static RowView BuildRow(ControlRow row, RectTransform parent, float top, float height)
    {
        RectTransform rowRt = NewRect("Row_" + (row.Key.Length > 0 ? row.Key : row.Label), parent);
        rowRt.anchorMin = new Vector2(0f, 1f);
        rowRt.anchorMax = new Vector2(1f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.anchoredPosition = new Vector2(0f, top);
        rowRt.sizeDelta = new Vector2(-8f, height);

        Image background = rowRt.gameObject.AddComponent<Image>();
        background.color = RowTint;
        background.raycastTarget = true;
        SetRounded(background, _rectSprite);

        RowView view = new RowView(row);
        bool hasHint = !string.IsNullOrEmpty(row.Hint);
        float labelRight = row.IsInt ? 200f : 126f;

        if (hasHint)
        {
            CreateRowText("Label", rowRt, row.Label, LabelFontSize, Cream, 18f, 32f, labelRight, 8f);
            CreateRowText("Hint", rowRt, row.Hint, HintFontSize, Muted, 18f, 6f, labelRight, 64f);
        }
        else
        {
            CreateRowText("Label", rowRt, row.Label, LabelFontSize, Cream, 18f, 0f, labelRight, 0f);
        }

        if (row.IsInt)
        {
            BuildIntControls(view, rowRt);
        }
        else
        {
            BuildBoolSwitch(view, rowRt);

            Button button = rowRt.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            StyleButton(button);
            UnityAction action = new Action(() => OnBoolClicked(view));
            Actions.Add(action);
            button.onClick.AddListener(action);
        }

        return view;
    }

    private static void BuildBoolSwitch(RowView view, RectTransform rowRt)
    {
        Image track = NewImage("Switch", rowRt, TrackOff, _circleSprite, false);
        RectTransform trackRt = track.rectTransform;
        trackRt.anchorMin = new Vector2(1f, 0.5f);
        trackRt.anchorMax = new Vector2(1f, 0.5f);
        trackRt.pivot = new Vector2(1f, 0.5f);
        trackRt.anchoredPosition = new Vector2(-20f, 0f);
        trackRt.sizeDelta = new Vector2(76f, 38f);

        Image knob = NewImage("Knob", trackRt, KnobTint, _circleSprite, false);
        RectTransform knobRt = knob.rectTransform;
        knobRt.anchorMin = new Vector2(0.5f, 0.5f);
        knobRt.anchorMax = new Vector2(0.5f, 0.5f);
        knobRt.pivot = new Vector2(0.5f, 0.5f);
        knobRt.anchoredPosition = new Vector2(-16f, 0f);
        knobRt.sizeDelta = new Vector2(30f, 30f);

        view.Track = track;
        view.Knob = knob;
    }

    private static void BuildIntControls(RowView view, RectTransform rowRt)
    {
        view.Plus = CreateIntButton(view, rowRt, "Plus", "+", new Vector2(-20f, 0f), 1);

        TextMeshProUGUI value = NewText("Value", rowRt, "0", SmallFontSize, Gold, TextAlignmentOptions.Center);
        RectTransform valueRt = value.rectTransform;
        valueRt.anchorMin = new Vector2(1f, 0.5f);
        valueRt.anchorMax = new Vector2(1f, 0.5f);
        valueRt.pivot = new Vector2(1f, 0.5f);
        valueRt.anchoredPosition = new Vector2(-74f, 0f);
        valueRt.sizeDelta = new Vector2(58f, 46f);
        view.Value = value;

        view.Minus = CreateIntButton(view, rowRt, "Minus", "-", new Vector2(-140f, 0f), -1);
    }

    private static Button CreateIntButton(RowView view, RectTransform rowRt, string name, string label, Vector2 position, int delta)
    {
        RectTransform buttonRt = NewRect(name, rowRt);
        buttonRt.anchorMin = new Vector2(1f, 0.5f);
        buttonRt.anchorMax = new Vector2(1f, 0.5f);
        buttonRt.pivot = new Vector2(1f, 0.5f);
        buttonRt.anchoredPosition = position;
        buttonRt.sizeDelta = new Vector2(46f, 46f);

        Image background = buttonRt.gameObject.AddComponent<Image>();
        background.color = ButtonTint;
        background.raycastTarget = true;
        SetRounded(background, _rectSprite);

        Button button = buttonRt.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        StyleButton(button);
        UnityAction action = new Action(() => OnIntStep(view, delta));
        Actions.Add(action);
        button.onClick.AddListener(action);

        TextMeshProUGUI text = NewText("Label", buttonRt, label, SmallFontSize, Gold, TextAlignmentOptions.Center);
        Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
        return button;
    }

    private static void BuildScrollIndicator(RectTransform viewport)
    {
        Image track = NewImage("ScrollTrack", viewport, ScrollTrackTint, null, false);
        RectTransform trackRt = track.rectTransform;
        trackRt.anchorMin = new Vector2(1f, 0f);
        trackRt.anchorMax = new Vector2(1f, 1f);
        trackRt.pivot = new Vector2(1f, 0.5f);
        trackRt.anchoredPosition = new Vector2(-3f, 0f);
        trackRt.sizeDelta = new Vector2(6f, 0f);
        _scrollTrack = track;

        Image handle = NewImage("ScrollHandle", viewport, ScrollTint, null, false);
        RectTransform handleRt = handle.rectTransform;
        handleRt.anchorMin = new Vector2(1f, 1f);
        handleRt.anchorMax = new Vector2(1f, 1f);
        handleRt.pivot = new Vector2(1f, 1f);
        handleRt.anchoredPosition = new Vector2(-3f, -2f);
        handleRt.sizeDelta = new Vector2(6f, 60f);
        _scrollHandle = handle;
    }

    // ---------------- 每帧刷新 ----------------

    private static void RefreshAll(bool force)
    {
        for (int i = 0; i < Views.Count; i++)
        {
            RefreshRow(Views[i], force);
        }
    }

    private static void RefreshRow(RowView view, bool force)
    {
        ControlRow row = view.Row;
        if (row.IsInt)
        {
            int value = SafeGetInt(row);
            int min = row.Min;
            int max = row.Max < min ? min : row.Max;
            if (value < min) value = min;
            if (value > max) value = max;
            if (!force && view.LastInt == value) return;
            view.LastInt = value;
            if (view.Value != null) view.Value.text = value.ToString();
            if (view.Minus != null) view.Minus.interactable = value > min;
            if (view.Plus != null) view.Plus.interactable = value < max;
        }
        else
        {
            bool on = SafeGet(row);
            if (!force && view.LastBool == on) return;
            view.LastBool = on;
            ApplySwitch(view, on);
        }
    }

    private static void ApplySwitch(RowView view, bool on)
    {
        if (view.Track != null) view.Track.color = on ? TrackOn : TrackOff;
        if (view.Knob != null)
        {
            view.Knob.color = on ? KnobTint : KnobDim;
            RectTransform knobRt = view.Knob.rectTransform;
            knobRt.anchoredPosition = new Vector2(on ? 16f : -16f, 0f);
        }
    }

    private static void UpdateScrollIndicator()
    {
        if (_scroll == null || _scrollHandle == null) return;
        float viewHeight = _viewportHeight;
        float contentHeight = _contentHeight;
        bool needed = contentHeight > viewHeight + 0.5f;
        if (_scrollHandle.enabled != needed)
        {
            _scrollHandle.enabled = needed;
            if (_scrollTrack != null) _scrollTrack.enabled = needed;
        }
        if (!needed) return;
        float handleHeight = Mathf.Max(32f, viewHeight * (viewHeight / contentHeight));
        float t = Mathf.Clamp01(_scroll.verticalNormalizedPosition);
        float y = -(2f + (viewHeight - 4f - handleHeight) * (1f - t));
        _scrollHandle.rectTransform.sizeDelta = new Vector2(6f, handleHeight);
        _scrollHandle.rectTransform.anchoredPosition = new Vector2(-3f, y);
    }

    // ---------------- 回调 ----------------

    private static void OnBoolClicked(RowView view)
    {
        try
        {
            bool current = SafeGet(view.Row);
            view.Row.Set?.Invoke(!current);
            RefreshRow(view, true);
        }
        catch (Exception e)
        {
            WarnRowCallback(view.Row, e);
        }
    }

    private static void OnIntStep(RowView view, int delta)
    {
        try
        {
            ControlRow row = view.Row;
            int value = SafeGetInt(row) + delta;
            int min = row.Min;
            int max = row.Max < min ? min : row.Max;
            if (value < min) value = min;
            if (value > max) value = max;
            row.SetInt?.Invoke(value);
            RefreshRow(view, true);
        }
        catch (Exception e)
        {
            WarnRowCallback(view.Row, e);
        }
    }

    private static bool SafeGet(ControlRow row)
    {
        try
        {
            return row.Get != null && row.Get();
        }
        catch (Exception e)
        {
            WarnRowCallback(row, e);
            return false;
        }
    }

    private static int SafeGetInt(ControlRow row)
    {
        if (row.GetInt == null) return row.Min;
        try
        {
            return row.GetInt();
        }
        catch (Exception e)
        {
            WarnRowCallback(row, e);
            return row.Min;
        }
    }

    private static void WarnRowCallback(ControlRow row, Exception e)
    {
        string key = row.Key.Length > 0 ? row.Key : row.Label;
        if (!WarnedKeys.Add(key)) return;
        MelonLogger.Warning(LogPrefix + "配置项「" + key + "」回调出错（之后不再提示）：" + e.Message);
    }

    private static bool HandleEscape()
    {
        try
        {
            Keyboard? keyboard = Keyboard.current;
            return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        }
        catch (Exception e)
        {
            if (!_warnedEscape)
            {
                _warnedEscape = true;
                MelonLogger.Warning(LogPrefix + "读取键盘失败，Esc 关窗口不可用：" + e.Message);
            }
            return false;
        }
    }

    // ---------------- 字体 / 贴图 / 几何工具 ----------------

    /// <summary>标题字体通常不含中文；优先选正文字体。</summary>
    private static bool IsBetterFallback(TMP_FontAsset candidate, TMP_FontAsset current)
    {
        return FontScore(candidate) > FontScore(current);
    }

    private static int FontScore(TMP_FontAsset font)
    {
        string name = font != null ? (font.name ?? "") : "";
        if (name.Contains("xiquemuye") || name.Contains("正文")) return 100; // 游戏正文字体，确定含中文
        int score = 0;
        if (name.Contains("xiquemuye") || name.Contains("正文") || name.Contains("Body") || name.Contains("Regular") || name.Contains("Content")) score += 4;
        if (name.Contains("Title")) score -= 2;
        return score;
    }

    private static TMP_FontAsset? EnsureFont()
    {
        if (_font != null) return _font;

        TMP_FontAsset? fallback = null;
        TMP_FontAsset? preferredFallback = null;
        try
        {
            foreach (TextMeshProUGUI text in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
            {
                if (text == null) continue;
                TMP_FontAsset? font = TryGetFont(text);
                if (font == null) continue;
                if (fallback == null) fallback = font;
                if (preferredFallback == null || IsBetterFallback(font, preferredFallback)) preferredFallback = font;
                if (HasChineseGlyphs(font))
                {
                    _font = font;
                    break;
                }
            }

            if (_font == null)
            {
                foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
                {
                    if (text == null) continue;
                    TMP_FontAsset? font = TryGetFont(text);
                    if (font == null) continue;
                    if (fallback == null) fallback = font;
                if (preferredFallback == null || IsBetterFallback(font, preferredFallback)) preferredFallback = font;
                    if (HasChineseGlyphs(font))
                    {
                        _font = font;
                        break;
                    }
                }
            }

            if (_font == null) _font = preferredFallback ?? fallback;
            if (_font == null)
            {
                try { _font = TMP_Settings.defaultFontAsset; }
                catch { }
            }

            if (!_fontLogged)
            {
                _fontLogged = true;
                if (_font != null)
                {
                    MelonLogger.Msg(LogPrefix + "使用字体：" + _font.name + ((HasChineseGlyphs(_font) || FontScore(_font) >= 100) ? "（含中文）" : "（可能不含中文，界面文字可能显示为方框）"));
                }
                else
                {
                    MelonLogger.Warning(LogPrefix + "没有找到可用的 TMP 字体，界面文字可能不显示。");
                }
            }
        }
        catch (Exception e)
        {
            MelonLogger.Warning(LogPrefix + "采集字体失败（界面文字可能不显示）：" + e.Message);
        }

        return _font;
    }

    private static TMP_FontAsset? TryGetFont(TMP_Text text)
    {
        try
        {
            return text.font;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasChineseGlyphs(TMP_FontAsset? font)
    {
        if (font == null) return false;
        try
        {
            const string probes = "中开关关闭自动填充设置";
            for (int i = 0; i < probes.Length; i++)
            {
                if (!font.HasCharacter(probes[i], true, false)) return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureSprites()
    {
        if (_spritesTried) return;
        _spritesTried = true;
        _rectSprite = MakeRoundedSprite(64, 16f, 16);
        _circleSprite = MakeRoundedSprite(64, 32f, 0);
    }

    /// <summary>用 Texture2D 现场画一个白色圆角矩形（Image 上色），避免依赖游戏贴图。</summary>
    private static Sprite? MakeRoundedSprite(int size, float radius, int border)
    {
        try
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float alpha = RoundedRectAlpha(x + 0.5f, y + 0.5f, size, size, radius);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            sprite.name = "SudanAutoFill_Rounded_" + size;
            return sprite;
        }
        catch (Exception e)
        {
            MelonLogger.Warning(LogPrefix + "生成圆角贴图失败，改用直角样式：" + e.Message);
            return null;
        }
    }

    private static float RoundedRectAlpha(float px, float py, float width, float height, float radius)
    {
        float dx = Mathf.Min(px, width - px);
        float dy = Mathf.Min(py, height - py);
        float ox = Mathf.Max(0f, radius - dx);
        float oy = Mathf.Max(0f, radius - dy);
        float distance = Mathf.Sqrt(ox * ox + oy * oy);
        return Mathf.Clamp01(radius - distance + 0.5f);
    }

    private static Vector2 CanvasSize()
    {
        float screenWidth = Mathf.Max(640f, Screen.width);
        float screenHeight = Mathf.Max(360f, Screen.height);
        float logWidth = Mathf.Log(screenWidth / RefWidth, 2f);
        float logHeight = Mathf.Log(screenHeight / RefHeight, 2f);
        float scale = Mathf.Pow(2f, (logWidth + logHeight) * 0.5f);
        if (float.IsNaN(scale) || scale <= 0.01f) scale = 1f;
        return new Vector2(screenWidth / scale, screenHeight / scale);
    }

    private static float RowHeight(ControlRow row)
    {
        bool hasHint = !string.IsNullOrEmpty(row.Hint);
        if (row.IsInt) return hasHint ? RowHeightIntHint : RowHeightInt;
        return hasHint ? RowHeightBoolHint : RowHeightBool;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.layer = 5; // Unity 的 "UI" 层
        RectTransform rect = go.AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image NewImage(string name, Transform parent, Color color, Sprite? sprite, bool sliced)
    {
        RectTransform rect = NewRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        if (sprite != null)
        {
            image.sprite = sprite;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        }
        return image;
    }

    private static TextMeshProUGUI NewText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
    {
        RectTransform rect = NewRect(name, parent);
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) label.font = _font;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.richText = false;
        label.fontStyle = FontStyles.Normal;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    private static TextMeshProUGUI CreateRowText(string name, RectTransform parent, string text, float size, Color color, float left, float bottom, float right, float top)
    {
        TextMeshProUGUI label = NewText(name, parent, text, size, color, TextAlignmentOptions.MidlineLeft);
        Stretch(label.rectTransform, left, bottom, right, top);
        return label;
    }

    private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static void SetRounded(Image image, Sprite? sprite)
    {
        if (sprite == null) return;
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 1f;
    }

    private static void StyleButton(Button button)
    {
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.m_NormalColor = Color.white;
        colors.m_HighlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
        colors.m_PressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
        colors.m_SelectedColor = Color.white;
        colors.m_DisabledColor = new Color(0.55f, 0.55f, 0.55f, 0.45f);
        colors.m_ColorMultiplier = 1f;
        colors.m_FadeDuration = 0.08f;
        button.colors = colors;
    }

    private static void WarnIfNoEventSystem()
    {
        if (_warnedEventSystem) return;
        try
        {
            if (EventSystem.current == null)
            {
                _warnedEventSystem = true;
                MelonLogger.Warning(LogPrefix + "场景里没有 EventSystem，控制窗口可能点不动（游戏主界面正常时一般不会）。");
            }
        }
        catch
        {
            // 忽略。
        }
    }

    /// <summary>一行 UI 的运行时引用（用于每帧刷新状态）。</summary>
    private sealed class RowView
    {
        internal RowView(ControlRow row)
        {
            Row = row;
        }

        internal ControlRow Row { get; }

        internal bool? LastBool;
        internal int? LastInt;
        internal Image? Track;
        internal Image? Knob;
        internal TMP_Text? Value;
        internal Button? Minus;
        internal Button? Plus;
    }
}

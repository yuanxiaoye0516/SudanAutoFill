# 苏丹的游戏 · 全仪式自动填充模组（SudanAutoFill）v0.5.9

给《苏丹的游戏》(Sultan's Game) 做的代码模组：**不打开仪式界面**，自动按卡槽要求（属性/标签/卡牌类型/费用）从手牌挑卡填进仪式，并实现一整套「俺寻思 / 读书 / 特殊仪式偏好」自动化。每项功能都有游戏内开关。

## 版本与位置

| 版本 | 目录 | 状态 |
|---|---|---|
| **版本B 独立版** | `variants\standalone\` | 当前安装在游戏里，v0.5.9 |
| 版本A 密语 fork | `variants\llm-fork\` | 框架可编译、可加载；功能同步方案见 `variants\shared\FEATURES-FOR-FORK.md` |

两个版本**不要同时开自动**；fork 版安装脚本会自动禁用原版工坊密语。

## 功能总览（全部在 F6 控制页可开关）

1. **基础自动填充**：场上所有未开始的仪式，按槽位要求自动挑最合适的卡（属性评分），含费用槽自动支付（金币/消耗品）。
2. **食客排除**：罪犯投奔/舍馆招募的「食客」家族（含暂留的食客、无主）默认不参与仪式。
3. **自动俺寻思（金币/情报）**：每天各一次，用游戏原生随机池开出日常赚钱/情报仪式，随后按属性排人；可选消耗手牌金币/情报。
4. **追随者俺寻思**（总开关默认关，每项独立开关，金币不足不触发）：
   - 3.1 马尔基娜化妆（每次换没画过妆的人；可优先「妆容的研究」，事件选项 0-4 可选）
   - 3.2 拜铃耶刺青（每次换没刺过青的人）
   - 3.3 热娜：灵感达阈值 → 自动珠宝设计（可选阈值也算智慧）
   - 3.4 哈桑：灵感达阈值 → 自动写诗（情报按属性最劣/最好填，且尽量不同属性）
   - 3.5 玛希尔：自动长期研究
   - 3.6 哈比卜：自动「能吃吗？怎么吃？好吃吗？」（按配置 10 金币；自动放食材）
5. **读书自动化**：所有仪式填完后，用手牌剩余的人读书；默认按书的属性挑最合适的人，开关可全部给鲁梅拉。
6. **特殊仪式偏好**：热娜常驻浴池 s1、哈桑常驻治理家业 s2；权力游戏优先贝姬夫人/小留（反对>支持时不硬塞，改按支持加权）。

## 快速使用

1. 启动游戏（Steam 正常启动，MelonLoader 自动加载）。
2. 游戏内按 **F6** 打开控制页（36 项开关 + 阈值）。
3. 热键：`F7` 试运行 / `F8` 立即填充 / `F9` 总开关。
4. 配置：`<游戏目录>\UserData\SudanAutoFill\config.json`；日志：`MelonLoader\Logs\<时间>.log` 搜 `[自动填充]`。

> 详细用户手册：[variants/standalone/USER-README.md](variants/standalone/USER-README.md)  
> 实测指南：[research/features/TEST-GUIDE.md](research/features/TEST-GUIDE.md)  
> 需求状态矩阵：[research/features/REQUIREMENTS-STATUS.md](research/features/REQUIREMENTS-STATUS.md)

## 已验证 / 待验证

- ✅ 已验证：加载、控制页打开（36 项、中文正文字体）、自动读档、自动俺寻思金币/情报的 loot 开仪式链路、无启动异常。
- ⚠️ 待实测：追随者各仪式、读书、费用槽扣款、特殊偏好在真实对局中的表现（测试存档手牌状态特殊，无法自动验证）。
- 实测方法见 TEST-GUIDE；日志发回即可定位。

## 安装 / 卸载

- 安装：`install.ps1`；卸载：`uninstall.ps1`
- 手动：把 `dist\SudanAutoFill\SudanAutoFill.dll` + `sudan-code-mod.json` 放到
  `<游戏目录>\Mods\SudanCodeMods\SudanAutoFill\`，在
  `%USERPROFILE%\AppData\LocalLow\DoubleCross\SultansGame\SAVEDATA\<SteamID>\global.json`
  的 `"mods"` 数组里加 `"sudanautofill.riteautofill"`，重启游戏。

## 实现原理（技术向）

- Unity 2022.3 Il2Cpp + MelonLoader 0.7.3，代码模组由 Sudan Code Mod Manager v0.5.5 加载。
- Harmony 挂点：`GameController.OnBeginRound` / `OnDayEnter`（天亮后延迟填充 + 俺寻思/读书调度）、`GameController.AddRite`（新仪式出现后填充，偏好仪式提前到 20 帧）。
- 匹配核心 `RiteAutoFiller.cs`：遍历 `player.rites` 未开始仪式；空槽用 `RiteNode.Slot.CanPutCard(new ConditionContext(...))` 交给游戏判定；四级优先级（必填+属性要求 → 必填通用 → 可选+属性要求 → 可选通用）；评分 = 槽位提示属性 > 仪式 tag_tips > 九维总和；费用槽自动支付（金币卡复制扣手牌 / 消耗品挑选，扣款失败回滚）。
- 标签读取：运行时 `card.tag` 的 key 是**英文 code**（charm/intelligent/lock_23/inspiration/dressup/tattoo/support/oppose…），统一经 `Api/Res.cs` 映射。
- 俺寻思：`Operations` 执行 `{"loot":6000501/6000502,"counter+7000115/116":1}`；7000115/116 是「在途信号量」，每天幂等用自建 counter 记 `player.round`，异常残留会自动修复。
- 每日读书映射 `BookRites.g.cs`（122 条书→仪式）由基础配置生成；阅读者按书的属性加权挑选（鲁梅拉可绕过门槛）。
- 存档安全：所有调试测试都通过 `tools\save-backup.ps1` 备份→恢复→校验；正常使用不会清理玩家存档。

## 目录

- `variants/standalone/src/SudanAutoFill/` — 源码（Api/、UI/、各功能模块）
- `variants/standalone/build.ps1` — 构建（Roslyn csc，无 SDK 依赖）
- `variants/standalone/dist/SudanAutoFill/` — 构建产物
- `research/features/` — 需求调研、实现状态、实测指南、进度记录
- `research/api/` — 游戏反编译 API 笔记/片段
- `tools/save-backup.ps1` — 存档备份/恢复/校验

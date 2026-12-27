# Spire Codex 卡牌统计（SpireCodexStats）

《杀戮尖塔 2》Mod：在**卡牌奖励**（战斗后 / 问号事件）、**事件选牌 / 升级 / 变换 / 附魔选牌**以及**商店购买卡牌**时，在每张卡牌**右侧**以竖排长条实时显示该卡牌的：

| 评分 | 胜率 | 选取率 | ELO |
| ---- | ---- | ------ | --- |

数据全部来自 [Spire Codex](https://spire-codex.com/zhs/stats/cards)，仅使用 **进阶 10（A10）、标准模式、所有版本** 的数据（不按游戏版本筛选，以保证样本量）；按当前游玩人数（单人 / 2 人 / 3 人 / 4 人）自动切换数据集；升级卡与未升级卡分别匹配各自的统计行。

## 显示场景

- **显示**：卡牌奖励（战斗后 / 问号事件）、事件选牌、升级 / 变换 / 附魔选牌中被选中的牌及其升级 / 变换 / 附魔后的预览牌、商店购买卡牌。
- **不显示**：战斗手牌、牌堆浏览与选牌（抽牌堆 / 弃牌堆 / 消耗堆，例如「坟冢爆射」「清淤」）、删牌选择（商店删牌、事件删牌）、休息处升级界面与升级 / 变换 / 附魔选牌界面里用于浏览牌库的网格卡牌等。

## 显示规则

- 直接展示站点的 `score`（评分）、`winRate`（胜率）、`pickRate`（选取率）、`elo`（ELO）。
- 评分、ELO 四舍五入为整数；胜率、选取率保留 1 位小数并加 `%`。
- 站点数据为 `null`（网页上显示为 `-`）时同样显示 `-`；例如升级卡站点不提供选取率，因此显示 `-`。
- 找不到对应卡牌或数据时，四项均显示 `-`。
- 面板与卡牌处于同一层级（不额外抬高 z-index），因此右键查看卡牌详情（如商店、奖励中的卡牌放大预览）时，面板不会遮挡详情界面。
- 商店中正在打折的卡牌，面板会自动下移到打折标签下方，避免被标签遮挡。

## 鸣谢弹窗

- 启动游戏进入主菜单时会弹出一次「鸣谢 · Spire Codex」，感谢 [Spire Codex](https://spire-codex.com/) 无偿整理并公开统计数据，并建议安装他们的 Mod「Spire Codex - Ultimate Companion & Stats Aggregator」为 Spire Codex 上传对局数据。
- 勾选弹窗里的「以后不再显示」再点击「我知道了」，之后启动不再弹出。
- 该选项保存在 `%APPDATA%\SlayTheSpire2\SpireCodexStats\settings.json`，删除该文件即可重新显示鸣谢。

## 安装

把 `SpireCodexStats` 文件夹（包含 `SpireCodexStats.dll`、`SpireCodexStats.json`、`seed.json`）放到：

```
<Slay the Spire 2 安装目录>\mods\SpireCodexStats\
```

重启游戏即可（无需额外依赖，不需要 BaseLib）。

## 数据抓取与离线缓存

- 抓取地址（4 个分档并行）：`https://spire-codex.com/zhs/stats/cards?bracket=<solo|2p|3p|4p>%3Aa10%3Astandard`
  - `bracket` 里不带版本片段，站点即按“所有版本”聚合（不再按游戏版本筛选，避免样本量过小）。
- 本地缓存：`%APPDATA%\SlayTheSpire2\SpireCodexStats\cards-cache.json`
- 仅启动阶段在后台抓取，**游戏过程中不进行任何网络访问**；若抓取期间检测到对局已开始，会自动取消抓取。
- 每次启动时判断是否需要重新抓取：
  - 缓存里的游戏版本与当前游戏版本不一致 → 自动重抓；
  - 缓存的抓取时间距现在超过 24 小时 → 自动重抓；
  - 否则直接使用本地缓存，本次启动不联网。
- 随 Mod 附带 `seed.json`（2026-12-26 抓取的“所有版本”数据）。当没有缓存或缓存不可用时，先用它显示，后台抓取完成后自动替换并刷新界面。
- 统计范围固定为站点“所有版本”的 A10 / 标准模式数据，不随游戏版本变化；抓取结果仍缓存到 `cards-cache.json`。

## 日志与排查

日志位于 `%APPDATA%\SlayTheSpire2\logs\godot.log`，搜索 `[SpireCodexStats]` 可看到加载来源、是否触发刷新、抓取结果等。

调试：设置环境变量 `SPIRE_CODEX_STATS_SHOW_ALL=1` 后启动游戏，可让所有界面上的卡牌（包括图鉴、牌组查看）都显示统计面板。

## 从源码构建

```
dotnet build SpireCodexStats.csproj -c Release
```

- 目标框架 `net9.0`，引用游戏目录 `data_sts2_windows_x86_64` 下的 `sts2.dll`、`GodotSharp.dll`、`0Harmony.dll`（`Private=false`，不随 Mod 分发）。
- 如游戏不在默认路径，可传 `-p:Sts2Path="<游戏安装目录>"`。

## 说明与限制

- 面板文字固定为简体中文（UTF-8），不做多语言。
- 不修改任何游戏数据或存档（`affects_gameplay: false`）。
- 升级卡（名称以 `+` 结尾的统计行）与未升级卡分开取数。
- 数据以 Spire Codex 站点为准，站点没有的数据不会杜撰。

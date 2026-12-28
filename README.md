# Spire Codex 卡牌统计（SpireCodexStats）

《杀戮尖塔 2》Mod：在**卡牌奖励**（战斗后 / 问号事件）、**事件选牌 / 升级 / 变换 / 附魔选牌**以及**商店购买卡牌**时，在每张卡牌**右侧**以竖排长条实时显示该卡牌的：

| 评分 | 胜率 | 选取率 | ELO |
| ---- | ---- | ------ | --- |

数据全部来自 [Spire Codex](https://spire-codex.com/zhs/stats/cards)，仅使用 **进阶 10（A10）、所有版本** 的数据（不按游戏版本筛选，以保证样本量）；按 **游玩人数（单人 / 2 人 / 3 人 / 4 人）× 模式（标准 / 极速 / 恐惧）× 使用角色（铁甲战士 / 静默猎手 / 储君 / 亡灵契约师 / 故障机器人 / 愚者）** 共 72 份角色切片自动切换（另抓 12 份“全部角色”切片，仅用于升级卡兜底，见下文）：人数、模式与角色都在对局中自动检测，无需手动选择；每张卡的评分只统计「当前角色在拿这张卡」的对局，不会把 A 角色拿 B 角色卡的数据混进来；升级卡与未升级卡分别匹配各自的统计行。

另外，本 Mod 会在每局结束（胜利 / 失败 / 放弃）后，把本地的对局数据实时上传到 Spire Codex，为社区统计出一份力；该上传始终开启、自动去重，详见「对局数据上传」。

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

- 启动游戏进入主菜单时会弹出一次「鸣谢 · Spire Codex」，感谢 [Spire Codex](https://spire-codex.com/) 无偿整理并公开统计数据；提到他们在创意工坊也有 Mod「Spire Codex - Ultimate Companion & Stats Aggregator」，并说明本 Mod 也会在每局结束后自动匿名上传对战数据到 spire-codex.com。
- 勾选弹窗里的「以后不再显示」再点击「我知道了」，之后启动不再弹出。
- 该选项保存在 `%APPDATA%\SlayTheSpire2\SpireCodexStats\settings.json`，删除该文件即可重新显示鸣谢。

## 对局数据上传

- 每局结束（胜利 / 失败 / 放弃）时，游戏会把对局写入 `%APPDATA%\SlayTheSpire2\steam\<SteamID64>\...\saves\history\<开始时间>.run`；本 Mod 监视该目录，**发现新对局后立即上传**到 Spire Codex（`POST https://spire-codex.com/api/runs`，请求体就是 `.run` 文件的原始 JSON，与官方 Mod 的提交方式一致）。
- **始终开启**，不提供关闭开关。游戏启动时会顺带补齐尚未上传过的历史对局；上传失败（断网、限流、服务器错误）会退避重试，不会丢失。
- **不会重复上传**：本地上传记录保存在 `%APPDATA%\SlayTheSpire2\SpireCodexStats\uploaded-runs.json`，以「开始时间:种子」作为对局主键，并记录文件内容 SHA-256 与服务器返回的 `run_hash`。已经在记录里的对局不会再提交；服务器判定为重复（`duplicate: true`）的对局也会记入记录，避免反复尝试。
- 上传时附带 `sts2_version`（当前游戏版本）和 `steam_id`（从存档目录名取得，仅作提示）。本 Mod 不带登录令牌，对局按匿名收录；之后用 Spire Codex 官方 Mod / 网站登录同一账号即可认领这些对局。
- 只上传对局结果数据（`.run` 文件），**不上传对局回放（replay）**：那是 `POST /api/runs/{run_hash}/replay` 接口，需要录制器生成的回放文件，本 Mod 不录制回放。
- 没有楼层记录的对局（未真正开始就结束的）会被跳过，不上传。

## 安装

把 `SpireCodexStats` 文件夹（包含 `SpireCodexStats.dll`、`SpireCodexStats.json`、`seed.json`）放到：

```
<Slay the Spire 2 安装目录>\mods\SpireCodexStats\
```

重启游戏即可（无需额外依赖，不需要 BaseLib）。

## 数据抓取与离线缓存

- 抓取地址（共 84 份 = 72 份角色切片 + 12 份“全部角色”切片，按 8 并发抓取）：
  `https://spire-codex.com/zhs/stats/cards?bracket=<solo|2p|3p|4p>%3Aa10%3A<standard|blitz|dread>&character=<ironclad|silent|defect|necrobinder|regent|fool>`
  - `bracket` 里不带版本片段，站点即按“所有版本”聚合（不再按游戏版本筛选，避免样本量过小）；
  - `character` 取当前对局本机玩家的角色，站点返回该角色视角下的全部卡牌（含跨职业卡牌），因此不会把其他角色拿这张卡的数据混进来；
  - 站点在选定角色后不再提供升级（`+`）行（网页上「显示升级卡牌」勾选项会被隐藏），所以另外抓取 12 份不带 `character` 的“全部角色”切片（4 种人数 × 3 种模式），**仅用于升级卡兜底**：未升级卡只用当前角色的切片，升级卡在角色切片里取不到时才用“全部角色”的 `+` 行，不会把其他角色的未升级卡数据混进来。
- 模式与角色的自动检测：
  - 模式取当前对局的 `RunState.GameMode`：`Blitz` → 极速（`blitz`）、`Dread` → 恐惧（`dread`），其余（标准 / 每日 / 自定义）→ 标准（`standard`）；
  - 角色取当前对局里本机玩家所选角色（`LocalContext`，多人时按本机网络 ID 匹配），对应站点 slug：`ironclad` / `silent` / `defect` / `necrobinder` / `regent` / `fool`；
  - 无法判定角色（例如不在对局中）时四项显示 `-`。
- 本地缓存：`%APPDATA%\SlayTheSpire2\SpireCodexStats\cards-cache.json`
- 启动时在后台抓取；即使期间已进入对局，抓取也会在后台继续跑完（异步、不阻塞游戏、不影响对局），完成后自动写入缓存并刷新面板。
- 每次启动时判断是否需要重新抓取：
  - 缓存结构版本（`schemaVersion`）与当前 Mod 不一致 → 自动重抓（1.4.0 起为 84 份数据的 `schemaVersion: 2`）；
  - 缓存里的游戏版本与当前游戏版本不一致 → 自动重抓；
  - 缓存的抓取时间距现在超过 24 小时 → 自动重抓；
  - 否则直接使用本地缓存，本次启动不联网。
- 随 Mod 附带 `seed.json`（2026-12-28 抓取的 84 份“所有版本”数据：72 份角色切片 + 12 份全角色切片）。当没有缓存或缓存不可用时，先用它显示，后台抓取完成后自动替换并刷新界面。
- 统计范围固定为站点“所有版本”的 A10 数据（4 种人数 × 3 种模式 × 6 名角色，外加 12 份全角色切片用于升级卡），不随游戏版本变化；抓取结果仍缓存到 `cards-cache.json`。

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

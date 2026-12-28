# UI 视觉规范：扁平化中世纪守城军务风

- 对应 Issue：[#5 界面美观度不足：需先共同确定统一视觉风格，再实施 UI 改版](https://github.com/PeanutsLOL/SoftwareEngineeringPracticum/issues/5)
- 方向来源：Issue #5 评论共识——**“扁平化的中世纪守城军务风”**：深森林绿底 + 暖羊皮纸白 + 旧铜金强调色；钱袋、骷髅旗、号角/战旗；按钮做成石牌。
- 状态：2026-12-28 已实现，截图见 [`docs/ui-screenshots/`](ui-screenshots/)。
- 实现入口：[`Assets/Scripts/FlatUiKit.cs`](../Assets/Scripts/FlatUiKit.cs)（唯一主题与组件工厂），界面脚本为 `FlatMainMenu.cs`、`FlatLevelSelect.cs`、`HeroBattleHud.cs`。

---

## 1. 方向定稿

**一句话：保留现有扁平、无衬线、功能区直给的骨架，在材质比喻和纹章符号上换成“守城军务台”。**

| 关键词 | 做法 |
| --- | --- |
| 深森林绿 | 全屏底图从 `#13261D` 到 `#0C1A13` 的暗角渐变；大面板 `#1A3327`，卡片 `#244435`，凹槽 `#10241A` |
| 暖羊皮纸白 | 主要文字和选中卡底色使用偏暖的米白/羊皮纸色，不用纯白 `#FFFFFF` |
| 旧铜金 | 只作描边、分隔、重点数字和 CTA 的强调；大面积一律让给森林绿 |
| 石牌按钮 | 主操作 = 暖色砂岩牌，次操作 = 墨绿石板配铜线铆钉，幽灵操作 = 纯文字 |
| 纹章符号 | 钱袋 = 军饷；骷髅战旗 = 漏怪；号角 = 波次；战旗 = 主视觉/普通难度/图鉴；瞭望塔 = 游戏徽记、设置、胜利 |

原则：

1. **扁平优先**：不引入写实材质、照片纹理、强烈渐变或高光；贴图只做低对比的纸纹/石纹。
2. **符号必须表意**：图标只提示语义，不取代文字；不新增只有图标没有文字的按钮。
3. **可读性优先于装饰**：正文最小 15 px（参考分辨率 1920×1080），锁定/禁用状态也必须能读清；颜色变化同时配合文字标签（如“未解锁”“军饷不足”）。
4. **金色是强调不是底色**：同一视野内主 CTA 一般只有 1 个（开始游戏、确认升级/选择军令、继续等状态例外）。
5. **3D 场景不动**：只改运行时 UGUI，场景、角色和玩法数值不变。

---

## 2. 色彩规范

以下均为 `FlatUi` 中的公开颜色常量，新代码应引用常量而不是再写十六进制。

### 2.1 结构色

| Token | Hex | 用途 |
| --- | --- | --- |
| `Forest` / `Green`（兼容别名） | `#13261D` | 场景相机兜底底色、森林绿基准 |
| `ForestDeep` | `#0C1A13` | 最深底、遮罩上浮层背景 |
| `ForestPanel` | `#1A3327` | 主面板、弹窗、底栏、结果面板 |
| `ForestRaised` | `#244435` | 面板内卡片（英雄/敌人图鉴、技能、军令卡、设置卡） |
| `ForestSlot` | `#10241A` | 凹槽、徽章底、状态条、锁定卡、奖励条 |
| `BronzeLine` | `#886944` | 细边框、分隔线、非重点纹章线 |
| `Gold` | `#D1A35F` | 旧铜金：分隔饰线、标题小字、锁定/强调文本 |
| `GoldBright` | `#ECC888` | 提亮铜金：重点数字、胜利标题、悬停/选中提示 |

### 2.2 文字色

| Token | Hex | 用途 |
| --- | --- | --- |
| `Ink` / `InkSoft` / `InkMuted` | `#F4E8CC` / `#D8C8A6` / `#B9AB8E` | 主文字 / 次级正文 / 辅助说明（三档层级） |
| `DarkInk` / `DarkSoft` | `#1E251C` / `#4A4433` | 羊皮纸/浅色石牌上的主文字、次级文字 |
| `InkDim` | `#817963` | 仅用于极弱化装饰文本，不承载必要信息 |
| 锁定卡专用 | `#B3A78D` / `#968B75` | 未解锁卡的标题 / 说明；比普通文本更灰但可读 |

### 2.3 语义色

| Token | Hex | 语义 |
| --- | --- | --- |
| `Danger` / `DangerSoft` / `DangerDark` | `#E3836D` / `#F1B6A5` / `#7B4035` | 失败、漏怪危险、军饷不足、无尽止步；浅色羊皮纸卡上用 `DangerDark` |
| `Heal` | `#8EC69B` | 治疗/恢复相关（保留给世界表现与后续 UI） |
| `Shield` | `#7FAFD0` | 护盾/眩晕等状态（保留给世界表现） |
| 英雄识别色 | 内容数据里的 `accent` | 仍用于英雄徽章字与标签；与深色卡底/浅色选中卡都保持可辨 |
| 军令识别色 | 内容数据里的 `accent` | 只用于军令卡的顶部分隔饰线和徽章字 |
| `Dim` | `rgba(6, 12, 9, 0.86)` | 弹窗背后的压暗层；各覆盖层可在 0.86–0.90 间微调 |

### 2.4 对比度（按 WCAG 相对亮度计算，基准纯色）

| 前景 / 背景 | 对比度 | 说明 |
| --- | --- | --- |
| `Ink` / `ForestPanel` | 11.16:1 | 面板主文字 |
| `InkSoft` / `ForestPanel` | 8.23:1 | 次级正文 |
| `InkMuted` / `ForestPanel` | 6.0:1 | 辅助文字（新版已由 `#AC9E82` 提亮为 `#B9AB8E`） |
| `InkMuted` / `ForestRaised` | 4.75:1 | 卡片内辅助文字，≥ 4.5:1 |
| `Gold` / `ForestPanel` | 5.89:1 | 金色小标题/饰线 |
| `GoldBright` / `ForestPanel` | 8.52:1 | 重点数字 |
| `DarkInk` / 主石牌底 `#D6C49E` | 9.16:1 | 主按钮文字 |
| `DarkSoft` / 主石牌底 `#D6C49E` | 5.66:1 | 浅色牌上的说明 |
| `Ink` / 次石牌底 `#2C4F3E` | 7.52:1 | 次按钮文字 |
| `Danger` / `ForestPanel` | 5.00:1 | 失败标题/语义提示 |
| `DangerSoft` / `ForestPanel` | 7.74:1 | 深色底上的军饷不足提示 |
| 锁定标题 / `ForestSlot` | 6.85:1 | `#B3A78D` |
| 锁定说明 / `ForestSlot` | 4.85:1 | `#968B75` |

> 石牌贴图带轻微渐变/噪点，实际像素对比会有小幅波动；上表用于约束色值选择，不替代截图目视检查。

---

## 3. 字体与层级

- **字体**：全工程只打包了 `NotoSansSC-Bold`（`Assets/Resources/Fonts/NotoSansSC-Bold.otf`，OFL 见 `Assets/Fonts/FONT-NOTICE.txt`）。本轮不新增字体文件，通过字号、颜色、字距（用空格排中文小标题）建立层级。
- 字重统一为粗体，**不要伪造细体**；主次靠体积和颜色区分，而不是靠多种字重。
- 中文小标题用 `王 城 军 务  ·  守 城 录`、`英 雄 管 理` 这种方式增加字距，只在全大写式短标签/眉题使用，正文不加空格。

| 层级 | 代表字号（1920×1080 参考） | 颜色 | 示例 |
| --- | --- | --- | --- |
| 主标题 | 142 px | `Ink` | 主菜单“中世纪塔防” |
| 屏幕标题 | 82 px | `Ink` | “选择难度” |
| 大弹窗标题 | 64 px | `Ink` / `GoldBright` | 设置、图鉴（`Ink`）；军令（`GoldBright`） |
| 结算标题 | 78 px | `GoldBright` / `Danger` | 胜利 / 失败与无尽 |
| 卡片名 | 58–60 px（难度）；38–40 px（图鉴/军令）；26–27 px（英雄卡） | 随卡片状态 | 难度名、英雄名、军令名 |
| 按钮文字 | 60 px 主 CTA；24–44 px 常规 | 主牌 `DarkInk`，次牌 `Ink` | “开始游戏”“设置”“提前开战” |
| 正文 | 23–26 px | `InkSoft` | 设置说明、技能描述、结算副标题 |
| 标签/辅助 | 15–21 px | `InkSoft` / `InkMuted` / `Gold` | 属性说明、价格、锁定原因、眉题 |
| 状态标签 | 17–24 px | 语义色（见状态表） | “当前选择”“军饷不足 · 差 ¥64” |

其他约束：

- 标题、正文、数字并列时，标题用 `Ink`，解释用 `InkSoft`，强调数字用 `GoldBright`；不要让三者同色同字号。
- 全部使用同一字体；主标题允许 `Overflow` 单行，正文/描述设置 `wrap` 与明确的行高；不要为容纳文案而把正文缩到 15 px 以下。
- 现有验收脚本依赖的文字和对象名（如 `StartButton`、`UpgradeCard`、`Title` 等）保持不动；本次只改样式和布局。

---

## 4. 形状、面板与组件

### 4.1 底图与面板

| 资源 / 类 | 规格 | 用法 |
| --- | --- | --- |
| `ui_backdrop.png` | 960×540 RGB，程序生成的深林绿暗角 + 隐约菱形纹章网格 | 主菜单、难度选择的全屏底图（`FlatUi.CreateBackdrop`），拉伸铺满 |
| `ui_frame_ornate.png` | 96×96 透明中心双线九宫格（border 20），白色可着色 | 主菜单/难度大板、弹窗 Panel、HUD 底栏、英雄管理卡、结算/军令面板；着色 `Gold` 或 `BronzeLine` |
| `ui_frame_line.png` | 96×96 单线九宫格（border 20） | 次级卡片、HUD 药丸、状态槽 |
| `ui_parchment_card.png` | 96×96 圆角羊皮纸九宫格（border 20） | 选中卡背景（难度卡、选中英雄卡） |
| `ui_ornament.png` | 512×40 透明“线—菱形—线”饰条，白色可着色 | 主菜单/难度标题下、Footer 上方、军令卡顶部、结算顶部 |

面板层级从外到内：`Backdrop（Forest→ForestDeep 渐变）` → `ForestPanel + 外框（铜/金）` → `ForestRaised（次一级卡片）` → `ForestSlot（凹槽/徽章/奖励条）` → `Ink` 文字。不要在浅色羊皮纸卡上再叠加浅色文字。

推荐直接用工厂方法，避免每个界面各写一套：

- 平涂圆角：`FlatUi.CreateSurface(parent, name, pos, size, fill, raycast)`
- 带框面板：`FlatUi.CreateFramedSurface(parent, name, pos, size, fill, frameColor?, ornate?, raycast?)`
- 仅加框：`FlatUi.AddFrame(rect, color, ornate)`
- 纹章图标：`FlatUi.CreateIcon(parent, name, iconKey, pos, size, tint?)`
- 饰条：`FlatUi.CreateOrnament(parent, name, pos, width, height, color?)`
- 底图：`FlatUi.CreateBackdrop(root)`

### 4.2 按钮（石牌）

`FlatUi.CreateButton(..., FlatButtonStyle.Primary / Secondary / Ghost, ...)`，样式完全由 `FlatUi.ApplyButtonStyle` 控制。

| 样式 | 贴图 | 文字色 | 使用场景 | 状态 |
| --- | --- | --- | --- | --- |
| **Primary** | `ui_stone_primary.png`（暖砂岩牌，深色描边 + 浅顶边 + 底阴影 + 边角裂纹） | `DarkInk` | 全屏唯一主行动：开始游戏、确认部署（适用时）、提前开战、升级、选择军令、设置“完成”、结算“再来一局”；以及暂停态“继续”、>1 倍速按钮 | 普通白；hover 乘 `(1.08, 1.04, 0.95)`；pressed `(0.82, 0.78, 0.69)`；disabled 乘 `(0.50, 0.51, 0.47, 0.72)`，文字降低到 62% 不透明 |
| **Secondary** | `ui_stone_secondary.png`（墨绿石板，四角铜钉 + 铜线内框） | `Ink`（hover/选中 `Ink`） | 顶部工具按钮（主菜单/重新挑战/设置/暂停/加速×1）、难度“返回”、设置/图鉴/关闭、恢复默认、退下、再来/返回中非主按钮、技能按钮 | 普通白；hover 乘 `(1.10, 1.07, 0.99)`；pressed `(0.82, 0.82, 0.78)`；disabled 乘 `(0.53, 0.54, 0.50, 0.74)`，文字 `InkMuted` |
| **Ghost** | 透明圆角，只有 hover/pressed 时出现淡金底 | `InkSoft` | 仅用于低风险小操作，如英雄管理卡的“关闭” | hover 金色 14% alpha；pressed 22%；disabled 无底/文字 `InkMuted` |

规则：

- 同一组不并排两个 Primary；主 CTA 明显比次按钮大（主菜单 640×154，次按钮 312×110）。
- 石牌按钮用 `FlatButtonView`，不要直接改 `Button.colors` 或另画一套色块；动态切换样式用 `SetStyle` / `SetInteractable`，`SetInteractable(false)` 会同步降级文字色。
- 资源尺寸 96×96、九宫格 border=20；`pixelsPerUnitMultiplier = 1`，高度最低 42 px 仍可用。禁止把整个按钮贴图当普通 Image 拉伸。
- 按钮上的文字居中；不要加写死的 `Outline` 或额外阴影，石牌自身已提供描边与层次。
- 按钮 hover/按下只改变明度与轻微暖冷，不改变形状大小；禁用态不靠降低对比到不可读来实现。

### 4.3 难度卡 / 英雄卡（选中与禁用）

| 状态 | 背景 | 边框 | 文字 | 徽章/图标 |
| --- | --- | --- | --- | --- |
| 默认（可操作/未选中） | `ForestRaised` 圆角；HUD 英雄卡用 `ui_stone_secondary` 九宫格 | `BronzeLine` / 铜线 | 名 `Ink`，说明 `InkSoft`，价格 `GoldBright` | 深色圆徽章 + 英雄/难度识别色字或 86 px 图标 |
| 选中 / 当前 | **整张换为 `ui_parchment_card`（羊皮纸圆角九宫格）** + 金色 ornate 外框 | `GoldBright` | 标题 `DarkInk`，说明/标签 `DarkSoft`，强调数字用 `#6A4823` 深铜 | 保留深色徽章，确保图标/字在浅底上可读 |
| 已部署但未选中 | 同默认 | 同上 | 状态 `Ink`，价格 `GoldBright` | 原识别色 |
| 军饷不足 | 同默认（若选中仍为羊皮纸） | 同上 | 状态和价格 `DangerSoft`（选中时 `DangerDark` / `DarkInk`） | 原识别色 |
| 冷却中 | 同默认 | 同上 | 状态 `GoldBright`（选中时 `DarkInk`），价格同规则 | 原识别色 |
| 阵容已满 | 同默认 | 同上 | 状态/名称/价格 `InkMuted`；徽章透明 65% | 识别色透明 42% |
| 未解锁（仅难度卡） | `ForestSlot`；按钮 `interactable=false`，但不施加额外的 `disabled` 压暗 | 铜框 40% alpha | `#B3A78D` / `#968B75`；状态“未解锁” | 徽章图标整体着色 `(0.62, 0.65, 0.60, 0.55)` |

> 选中态是**浅羊皮纸卡**，不单靠描边变金；这解决“可用、选中、禁用、军饷不足区分不够明显”的原问题。按钮点击的二次缩放/色彩过渡仍沿用 Unity ColorTint（0.08 s）。

### 4.4 页签、输入与其他

- **页签（图鉴）**：选中页签 = Primary 石牌（暖砂岩、深字）；未选中 = Secondary 石牌。不要用同色加下划线的形式。
- **滑块**：轨道 `#0D1E15` 圆角、填充 `Gold`、手柄 `GoldBright` 32 px 圆角；标签左、数值右（`GoldBright`）。
- **状态槽 / 药丸**：HUD 顶部资源与波次使用 `ForestPanel` 约 97% 不透明的圆角槽 + 铜金单/双线框；HUD 提示条用更深的 `rgba(9,20,14,0.96)` + 金线。
- **世界血条**：底槽 `rgba(7,16,11,0.95)` 圆角；英雄填充保持英雄识别色，敌人填充 `Danger`。不要给世界血条加大面积石牌，避免遮挡战场。
- **通知条**：位于波次槽下方；准备期出现“提前开战”时下移；颜色 `GoldBright`，2.2 秒自动消失（逻辑不变）。
- **遮罩**：弹窗 `rgba(4,9,7,0.86–0.90)`；底栏/面板后方 3D 场景自然被压暗，不添加模糊。

---

## 5. 图标与纹章

全部为本地生成的 256×256 RGBA 透明 PNG，深林绿粗描边、限定在旧铜金 / 羊皮纸白 / 深林绿 / 深棕四色内，无文字、无水印、无背景。运行时只用 `FlatUi.CreateIcon` 按比例缩放，不重上色（禁用时统一 alpha/灰度着色除外）。

| 资源 | 语义 | 使用位置 |
| --- | --- | --- |
| `icon_money_pouch.png` | 军饷 / 钱袋（袋口扎带，袋面皇冠纹） | HUD 左上军饷槽（48 px） |
| `icon_skull_banner.png` | 漏怪 / 危局（破损骷髅战旗） | HUD 漏怪槽（46 px）、失败结算（82 px）、困难难度徽章（86 px）、主菜单右侧纹章（190 px） |
| `icon_war_horn.png` | 波次 / 号角 | HUD 中央波次槽（48 px）、简单难度徽章（86 px） |
| `icon_battle_flag.png` | 守军 / 战旗（带皇冠纹的燕尾战旗） | 主菜单左侧纹章（190 px）、图鉴标题徽记（88 px 框内）、普通难度徽章（86 px）、难度页标题徽记（84 px） |
| `icon_watchtower.png` | 王城 / 瞭望塔（石塔 + 绿旗） | 主菜单顶部徽记（132 px）、设置标题徽记（68–88 px）、无尽难度徽章（86 px）、胜利结算（82 px） |

尺寸与规则：

- 最小显示高度约 40 px（HUD 槽位）；图鉴/难度徽章 86 px；主视觉 132–190 px。源图为 256 px，放大不超过 1.5× 时保持清晰。
- 徽章底座：深 `ForestDeep` 圆角方 + 铜/金线框；浅色羊皮纸选中卡上也保留深色徽章底，避免奶油色图标元素融进纸底。
- 新图标必须沿用同一粗细的深绿描边、同一限定色板和“单物件居中、纯白底生成后抠透明”的流程；不要混入扁平彩色 emoji、线性 iconfont 或外部素材。
- 图标不是按钮：不要给图标添加点击逻辑；按钮必须有文字标签。

---

## 6. 关键界面规范

### 6.1 主菜单（`FlatMainMenu`）

- 全屏 `ui_backdrop` 森林底图 → 居中 1720×950 的 `ForestPanel` 大板 + `Gold` 双线 ornate 框。
- 从上到下：瞭望塔纹章（132 px）→ 金色眉题“王 城 军 务  ·  守 城 录” → 羊皮纸白主标题“中世纪塔防”142 px → 线菱形饰条 → Primary 暖石牌“开始游戏” → 一行两个 Secondary 墨绿石板“设置 / 图鉴” → Footer 饰条 → 左魔句“部署英雄 · 布置防线 · 撑过敌潮”，右侧难度列表。左右两侧分别立战旗/骷髅战旗纹章（190 px，92% 不透明），作为主题识别而不抢文字。
- 主菜单旧 `Subtitle` 标签不恢复（验收脚本明确检查其不存在）；文本层级用眉题 + 标题 + 饰条完成。

### 6.2 设置 / 图鉴弹窗

- 压暗底层后居中 1460×880 面板；左上三件套：纹章（设置=瞭望塔，图鉴=战旗）→ 64 px 标题 → 金色 header 饰线；设置页有 26 px 副标题，图鉴页不加副标题（验收要求 `ModalSubtitle` 在打开图鉴时不存在）。
- 图鉴页签 = 石牌选中/次选（见 4.4）；内容区两列六张英雄/敌人卡、三列军令卡、两列技能卡、整幅规则卡，全部 `ForestRaised + 铜线框`。规则行改为深色半透明条 `rgba(5,13,9,0.42)` 提升对比。
- 设置卡 = `ForestRaised + 铜线框`，滑块赤金填充，右上角数值 `GoldBright`，按钮 `Secondary/ Primary/ Secondary` 层级清晰。
- 关闭按钮统一右下角 Secondary 石牌，Esc 行为不变。

### 6.3 难度选择（`FlatLevelSelect`）

- 与主菜单同一底图/大板；顶部战旗徽记 + “选择难度” + 饰线；四张 380×440 卡一行。
- 每张卡顶部为 96 px 深色圆徽章 + 86 px 难度图标（简单=号角、正常=战旗、困难=骷髅战旗、无尽=瞭望塔）。难度名为 58 px；下方依次为铜金“漏怪上限”、说明、可选的“最佳纪录”、底部状态槽。
- 未解锁卡可点击性为 false，但保留足够文字对比度（见 4.3）；已解锁未选中 = `ForestRaised`，当前选中 = `ui_parchment_card` 羊皮纸卡 + 金框。不要再用灰白块当选中态。
- 返回按钮位于左下角 Secondary，仍支持 Esc 返回。

### 6.4 战斗 HUD（`HeroBattleHud`）

**顶栏（不遮挡战场中央）**

- 左上：军饷槽 `248×68`（钱袋图标 48 px + “军饷 ¥N” `GoldBright` 29 px）；其右漏怪槽 `202×68`（骷髅战旗 46 px + 数字；普通 21 px，`一漏即败` 时 16 px 保证不溢出；危险转 `DangerSoft`）。
- 中上：波次/状态槽（840×68，随宽度自适应），左侧号角图标 48 px，文字 30 px 羊皮纸白；暂停/选择军令时文字转 `GoldBright`。槽体下方是 `提前开战 +N` Primary 石牌（仅准备期显示）和通知条。
- 右上：`主菜单 / 重新挑战 / 设置 / 暂停 / 加速 ×1` 五枚 Secondary 石牌（次要效用；>1 倍速与暂停态的“继续”切换为 Primary，明确当前状态）。按钮下方另起 `难度 · 简单` 小槽（`DifficultyPill`，文字 `InkSoft`），不再把难度裸放在 3D 场景上。
- 资源/波次槽为 97% 不透明，避免 3D 场景干扰；中央不新增大面板。

**底部英雄坞（`HeroDock`，1828×186）**

- `ForestPanel` 97.5% + `Gold` ornate 框；左 6 张 220×150 英雄卡使用 `ui_stone_secondary` 石板底，选中时整张换 `ui_parchment_card` 羊皮纸底（见 4.3）。
- 英雄卡内部布局：左上深色圆徽章 44 px + 识别色单字；右侧 26 px 英雄名 + 24 px `GoldBright` 价格；下一行 17 px 定位标签；底部 17 px 状态提示（可部署 / 已部署 / 已选中 / 冷却 N 秒 / 军饷不足 / 阵容已满）。状态全部用完整短句，不只靠颜色。
- 第 6 张卡右侧以 2 px 铜金细线分隔信息区：`InfoTitle` 28 px `Ink`、`InfoHint` 20 px（普通 `InkSoft`，需要行动时 `GoldBright`）、`InfoTip` 18 px `InkMuted`。信息区显示当前选择/技能瞄准提示，不新增按钮。
- 选中英雄后的 `UpgradeCard` 在右下、底栏上方：`ForestPanel` 97.5% + 金色 ornate 框、眉题“英 雄 管 理”`Gold`、名称 38 px、升级/退下按钮。保持旧对象名和 `Meta`（“未升级/已升级”）供测试与自动化读取。
- 火油/落石技能按钮位于左下、英雄坞上方：Secondary 石牌（选中瞄准时 Primary），宽 240×50；不可用状态文字 `InkMuted`；文案沿用现有逻辑（开战可用 / 剩 N 次 / 暂停中 / 本波已用 / 本场已用 / 军饷不足）。
- 世界血条标签 `Ink` / 精锐 `GoldBright` / 眩晕 `Shield` / 灼烧 `GoldBright` 系暖橙；底槽深色圆角，不遮挡场景主体。
- 放置确认条（`PlacementConfirm`）：深色小框 + 金线，取消用深红石牌 `#8F493D`，确认用深绿石牌 `#3F7454`，图标 ✓/× 与旧行为一致。

### 6.5 战斗中的弹窗

| 弹窗 | 结构 |
| --- | --- |
| 设置 `SettingsOverlay` | 1160×620 居中 `ForestPanel` + 金 ornate 框；顶部 64 px 瞭望塔 → 58 px“设置”→ 说明 → 两条滑块 → 恢复默认 Secondary + 完成 Primary → 底部 Esc 提示。布局整体较旧版下移，给徽章留呼吸空间。 |
| 军令 `ArmyOrderOverlay` | 1500×700 面板；顶部金饰线 + `GoldBright`“选择军令”+ 副标题；三张 440×360 `ForestRaised` 卡，卡顶彩色饰条与识别色文字/徽章，每张底部一个 Primary“选择此令”。卡内布局：饰条 y=168、徽章 y=106、名称 y=30、描述 y=-52、按钮 y=-132。 |
| 结算 `ResultOverlay` | 1020×640 面板；顶部饰线（胜 `GoldBright` / 败 `Danger`）+ 82 px 纹章（胜=瞭望塔，败/无尽=骷髅战旗）；78 px 标题、28 px 副标题、`ForestSlot` 奖励条、Primary“再来一局”+ Secondary“回主菜单”、难度元信息。旧 `GameManager` 的文本字段不再用于实际显示，但保留对象名 `Title`、`Subtitle`、`Retry`、`Back`、`RewardText`、`Meta` 等。 |

弹窗标题颜色约定：设置/图鉴用 `Ink`（平静、信息型），军令和结算胜利用 `GoldBright`，失败/无尽用 `Danger`。同一屏只让一处成为最强视觉焦点。

---

## 7. 状态与反馈清单

| 状态 | 视觉处理 | 是否同时有文字/形状线索 |
| --- | --- | --- |
| 默认 | 深林面板 / 墨绿石板 / `Ink` 文本 | 是 |
| 悬停 | 石牌/卡片明度提升（约 +8–10%），幽灵按钮出现 14% 金底 | 是（指针/焦点仍由 Unity） |
| 按下 | 明度降低约 18%，不改变尺寸 | 是 |
| 选中（页签、难度、英雄） | 浅羊皮纸卡或 Primary 暖石牌 + 金框 | 是（“当前选择 / 已选中 / 已选中 · 再点取消”） |
| 禁用（非锁定） | 石牌/卡片整体乘暗、文字 `InkMuted` | 是（状态标签；不使用纯透明） |
| 未解锁 | 深槽底 + 低饱和 40% 铜框 + 图标压暗 + “未解锁” | 是（卡片仍注明解锁条件） |
| 买不起 | 价格与状态转 `DangerSoft`（浅底转 `DangerDark`），保留价格数字 | 是（“军饷不足 · 差 ¥N”） |
| 冷却 | 状态转 `GoldBright` / 深字，价格保留；数字倒计时 | 是（“冷却 N 秒”） |
| 阵容已满 | 状态/名称/价格 `InkMuted`，徽章与识别色降透明 | 是（“阵容已满 · 先退下一人”） |
| 暂停 | 波次文字转 `GoldBright` 并写“已暂停 · 视角可自由移动”；右上“暂停”变 Primary“继续”；场景仍可转视角 | 是 |
| 技能瞄准/不可用 | 选中=Primary“点击地面”；不可用=`InkMuted` 文案；`InfoHint` 转 `GoldBright` | 是 |
| 成功 / 失败 | 胜利=金/瞭望塔；失败/无尽=珊瑚红/骷髅战旗；颜色与图标同时变化 | 是（标题、副标题、纹章） |

动效沿用现有逻辑，只保留淡入与轻微位移（主菜单 canvas alpha 淡入、结算/暂停 0.18–0.42 s、UI 音效触发）；不新增持续发光、呼吸或粒子，避免影响战斗信息读取。

---

## 8. 实现约定（给后续改 UI 的同学）

1. **先改 token，再改组件**：颜色/贴图入口只有 `Assets/Scripts/FlatUiKit.cs`。不要在新脚本里写颜色十六进制（现有内容数据里的 `accent` 除外）。
2. **组件统一走工厂**：按钮用 `FlatUi.CreateButton`；带框面板用 `CreateFramedSurface`；需要自己搭层级时先 `CreateSurface` 再 `AddFrame`；图标/饰条走 `CreateIcon`/`CreateOrnament`。直接 `AddComponent<Image>()` 再手写颜色会绕过按钮状态与主题，不要这样做。
3. **对象名与文案是测试契约**：`FlatMenuVerify`、`HeroBattleVerify`、`HeroSkillVerify`、`HeroInteractionVerify`、`HeroArmyOrderVerify`、`HeroCampaignVerify`、`HeroCombatVerify` 会按名称查找 `StartButton`、`HeroCard_i`、`UpgradeCard`、`MoneyText`、`MoneyPill`、`WavePill`、`ResultOverlay`、`Title` 等。改布局可以，改名/改必需文案需同步修改验证脚本与评审记录。
4. **新增图标资源**：
   - 生成只在本机进行：`D:\AI\` 的 ComfyUI + FLUX.2 Klein 4B（详见第 9 节）；不要调用外部在线生图或下载素材。
   - 白底 1:1 源图 → `make_ui_theme_assets.py` 的 `ICON_SOURCES` 映射 → 输出透明 256×256 PNG（含 `*.png.meta`），同时放到本仓库 `Assets/Resources/UI/Theme/`。
   - 运行时用 `Resources.Load<Texture2D>("UI/Theme/<name>")` 创建 Sprite，不依赖 UI 图片的 Sprite 导入设置；不要手改 GUID。
5. **新增面板贴图**：保持尺寸成对（源尺寸与九宫格 margin 匹配）；主按钮/次按钮的 border 都是 20，贴图 96×96；`AddFrame` 的简单/ornate 框同样 border 20。不要用整张拉伸代替九宫格。
6. **最小改动的边界**：HUD 的自适应宽度 `RefreshResponsiveLayout` 目前按“左资源区到 x=488、右操作区占最右 564、间隙 12”计算；改动药丸宽度时必须同步更新 `width = Clamp(canvasWidth - 1080, 360, 840)` 和中点偏移 `-40`，并重跑 `HeroBattleVerify` 的顶栏间距断言。
7. **可访问性**：正文不使用低于 15 px 的字号；`InkMuted` 不允许再调暗到 `ForestRaised` 上低于 4.5:1；任何只用颜色表达的状态都必须保留文字标签。

---

## 9. 资源来源与复现

### 9.1 本地生成模型

- 机器：本机 RTX 4070 12 GB；服务 `http://127.0.0.1:8188`（ComfyUI 便携版）。
- 模型：`flux-2-klein-4b-fp8.safetensors`（UNET）+ `qwen_3_4b_fp4_flux2.safetensors`（text encoder）+ `flux2-vae.safetensors`；LoRA `pixel-art-lora.safetensors`。
- 生成参数：**T2I**，`512×512`，`steps=4`，`CFG=1.0`，采样 `euler` + Flux2 Scheduler，**seed=42**，`lora_strength=0.6`。
- 生成脚本：`D:\AI\pixelgen\scripts\pixelgen_run.py`；工作流 JSON：`D:\AI\pixelgen\workflows\ui_icon_<name>_s42_t2i_s42.json`；原始输出：`D:\AI\pixelgen\outputs\ui_theme\ui_icon_<name>_s42_00001_.png`。
- 选用的是 5 个主题的 **s42** 候选（每主题同时生成了 s2026 仅作对照；最终均用 s42）。Prompt 共同约束：flat vector medieval emblem, thick dark forest green outline, aged copper gold / parchment cream / deep forest green / dark brown limited palette, centered on plain white background, no text / letters / numbers / watermark / drop shadow。各自主题：
  - 钱袋：tied medieval money pouch，袋面铜币压皇冠纹（明确不要货币符号）；
  - 骷髅旗：tattered medieval war banner on wooden pole，深绿布 + 铜边 + 米白骷髅；
  - 号角：curved aged bronze war horn with copper bands and leather strap；
  - 战旗：swallowtail battle standard on spear pole，深绿布 + 铜边 + 皇冠纹；
  - 瞭望塔：stone watchtower with battlements + small deep forest green pennant。
- 原始候选与对照表（不进仓库）：`D:\AI\pixelgen\outputs\ui_theme\`；处理后副本：`D:\AI\pixelgen\processed\ui_theme\`。

### 9.2 后处理与程序化贴图

脚本：`D:\AI\pixelgen\scripts\make_ui_theme_assets.py`（本机可重复运行）。

1. **图标去底**：从四边对近白背景做连通域 flood-fill（保留图标内部被轮廓包围的羊皮纸白）；对边界像素做颜色去污，估算前景色与 alpha，避免白边；按非透明包围盒居中放置；预乘 alpha 的 LANCZOS 缩放至 256×256；把透明像素的 RGB 用邻近不透明色填充（bleed）避免双线性采样产生白/黑晕。
2. **程序化主题贴图**（非模型生成，同一脚本确定性绘制）：
   - `ui_stone_primary.png`、`ui_stone_secondary.png`：96×96 4× 超采样后缩放，暖砂岩/墨绿石渐变 + 细噪点 + 斜角高光/阴影 + 内铜线 + 角部裂纹/铆钉；边框 20。
   - `ui_frame_ornate.png`、`ui_frame_line.png`：96×96 白线透明中心九宫格，供 `Image.color` 任意着色。
   - `ui_ornament.png`：512×40 透明饰条（中心空心菱形 + 小点 + 两侧渐隐细线）。
   - `ui_parchment_card.png`：96×96 圆角九宫格羊皮纸卡（纸纹 + 边角暗角），替代方角的旧 `ui_parchment.png`（旧文件已移除）。
   - `ui_backdrop.png`：960×540 RGB 深林绿径向暗角 + 低对比菱形纹章格 + 细噪点。
3. **最终资源**（`Assets/Resources/UI/Theme/`，均已提交 PNG + Unity 生成的 `.meta`）：

| 文件 | 尺寸 | 模式 |
| --- | --- | --- |
| `icon_money_pouch.png` / `icon_skull_banner.png` / `icon_war_horn.png` / `icon_battle_flag.png` / `icon_watchtower.png` | 256×256 | RGBA（透明底，带颜色外扩） |
| `ui_stone_primary.png` / `ui_stone_secondary.png` | 96×96 | RGBA，九宫格 border 20 |
| `ui_frame_ornate.png` / `ui_frame_line.png` | 96×96 | RGBA，白色可着色，border 20 |
| `ui_parchment_card.png` | 96×96 | RGBA，九宫格 border 20 |
| `ui_ornament.png` | 512×40 | RGBA，白色可着色 |
| `ui_backdrop.png` | 960×540 | RGB 不透明 |

> 资源均为本次本地生成/绘制，没有从网络下载图片；原 `flat_round_rect.png` 仍作为没有贴图时的兜底保留。Unity 6 导入这些 PNG 只作为 **Texture2D** 读取，因此无需在 `.meta` 中把它们设为 Sprite；可切片 Sprite 由 `FlatUi.ThemeSprite` 运行时以正确 border 创建。

---

## 10. 验收对照与验证

### 10.1 Issue #5 验收标准

| 验收标准 | 本分支对应结果 |
| --- | --- |
| 团队明确选定一个风格方向并形成可执行的规范，而不是只写“更好看” | 采用 Issue 评论敲定的“扁平化中世纪守城军务风”；本文件给出色彩 token、字号层级、九宫格规格、组件状态、图标语义、布局与实现约束 |
| 主菜单、难度选择、战斗 HUD 和弹窗视觉统一，且与 3D 场景协调 | 统一由 `FlatUiKit` 生成：同一底图/面板/铜金框/石牌按钮/纹章图标；HUD 采用 97% 深色药丸与底栏浮于场景上，保留 3D 战场主体与原有斜俯视构图 |
| 关键文字和按钮状态清晰可辨，不因装饰影响功能可读性 | 对比度表见 2.4；选中态用浅羊皮纸 + 状态文字，不足/冷却/锁定/暂停都有文案；HUD 顶栏间距断言通过；修复了英雄卡文字贴边、右上难度裸字、锁定卡过暗等问题 |
| 现有功能与验收测试不回归，并更新各界面截图供团队评审 | 相关 Unity PlayMode 验证全部通过（见 10.3）；14 张最终截图在 `docs/ui-screenshots/`（1920×1080，JPEG 92/4:4:4 仅为减小仓库体积，原始 PNG 在 `D:\_work\` 可重跑生成） |

### 10.2 截图索引

| 文件 | 内容 |
| --- | --- |
| [`01-main-menu.jpg`](ui-screenshots/01-main-menu.jpg) | 主菜单：森林底、大板、纹章、石牌 CTA |
| [`02-settings.jpg`](ui-screenshots/02-settings.jpg) | 主菜单设置弹窗 |
| [`03-codex-heroes.jpg`](ui-screenshots/03-codex-heroes.jpg) | 图鉴·英雄页签 |
| [`04-codex-rules.jpg`](ui-screenshots/04-codex-rules.jpg) | 图鉴·玩法页签（规则行） |
| [`05-difficulty-fresh.jpg`](ui-screenshots/05-difficulty-fresh.jpg) | 难度选择（新存档：仅简单可选，其余锁定） |
| [`06-difficulty-unlocked.jpg`](ui-screenshots/06-difficulty-unlocked.jpg) | 难度选择（全部解锁，困难选中） |
| [`07-battle-hud.jpg`](ui-screenshots/07-battle-hud.jpg) | 战斗 HUD 准备期总览 |
| [`08-hero-selected.jpg`](ui-screenshots/08-hero-selected.jpg) | 选中英雄：羊皮纸卡 + 右侧升级/退下管理卡 |
| [`09-battle-settings.jpg`](ui-screenshots/09-battle-settings.jpg) | 战斗内设置弹窗 |
| [`10-army-order.jpg`](ui-screenshots/10-army-order.jpg) | 军令三选一弹窗 |
| [`11-victory-result.jpg`](ui-screenshots/11-victory-result.jpg) | 胜利结算 |
| [`12-endless-defeat.jpg`](ui-screenshots/12-endless-defeat.jpg) | 无尽止步结算 |
| [`13-confirm-placement.jpg`](ui-screenshots/13-confirm-placement.jpg) | 布防位置确认（✓/×）与提示条 |
| [`14-paused-toolbar.jpg`](ui-screenshots/14-paused-toolbar.jpg) | 暂停态（“继续”高亮为 Primary，HUD 压暗） |

### 10.3 本轮验证结果（Unity 6000.1.9f1，batchmode PlayMode，1920×1080）

| 验证脚本（`-executeMethod`） | 结果 | 覆盖重点 |
| --- | --- | --- |
| `FlatMenuVerify.Run` | 91 PASS / 0 FAIL | 主菜单、设置、图鉴五页签、难度选择全流程、解锁、截图 |
| `HeroBattleVerify.Run` | 188 PASS / 0 FAIL | 战斗 HUD 布局与间距、英雄卡、升级/退下、暂停/加速、设置/结算弹窗、截图 |
| `HeroSkillVerify.Run` | 77 PASS / 0 FAIL | 火油/落石按钮状态、瞄准、伤害与眩晕流程 |
| `HeroInteractionVerify.Run` | 80 PASS / 0 FAIL | 顶栏、布防悬停/确认、暂停/设置、返回主菜单 |
| `HeroCampaignVerify.Run` | 165 PASS / 0 FAIL | 战役推进、结算、解锁 |
| `HeroCombatVerify.Run` | 127 PASS / 0 FAIL | 战斗目标锁定、Boss、战斗数值 |
| `HeroArmyOrderVerify.Run` | 78 PASS / 0 FAIL | 军令三选一、无尽结算与最佳纪录、截图 |

截图可用以下方式复现（在仓库根目录的 Git Bash/PowerShell 中执行；验证脚本写到 `D:\_work\`）：

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.1.9f1\Editor\Unity.exe'
& $unity -batchmode -projectPath 'D:\Git\SoftwareEngineeringPracticum' `
  -executeMethod FlatMenuVerify.Run -logFile 'D:\_work\logs\ui_theme_final_menu.log'
& $unity -batchmode -projectPath 'D:\Git\SoftwareEngineeringPracticum' `
  -executeMethod HeroBattleVerify.Run -logFile 'D:\_work\logs\ui_theme_final_battle.log'
```

> 说明：`HeroSkillVerify`、`HeroInteractionVerify`、`HeroCampaignVerify`、`HeroCombatVerify`、`HeroArmyOrderVerify` 的输出目录分别为 `D:\_work\hero_skill`、`ui_fix`、`hero_campaign`、`hero_combat`、`hero_army_order`。Unity 未加 `-quit`，由验证脚本在完成后调用 `EditorApplication.Exit`。

---

## 11. 已知边界与后续建议

- **字体仍只有一款**：`NotoSansSC-Bold`。目前靠字号/颜色/留白建立层级；若要进一步做“标题衬线/纹章体”，需先确认可商用字体并检查中文字符覆盖，再在 `FlatUi.Font` 增加标题字体入口。
- **英雄仍用单字徽章**：本轮统一了徽章圆底、描边、字体与识别色，未新增 6 位英雄的插画头像。后续若引入头像，建议保持 86–96 px 的圆/盾形裁切与深色底，不把照片直接铺满卡片。
- **图标是 256 px 位图**：在 190 px 主视觉下清晰，但不应放大到超过约 300 px 当插画使用；将来可生成 512 px 透明母版再导出多尺寸。
- **无新增动效/粒子**：保留原有淡入、贴边提示与音效即可；过度动效会削弱“军务台”的克制感，也可能影响技能读条/战场信息。
- **测试脚本仍以 1920×1080 为主**：自适应布局沿用了现有顶栏/底栏缩放逻辑；若后续要支持手机竖屏或超宽屏，需要补充相应分辨率截图与断言，而不是只靠本规范推断。
- **截图压缩**：仓库内 JPEG（quality 92，4:4:4）用于评审，色彩与文字边缘足够；若需无损素材，请重跑验证脚本取 `D:\_work\` 的 PNG 原图。

---

*维护约定：新增或调整 UI 时，先更新本规范的 token/组件表，再改 `FlatUiKit.cs` 与对应界面脚本，最后重跑 10.3 中受影响的验证脚本并替换 `docs/ui-screenshots/` 中对应截图。*

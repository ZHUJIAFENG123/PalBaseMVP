# PalBaseMVP

《幻兽帕鲁》式的 **3D「基地建设 + 帕鲁打工」玩法白盒 MVP**。
只做一件事，把这一块做到能玩：**玩家盖基地 → 帕鲁自己接活干活 → 产物掉地上 → 搬运帕鲁送进仓库 → 基地自己转起来**。

没有美术资源，全部用 Cube 白盒 + 纯色材质；没有存档、没有联机、没有战斗和大世界。

---

## 环境

| 项 | 值 |
| --- | --- |
| 引擎 | Unity **2022.3 LTS**（2022.3.22f1 建的项目，2022.3.x 任意小版本都能开） |
| 渲染管线 | Built-in RP 即可（材质走 `MaterialLibrary.FindBestShader()`，装了 URP 会自动用 URP Lit） |
| 输入 | **旧版 Input Manager**（`Input.GetAxis` / `KeyCode`） |
| 额外包 | `com.unity.ai.navigation` 已写进 `Packages/manifest.json`（打开工程自动装）。运行时代码**不需要**它，导航是运行时用 `NavMeshBuilder` 自己烘的 |

> **输入设置已经配好**：`ProjectSettings/ProjectSettings.asset` 里 `activeInputHandler: 0`（Input Manager / Old），打开工程就是对的，**不用手动改**。
> 只有你自己要接新版 Input System 时才需要改成 Both（2）。

---

## 一键试玩（推荐）

根目录的 **`一键试玩.bat`** 双击就行：

1. 如果 `Builds\PalBaseMVP.exe` 已经打好了 → 直接启动游戏。
2. 没打过 → 自动在 `E:\Unity`、`D:\Unity`、`C:\Program Files\Unity\Hub\Editor` 等位置找 `Unity.exe`，用 batchmode 跑一遍 `AutoBuildPlayable.BuildWindows64`（生成场景 → 写 Build Settings → 打包），打完自动启动。
3. 找不到 Unity → 会提示你装 Unity Hub + Unity 2022.3 LTS（勾 Windows Build Support）。

**第一次会慢**：Unity 要导入工程、编译脚本、解析包，一般 3～10 分钟，窗口别关。
全程日志在 `Builds\build.log`，打失败的时候 bat 会自动把日志最后 40 行打出来。

手动打包等价于：

```bat
Unity.exe -batchmode -nographics -quit -accept-apiupdate ^
  -projectPath "<本仓库根目录>" -buildTarget Win64 ^
  -executeMethod PalBaseMVP.EditorTools.AutoBuildPlayable.BuildWindows64 ^
  -logFile "Builds\build.log"
```

编辑器里也能用：`Tools → PalBaseMVP → 打包 Windows 试玩版`（打完不退出编辑器）。
命令行入口参数：`PalBaseMVP.EditorTools.AutoBuildPlayable.BuildWindows64`，成功退出码 0、失败 1。

---

## 在编辑器里跑

**方式 A（最稳）**
1. Unity Hub 新建一个 **3D (Built-in)** 工程，随便叫什么。
2. 把本仓库的 `Assets/` 整个复制进新工程（覆盖同名目录）。
3. 菜单栏 `Tools → PalBaseMVP → 生成沙盒场景`。
4. 点 Play。

**方式 B（直接开这个文件夹）**
Unity Hub → Add project from disk → 选本仓库根目录。仓库自带 `Packages/manifest.json` 和 `ProjectSettings/ProjectVersion.txt`，Hub 能识别、包会自动拉齐；Unity 打开时会用默认值补齐其余设置。第一次打开可能提示版本不一致，选继续即可。

生成器做的事：建 `Assets/PalBaseMVP/Data/` 下的配方 / 种族 / 词条资产和材质，然后生成 `Assets/Scenes/Sandbox.unity`（同时写进 Build Settings）。
**数据资产已存在时不会覆盖**，你手工调过的数值不会被冲掉；想重来就把 `Assets/PalBaseMVP/Data` 删掉再生成一次。

---

## 操作

| 键 | 作用 |
| --- | --- |
| `WASD` | 移动 |
| `Shift` | 冲刺 |
| `Space` | 跳 |
| 按住鼠标右键 + 移动鼠标 | 转视角 |
| 滚轮 | 拉近拉远 |
| `1` ~ `6` | 直接进建造模式，选对应建筑 |
| `B` | 进建造模式（选上次的建筑） |
| `R` | 建造时旋转 90° |
| 鼠标左键 | 建造模式下：放置蓝图；平时：抱起准星对准的帕鲁 |
| `Esc` | 退出建造模式 |
| `F` | 抱起 / 放下手里（或准星前）的帕鲁 |
| `E` | 捡起脚边的掉落物 |

抱起来对着某个建筑再按左键，就是**把帕鲁扔到那个建筑上强制派活**。

---

## 核心系统

```
Base/
  BaseTerminal      据点权威入口：建筑/帕鲁注册表、仓库汇总、半径判定、寻路刷新
  BuildingInstance  建筑本体：蓝图→施工→建成、外观随进度长高、工位、床铺
  WorkSlot          工位（建筑外围的站位点）
Jobs/
  JobBoard          中央任务板：发工单、按优先级+适应性+距离派活、加锁防抢
  JobTicket         一条工单（建造 / 生产 / 搬运 / 手动指派）
Pal/
  PalAgent          帕鲁状态机 + 寻路 + 认领工单 + 饥饿/SAN 照料（约 900 行，最重的一块）
  PalStats          饥饿、SAN、词条加成、工作适应性等级
  PalCarryInteraction 被玩家抱起 / 扔出的表现
  PalStuckRecovery  卡死检测：位移过小超过 3 秒就脱困，绝不让产线卡停
Player/
  PlayerController  第三人称角色控制 + 相机碰撞
  BuildingPlacer    建造幽灵、网格/角度吸附、合法性校验、扣材料
  PlayerInteraction 输入总入口：建造快捷键、抱起、拾取、扔人派活
Storage/
  StorageContainerBase / StorageChest / FeedBox   容器基类与两种实现
  BaseStorageManager 把据点内所有启用容器汇总成一个共享库存
  WorldItemDrop      掉在地上的实体掉落物，也是搬运工单的来源
Data/
  BuildingRecipeSO / PalSpeciesSO / TraitSO   三张配表
Core/
  MaterialLibrary    材质工厂 + 防污染（Unity 内置 Default-Material 是共享的，直接改会全场景变色）
  NavMeshRuntimeBaker 运行时按挡路盒烘焙 NavMesh，不依赖 AI Navigation 包
  NavMeshBlocker     挡路盒标记
  DayNightCycle      昼夜循环，驱动太阳与环境光
  SandboxBootstrap   开局物资（容器内容不进序列化，必须运行时灌）
UI/
  BaseHudUI          OnGUI 的据点面板（资源、帕鲁列表、建造菜单、提示）
  PalOverheadBubble  帕鲁头顶状态气泡
Editor/
  MvpSceneGenerator  一键生成整套沙盒场景
```

### 任务调度怎么转的

1. 建筑建成 / 进入蓝图 / 掉地上一个产物，都会往 `JobBoard` 发工单。
2. 空闲帕鲁每 0.6 秒问一次任务板：先按**优先级**（建造 > 照料 > 生产 > 搬运），再按**工作适应性等级**（0 级直接排除），最后按**距离**排序。
3. 认领时**占住一个工位加锁**，其他帕鲁拿不到 → 不会 5 只挤一个点。
4. 干完推进度，生产类到点掉产物，建造类到点把建筑激活。
5. 饥饿 / SAN 低了会中断手里的活去吃/睡，恢复后重新接活。

### 建造流程

`1~6` 进建造模式 → 幽灵贴地吸附 → 左键放蓝图（校验：在据点半径内、不重叠、材料够，材料当场扣）→ 蓝图发建造工单 → 有手工技能的帕鲁跑来施工 → 进度条满了 `Activate()` → 建筑启用、补功能组件、刷新寻路。

---

## 配表怎么调

全部在 `Assets/PalBaseMVP/Data/`，生成后直接改 Inspector：

- **`Recipe_*`**（7 个）：造价 `buildCost`、施工量 `buildWorkAmount`、工位数量 `workSlotCount`、产物 `producedResource` / `producedAmount` / `produceDuration`、是否仓库/饲料箱/床。
- **`Species_*`**（4 个）：体型、颜色、移速、饥饿/SAN 上限、`workAdaptabilities`（工作类型 + 等级 0-4）。
- **`Trait_*`**（3 个）：工速/移速/饥饿/SAN 四种倍率。

> 帕鲁床、储物箱、饲料箱这几个必须配 `workType = Handiwork` 且 `workSlotCount >= 1`。
> 因为 `NeedsWorker` 的定义是「有工位 **且** 有工作类型」，不满足的话**不会发建造工单**，玩家放下的蓝图永远建不成。这是这套架构里最容易踩的坑。

沙盒里默认 4 只帕鲁（阿强/铁蛋/巧巧/飞毛腿）、7 个建筑、2 张帕鲁床故意留成蓝图，一进游戏就能看到帕鲁自己跑去把床盖起来。

---

## 已知限制（都是有意留的）

- **白盒**：没有美术资源，全是纯色方块；帕鲁是胶囊+方块眼睛。
- **无存档**，退出即清空。
- **无联机**。但所有状态都收口在 `BaseTerminal` 这一个权威入口，`JobBoard` 是纯数据调度，后面接 FishNet/Mirror 时把 `BaseTerminal` 改成服务端权威、客户端上报输入即可，不用重写玩法逻辑。
- 帕鲁不会攻击、没有战斗，世界只有这一个据点。
- `PalAgent.State = NeedCare` 这个状态目前没有代码会主动设置，吃饭/睡觉靠 Idle 分支兜住（能用，语义上不够干净）。
- 相机碰撞掩码是 `~0`，极端角度下可能被帕鲁顶一下。
- 掉落物是触发器，不参与物理。

---

## 下一步可以加什么

1. 科技树/解锁（把 `playerBuildable` 换成解锁表）。
2. 农田 + 播种/浇水/收割一条链，补全"农牧"闭环。
3. 帕鲁配种与词条遗传（`TraitSO` 已经是独立资产，直接组合就行）。
4. 存档（序列化 `BuildingInstance` + 容器 + 帕鲁状态即可）。
5. 联机（`BaseTerminal` 权威化）。

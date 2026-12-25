# KayKit Adventurers 2.0（FREE）导入说明

- 来源：KayKit Adventurers 2.0 FREE，作者 Kay Lousberg，许可证 **CC0**（见同目录 `License.txt`）。
- 本目录只放了运行所需文件：6 个角色 FBX + 5 张贴图、2 个动画 FBX、`Assets/fbx (unity)` 的 33 件武器/道具、Samples 预览图、`contents.png`。原包中的 gltf / obj / 另一种 fbx 未复制。
- 一键重跑脚本：`Assets/Editor/KayKitSetup.cs`
  - 菜单 **Tools → KayKit → Setup Import + Animator + Prefabs**（幂等，可重复执行）
  - 菜单 **Tools → KayKit → Validate Setup**（校验）
  - 批处理：`Unity.exe -batchmode -nographics -quit -projectPath E:\untiy\Projects\Tower -logFile E:\untiy\Projects\Tower\Logs\kaykit_validate.log -executeMethod KayKitSetup.Validate`（需先关闭编辑器；本机上批处理偶尔在打印 SUCCESS 后卡在退出阶段，确认日志后结束该进程并删除 `Temp/UnityLockfile` 即可）

## 已做的导入设置

- **6 个角色 FBX**（`Characters/fbx`）：Animation Type = Generic，Avatar = Create From This Model，Import Animation 关闭。
- **2 个动画 FBX**（`Animations/fbx/Rig_Medium`）：Animation Type = Generic，Avatar = Create From This Model，Import Animation 开启。
  - 循环（Loop Time / Loop Pose）：`Idle_A`、`Idle_B`、`Walking_A`、`Walking_B`、`Walking_C`、`Running_A`、`Running_B`
  - 一次性：其余全部片段（`*_Pose`、`Death_*`、`Hit_A/B`、`Interact`、`PickUp`、`Spawn_Air/Ground`、`Throw`、`Use_Item`、`Jump_*`、`T-Pose`）
  - 共 25 个不重复片段；`T-Pose` 在两个 FBX 中各有一份（Movement 的覆盖 General 的）；**没有单独的近战 Attack / 射箭 / 施法动画**，攻击类只有 `Throw`。
- 所有角色共用 `Rig_Medium` 骨架；每个角色自动生成了有效的 Generic Avatar（`avatarValid=True`、`human=False`）。

## Animator Controller（`Animations/Controllers`）

| 文件 | 默认状态 | 片段 | Loop |
|---|---|---|---|
| `KayKit_TowerIdle.controller` | `Idle` | `Idle_A` | 是 |
| `KayKit_EnemyWalk.controller` | `Walk` | `Walking_A` | 是 |

两个控制器都只有一个 state，无参数、无 transition。要用 `Running_A`、`Hit_A`、`Throw` 等，在 Animator 窗口里加 state，或代码里按需要切换控制器 / 加 state 后 `CrossFadeInFixedTime`。

## 角色 Prefab（`Prefabs`）

每个 prefab 的根节点带 **Animator**（默认 `KayKit_TowerIdle`，`applyRootMotion=false`，`cullingMode=AlwaysAnimate`）和按 Renderer 包围盒算出的 **CapsuleCollider**；子节点是原 FBX 的 `Rig_Medium` 骨架和蒙皮网格，材质使用 FBX 内嵌的 Standard 材质（贴图已绑定）。

| Prefab | 建议用途 | 渲染器数 | 贴图 | Capsule 高 / 半径 |
|---|---|---|---|---|
| `KayKit_Knight.prefab` | 塔 T01 剑士 | 9 | `knight_texture` | 2.72 / 0.49 |
| `KayKit_Mage.prefab` | 塔 T12 火法师（或英雄大法师） | 8 | `mage_texture` | 2.83 / 0.73 |
| `KayKit_Ranger.prefab` | 塔 T07 弓手 | 8 | `ranger_texture` | 2.45 / 0.39 |
| `KayKit_Barbarian.prefab` | 敌人（如食人魔 / 狂战士的占位） | 7 | `barbarian_texture` | 2.57 / 0.47 |
| `KayKit_Rogue.prefab` | 敌人（哥布林 / 盗贼占位） | 7 | `rogue_texture` | 2.36 / 0.43 |
| `KayKit_Rogue_Hooded.prefab` | 敌人（哥布林萨满 / 蒙面刺客占位） | 8 | `rogue_texture` | 2.35 / 0.41 |

- 模型是原始比例，高约 2.35–2.83 单位；现有 Enemy 的 Cyclops 子物体用了约 1.55 的缩放，放进关卡前按需要调整根节点缩放。
- 要换色：直接覆盖 prefab 实例上的材质（同一角色共用一个内嵌材质，改一处全部生效），或复制出 `Assets/Art/.../Materials` 下的材质变体。
- 没有给角色配备武器；需要武器时从 `Assets/fbx (unity)` 里取（`sword_1handed.fbx`、`staff.fbx`、`bow.fbx`、`shield_*.fbx` 等）。

## 校验结果（`Logs/kaykit_validate.log`，SUCCESS）

- 2 个 Controller 的默认状态/片段/Loop 标志正确。
- 6 个 prefab：Avatar 有效、Animator 控制器已赋值、材质（Standard）与贴图均存在且无缺失（`missingTexture=False`）、CapsuleCollider 存在。
- `Walking_A` 的 240 条绑定路径全部以 `Rig_Medium` 开头；在 6 个 prefab 实例上用 `AnimationMode.SampleAnimationClip(Walking_A, 0.5s)` 采样，`upperleg.l` 均旋转 16.55°，说明动画与各角色骨架绑定匹配。

## 还没做（下一步）

1. **未改动任何现有 Enemy / Turret prefab 和场景**；新 prefab 只是独立放在本目录。
2. `Enemy.cs` 目前用旧版 `Animation` 组件播放 `walkClip`（Cyclops 的片段）。把 KayKit prefab 作为敌人模型后，需要给 Enemy 增加 Animator 支持（例如 `walkClip==null` 时改用子物体 Animator 并 `CrossFade` 到 Walk，或者把 `KayKit_EnemyWalk` 设为该 prefab 的默认控制器）。直接把 KayKit prefab 塞进现有 Enemy 而保留 Cyclops 的 `walkClip` 是播不出动画的。
3. 塔：把 KayKit prefab 作为现有塔的视觉子物体（保留 TurretController 的旋转/开火/投射物逻辑）；没有 Attack 动画，攻击表现建议用 `Throw` 或代码后坐力 + 粒子/子弹。

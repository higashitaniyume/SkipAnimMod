# SkipAnimMod（动画跳过）

CesiumLoader 独立模组（`netstandard2.0`，Windows），用于仅在本地跳过对局中的纯演播动画并直接呈现结果。

> **风险与联机边界提示（含轻微提示内容）**：本模组默认在联机对局生效，通过 `RpcCallbackHub.Intercept` + `SuppressOriginal()` 接管 17 条下行 S2C 回调以跳过原版演播；**不修改上行发包、不改变服务端权威结算、也不会加速服务端或其他玩家**。如遇特殊地图或新机制异常，可按 `F8` 关闭或将 `onlyInReplay` 设为 `true`。

## 权限与平台说明

- **支持平台**：`windows`（局内热键切换依赖桌面键盘输入；后续若补移动端触屏开关再开放 `android`）。
- **声明权限**：`ReadGameState | FileWrite | ModifyGameState | Camera | Input | UI`（`249`）。其中 `ModifyGameState` 用于跳过演播时本地同步角色落位、步数、战斗阶段标志与窗口状态。
- **源码仓库**：https://github.com/higashitaniyume/SkipAnimMod

## 功能

- **行走动画跳过（`skipMove`）**：直接将角色落位至本段终点；遇到岔路口时精准停在岔路口等待选择方向。保留朝向、小地图同步、途经格技能效果（`HeroSkillMoveEffectS2C`）及终点站位/提示。途径加速带时默认回退原版动画（`fallbackOnHastenRoad`）。
- **出牌与弃牌动画跳过（`skipCardAnim` / `skipAbandonCardAnim`）**：跳过效果牌与快速/反制牌的展示翻牌与 1.5 秒等待，保留使用次数、关闭状态与调头卡（`20011`）方向刷新；技能释放（`UseSkill == true`）保持原流程；跳过弃牌特效等待。
- **开战过场视频跳过（`skipFightIntroVideo`）**：跳过进入战斗时的全屏开战视频，直接展开战斗舞台并同步攻防面板。
- **攻防投骰与靠近动画跳过（`skipBattleDice`）**：跳过战斗攻防投骰滚动（各自 1 秒等待）与靠近演播，保留最终点数、闪避/防御选择与反击标记。
- **攻击结算跳过（`skipBattleResult` + `keepBattleHitValueAnim`）**：跳过战斗结算 Timeline，**保留最后攻击扣了多少滴血的飘字动画**（`DamgeFloat` / `HugeDamage`，含追击连击伤害），并自动兼容反击二段战。
- **回合与地块等待跳过**：
  - `skipRoundStartWait`（默认开）：跳过大回合开始弹窗与轮次奖励 2 秒等待（第 1 回合未通关 PVE 教学自动放行原版）。
  - `skipLandWaits`（默认开）：跳过住院判定（5s）、再动格（1s）、彩票开奖提示（2s）及追击传送过场。
  - `skipBuffWait`（默认开）：跳过移动力变化 Buff 提示后的固定 1.5 秒等待。
  - `skipMoveDice`（默认关）：跳过移动掷骰滚动动画，保留步数更新与掷骰事件。
  - `skipActionStartWait`（默认关）：跳过回合开始（含住院状态）固定 2 秒等待。
  - `skipAttrPerform`（默认关）：白名单跳过安全类型的 `UpdateHeroAttrS2C` Perform 演出（命运、占卜、非传送/非机关/非炮台地块、轮次奖励、商店开店、悬赏提示）。
- **快捷切换与场景范围**：默认 `F8` 一键开关（输入框聚焦时不触发）；支持 `onlyInReplay` 仅在回放模式生效。
- **安全回退**：教学模式（`MapType 2/10`）、重连状态或任意前置条件不满足时自动放行原版回调。

## 依赖与兼容

- 需要 **CesiumLoader / SDK `4.13.0+`**（使用 `RpcCallbackContext<TModel>.SuppressOriginal()`，跳过原版动画时仍保证 `GameEvents` 等只读观察者正常接收全部下行事件）。
- 适配游戏 `3.3.0-2.0.0`。

## 配置项（`config.json`）

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `enabled` | `true` | 总开关 |
| `toggleKey` | `"F8"` | 一键开关快捷键（留空禁用） |
| `onlyInReplay` | `false` | 仅回放模式生效 |
| `skipMove` | `true` | 跳过行走动画（岔路口停下） |
| `skipMoveSelf` | `true` | 是否跳过自己的行走 |
| `moveForkHoldMs` | `0` | 停在岔路口后的额外停留时间（ms） |
| `skipCardAnim` | `true` | 跳过效果牌与快速/反制牌出牌动画 |
| `skipAbandonCardAnim` | `true` | 跳过弃牌特效等待 |
| `skipFightIntroVideo` | `true` | 跳过全屏开战过场视频 |
| `skipBattleDice` | `true` | 跳过战斗攻防投骰与靠近动画 |
| `skipBattleResult` | `true` | 跳过攻击/战斗结算 Timeline |
| `keepBattleHitValueAnim` | `true` | 保留攻击扣血飘字动画（含追击） |
| `battleResultHoldMs` | `150` | 扣血飘字播完后的额外停留时间（ms） |
| `showResultToast` | `true` | 显示简短结算/掷骰/住院提示 |
| `skipMoveDice` | `false` | 跳过移动掷骰滚动动画 |
| `skipBuffWait` | `true` | 跳过移动力 Buff 1.5s 等待 |
| `skipActionStartWait` | `false` | 跳过回合开始/住院 2s 等待 |
| `skipRoundStartWait` | `true` | 跳过大回合开始与轮次奖励 2s 等待 |
| `skipLandWaits` | `true` | 跳过住院/再动/彩票/追击地块等待 |
| `skipAttrPerform` | `false` | 白名单跳过安全属性演出 Perform |
| `fallbackOnHastenRoad` | `true` | 途径加速带时回退原版动画 |

## 构建与检查

```powershell
dotnet build source/SkipAnimMod.csproj -c Release -p:NuGetAudit=false
apcsm sync source
apcsm check source --json
dotnet test tests/SkipAnimMod.Tests.csproj -c Release --nologo
```

## 许可

AGPL-3.0

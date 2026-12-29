using System;
using System.Collections.Generic;

namespace SkipAnimMod
{
    /// <summary>单段行走瞬移计算结果（纯数据，无游戏类型依赖）。</summary>
    internal readonly struct MoveSkipPlan
    {
        public MoveSkipPlan(
            int lastNodeId,
            int newFromLandId,
            int newCanStep,
            bool shouldStopMove,
            bool shouldDeployAndNotify)
        {
            LastNodeId = lastNodeId;
            NewFromLandId = newFromLandId;
            NewCanStep = newCanStep;
            ShouldStopMove = shouldStopMove;
            ShouldDeployAndNotify = shouldDeployAndNotify;
        }

        public int LastNodeId { get; }
        public int NewFromLandId { get; }
        public int NewCanStep { get; }
        public bool ShouldStopMove { get; }
        public bool ShouldDeployAndNotify { get; }
    }

    /// <summary>战斗跳过展示结果（纯数据）。</summary>
    internal readonly struct BattleResultSummary
    {
        public BattleResultSummary(int displayHp, bool isDead, int totalDamageDisplay, string summaryText)
        {
            DisplayHp = displayHp;
            IsDead = isDead;
            TotalDamageDisplay = totalDamageDisplay;
            SummaryText = summaryText;
        }

        public int DisplayHp { get; }
        public bool IsDead { get; }
        public int TotalDamageDisplay { get; }
        public string SummaryText { get; }
    }

    /// <summary>
    /// 按 battleId 追踪反击标记（BattleChoiceS2C.ExistFightBack），
    /// 作为无法读取游戏私有字段 BattleShowDirector.COUNTERATTACK 时的可靠兜底。
    /// </summary>
    internal sealed class CounterAttackTracker
    {
        private readonly object _lock = new object();
        private long _lastBattleId;
        private bool _pendingCounterAttack;

        public void RecordChoice(long battleId, bool existFightBack)
        {
            lock (_lock)
            {
                _lastBattleId = battleId;
                _pendingCounterAttack = existFightBack;
            }
        }

        public bool ConsumeForResult(long battleId, bool? directorCounterAttack)
        {
            bool tracked;
            lock (_lock)
            {
                tracked = _pendingCounterAttack && (_lastBattleId == 0L || battleId == 0L || _lastBattleId == battleId);
                if (_lastBattleId == 0L || battleId == 0L || _lastBattleId == battleId)
                {
                    _pendingCounterAttack = false;
                }
            }
            return directorCounterAttack.HasValue ? directorCounterAttack.Value : tracked;
        }

        public void Reset()
        {
            lock (_lock)
            {
                _lastBattleId = 0L;
                _pendingCounterAttack = false;
            }
        }
    }

    /// <summary>跳过判定与纯状态推演核心（零 Unity/ECall 依赖，可离线单元测试）。</summary>
    internal static class SkipAnimRules
    {
        public static bool IsTutorialMap(int mapType)
        {
            return mapType == 2 || mapType == 10;
        }

        public static bool CanSkipInContext(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (settings == null || !settings.Enabled) return false;
            if (errId != 0) return false;
            if (isReconnecting) return false;
            if (IsTutorialMap(mapType)) return false;
            if (settings.OnlyInReplay && !isReplay) return false;
            return true;
        }

        public static bool ShouldSkipMove(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            bool isDispatch,
            bool isSelf,
            int nodeCount,
            bool hasHastenRoad)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            if (!settings.SkipMove || !isDispatch || nodeCount <= 0) return false;
            if (isSelf && !settings.SkipMoveSelf) return false;
            if (settings.FallbackOnHastenRoad && hasHastenRoad) return false;
            return true;
        }

        public static bool ShouldSkipBattleResult(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            bool isBattleEnd,
            bool battleIsReconnect)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            if (!settings.SkipBattleResult || !isBattleEnd || battleIsReconnect) return false;
            return true;
        }

        public static bool ShouldSkipMoveDice(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            int valCount)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipMoveDice && valCount > 0;
        }

        public static bool ShouldSkipBuffWait(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipBuffWait;
        }

        public static bool ShouldSkipActionStartWait(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipActionStartWait;
        }

        public static bool ShouldSkipCardAnim(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            bool useSkill)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipCardAnim && !useSkill;
        }

        public static bool ShouldSkipAbandonCardAnim(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipAbandonCardAnim;
        }

        public static bool ShouldSkipFightIntro(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            bool isBattle)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipFightIntroVideo && isBattle;
        }

        public static bool ShouldSkipBattleDice(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipBattleDice;
        }

        public static bool ShouldSkipRoundStartWait(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId,
            bool hasUnpassedPveTutorial)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipRoundStartWait && !hasUnpassedPveTutorial;
        }

        public static bool ShouldSkipLandWaits(
            SkipAnimSettings settings,
            bool isReplay,
            bool isReconnecting,
            int mapType,
            int errId)
        {
            if (!CanSkipInContext(settings, isReplay, isReconnecting, mapType, errId)) return false;
            return settings.SkipLandWaits;
        }

        /// <summary>
        /// 计算跳过战斗动画时的单段扣血显示值（用于逐段触发 ShowHitValue 飘字并刷新 HP）。
        /// </summary>
        public static int ComputeClampDisplayHp(int rawHp, bool attackerIsMonster)
        {
            if (rawHp <= 0)
            {
                return attackerIsMonster ? 1 : 0;
            }
            return rawHp;
        }

        /// <summary>
        /// 可安全跳过属性演出 Perform 的来源白名单（数值严格对应 party.protocol.CauseOrigin.Types.source，
        /// 避免与运行时枚举漂移；Land 的 Portal/Jump/Gimmick/Battery 另行在运行时按 LandType 枚举精确排除）。
        /// </summary>
        public static bool IsSafeAttrPerformSource(int causeSourceValue, bool isUnsafeLandType)
        {
            switch (causeSourceValue)
            {
                case 5:  // Destiny
                case 6:  // Divination
                case 11: // RoundAward
                case 13: // ShopOpen
                case 14: // ShopBuy
                case 19: // BountyKill
                case 20: // BountyDefend
                    return true;
                case 9:  // Land
                    return !isUnsafeLandType;
                default:
                    return false;
            }
        }

        public static MoveSkipPlan ComputeMovePlan(
            int startLandId,
            int currentFromLandId,
            int currentCanStep,
            IList<int> nodeIds,
            bool isEnd,
            bool destinationNeedStop)
        {
            if (nodeIds == null || nodeIds.Count == 0)
            {
                return new MoveSkipPlan(startLandId, currentFromLandId, Math.Max(0, currentCanStep), isEnd, isEnd || destinationNeedStop);
            }

            int count = nodeIds.Count;
            int lastNodeId = nodeIds[count - 1];
            // 与 CharacterMove.GetNextLandId 保持一致：每跨一格，fromLandId 更新为前一格。
            int newFromLandId = currentFromLandId;
            if (count == 1)
            {
                if (lastNodeId != startLandId)
                {
                    newFromLandId = startLandId;
                }
            }
            else
            {
                newFromLandId = nodeIds[count - 2];
            }

            // 与 CharacterMove.ExecuteMove + MoveToPositionAsync 保持一致：
            // 若 canStep 初始为 0，先补齐为本段节点数再逐格扣减；每走一格扣 1，最低为 0。
            int effectiveStep = currentCanStep > 0 ? currentCanStep : count;
            int newCanStep = effectiveStep - count;
            if (newCanStep < 0) newCanStep = 0;

            bool shouldStop = isEnd || newCanStep == 0;
            bool shouldDeployAndNotify = shouldStop || destinationNeedStop;
            return new MoveSkipPlan(lastNodeId, newFromLandId, newCanStep, shouldStop, shouldDeployAndNotify);
        }

        /// <summary>
        /// 复刻游戏 Core.Unit.CharacterMove.GetDirection 的朝向缩放规则。
        /// </summary>
        public static float ComputeFacingScaleX(float dx, float dz, float currentScaleX)
        {
            float absScale = Math.Abs(currentScaleX);
            if (absScale <= 0f) absScale = 1f;

            float len = (float)Math.Sqrt((double)dx * dx + (double)dz * dz);
            if (len <= 1e-6f) return currentScaleX;

            float nx = dx / len;
            float nz = dz / len;
            if (Math.Abs(Math.Abs(nx) - Math.Abs(nz)) < 0.1f)
            {
                return nx > 0f ? -absScale : absScale;
            }
            return nx + nz > 0f ? -absScale : absScale;
        }

        public static BattleResultSummary BuildBattleSummary(
            int defenderCurrentHp,
            int incHp,
            int chainAttackDamage,
            bool hasChainAttacker,
            bool attackerIsMonster,
            bool dodge,
            bool dodgeSuccess,
            int atkPoint,
            int defPoint,
            string attackerName,
            string defenderName,
            bool willCounterAttack)
        {
            int rawHp = defenderCurrentHp + incHp + (hasChainAttacker ? chainAttackDamage : 0);
            bool isDead = rawHp <= 0;
            int displayHp = rawHp;
            if (displayHp < 0) displayHp = 0;
            if (isDead && attackerIsMonster)
            {
                displayHp = Math.Max(rawHp, 1);
            }

            int totalDelta = incHp + (hasChainAttacker ? chainAttackDamage : 0);
            string atkLabel = string.IsNullOrEmpty(attackerName) ? "攻方" : attackerName;
            string defLabel = string.IsNullOrEmpty(defenderName) ? "守方" : defenderName;

            string text;
            if (dodge && dodgeSuccess)
            {
                text = atkLabel + " → " + defLabel + "：闪避成功";
            }
            else if (isDead && !attackerIsMonster)
            {
                text = atkLabel + " → " + defLabel + "：击倒（" + totalDelta + "）";
            }
            else
            {
                text = atkLabel + "(" + atkPoint + ") → " + defLabel + "(" + defPoint + ")：HP " + totalDelta + " → " + displayHp;
            }

            if (willCounterAttack)
            {
                text += "，进入反击";
            }

            return new BattleResultSummary(displayHp, isDead, totalDelta, text);
        }

        public static string FormatDiceSummary(string playerName, IList<int> vals, int movePoint)
        {
            string name = string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
            if (vals == null || vals.Count == 0)
            {
                return name + " 移动力 " + movePoint;
            }
            if (vals.Count == 1)
            {
                return name + " 掷出 " + vals[0] + "（步数 " + movePoint + "）";
            }
            return name + " 掷出 " + string.Join("+", vals) + "（步数 " + movePoint + "）";
        }
    }
}

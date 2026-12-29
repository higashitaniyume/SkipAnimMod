using Xunit;

namespace SkipAnimMod.Tests
{
    public sealed class SkipAnimRulesTests
    {
        [Fact]
        public void ComputeMovePlan_ForkStop_PreservesRemainingStepsAndDoesNotStopMove()
        {
            MoveSkipPlan plan = SkipAnimRules.ComputeMovePlan(
                startLandId: 10,
                currentFromLandId: 9,
                currentCanStep: 5,
                nodeIds: new[] { 11, 12, 13 },
                isEnd: false,
                destinationNeedStop: false);

            Assert.Equal(13, plan.LastNodeId);
            Assert.Equal(12, plan.NewFromLandId);
            Assert.Equal(2, plan.NewCanStep);
            Assert.False(plan.ShouldStopMove);
            Assert.False(plan.ShouldDeployAndNotify);
        }

        [Fact]
        public void ComputeMovePlan_SingleStep_SetsFromLandToStartLand()
        {
            MoveSkipPlan plan = SkipAnimRules.ComputeMovePlan(
                startLandId: 20,
                currentFromLandId: 19,
                currentCanStep: 3,
                nodeIds: new[] { 21 },
                isEnd: false,
                destinationNeedStop: true);

            Assert.Equal(21, plan.LastNodeId);
            Assert.Equal(20, plan.NewFromLandId);
            Assert.Equal(2, plan.NewCanStep);
            Assert.False(plan.ShouldStopMove);
            Assert.True(plan.ShouldDeployAndNotify);
        }

        [Fact]
        public void ComputeMovePlan_EndTrueOrZeroInitialStep_StopsMoveAndClampsStepToZero()
        {
            MoveSkipPlan plan = SkipAnimRules.ComputeMovePlan(
                startLandId: 1,
                currentFromLandId: 0,
                currentCanStep: 0,
                nodeIds: new[] { 2, 3 },
                isEnd: true,
                destinationNeedStop: false);

            Assert.Equal(3, plan.LastNodeId);
            Assert.Equal(2, plan.NewFromLandId);
            Assert.Equal(0, plan.NewCanStep);
            Assert.True(plan.ShouldStopMove);
            Assert.True(plan.ShouldDeployAndNotify);
        }

        [Fact]
        public void ShouldSkipMove_RespectsReplaySelfHastenTutorialAndReconnect()
        {
            var cfg = new SkipAnimSettings();

            Assert.True(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: true, mapType: 1, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 2, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 10, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: true));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 1, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: false, isSelf: true, nodeCount: 3, hasHastenRoad: false));

            cfg.SkipMoveSelf = false;
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: true, nodeCount: 3, hasHastenRoad: false));
            Assert.True(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: false, nodeCount: 3, hasHastenRoad: false));

            cfg.OnlyInReplay = true;
            Assert.False(SkipAnimRules.ShouldSkipMove(cfg, isReplay: false, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: false, nodeCount: 3, hasHastenRoad: false));
            Assert.True(SkipAnimRules.ShouldSkipMove(cfg, isReplay: true, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: false, nodeCount: 3, hasHastenRoad: false));

            cfg.FallbackOnHastenRoad = false;
            Assert.True(SkipAnimRules.ShouldSkipMove(cfg, isReplay: true, isReconnecting: false, mapType: 1, errId: 0, isDispatch: true, isSelf: false, nodeCount: 3, hasHastenRoad: true));
        }

        [Fact]
        public void ComputeFacingScaleX_MatchesGameRules()
        {
            Assert.Equal(-2f, SkipAnimRules.ComputeFacingScaleX(1f, 0f, 2f));
            Assert.Equal(2f, SkipAnimRules.ComputeFacingScaleX(-1f, 0f, -2f));
            Assert.Equal(-2f, SkipAnimRules.ComputeFacingScaleX(1f, 1f, 2f));
            Assert.Equal(2f, SkipAnimRules.ComputeFacingScaleX(-1f, -1f, -2f));
        }

        [Fact]
        public void BuildBattleSummary_HandlesNormalChainMonsterFloorAndDodge()
        {
            BattleResultSummary kill = SkipAnimRules.BuildBattleSummary(
                defenderCurrentHp: 5, incHp: -4, chainAttackDamage: -3, hasChainAttacker: true,
                attackerIsMonster: false, dodge: false, dodgeSuccess: false,
                atkPoint: 9, defPoint: 5, attackerName: "A", defenderName: "B", willCounterAttack: false);
            Assert.True(kill.IsDead);
            Assert.Equal(0, kill.DisplayHp);
            Assert.Contains("击倒", kill.SummaryText);

            BattleResultSummary monsterHit = SkipAnimRules.BuildBattleSummary(
                defenderCurrentHp: 2, incHp: -5, chainAttackDamage: 0, hasChainAttacker: false,
                attackerIsMonster: true, dodge: false, dodgeSuccess: false,
                atkPoint: 7, defPoint: 2, attackerName: "M", defenderName: "B", willCounterAttack: true);
            Assert.True(monsterHit.IsDead);
            Assert.Equal(1, monsterHit.DisplayHp);
            Assert.Contains("反击", monsterHit.SummaryText);

            BattleResultSummary dodged = SkipAnimRules.BuildBattleSummary(
                defenderCurrentHp: 3, incHp: 0, chainAttackDamage: 0, hasChainAttacker: false,
                attackerIsMonster: false, dodge: true, dodgeSuccess: true,
                atkPoint: 4, defPoint: 5, attackerName: "A", defenderName: "B", willCounterAttack: false);
            Assert.False(dodged.IsDead);
            Assert.Equal(3, dodged.DisplayHp);
            Assert.Contains("闪避成功", dodged.SummaryText);
        }

        [Fact]
        public void CounterAttackTracker_TracksAndPrefersDirectorField()
        {
            var tracker = new CounterAttackTracker();
            tracker.RecordChoice(100L, existFightBack: true);

            // 不同 battleId 不误消费
            Assert.False(tracker.ConsumeForResult(999L, directorCounterAttack: null));
            // 同一 battleId 命中并复位
            Assert.True(tracker.ConsumeForResult(100L, directorCounterAttack: null));
            Assert.False(tracker.ConsumeForResult(100L, directorCounterAttack: null));

            // 若能读取导演私有字段，以游戏权威字段为准
            tracker.RecordChoice(200L, existFightBack: true);
            Assert.False(tracker.ConsumeForResult(200L, directorCounterAttack: false));
            tracker.RecordChoice(201L, existFightBack: false);
            Assert.True(tracker.ConsumeForResult(201L, directorCounterAttack: true));
        }

        [Fact]
        public void FormatDiceSummary_FormatsSingleAndMultipleDice()
        {
            Assert.Equal("A 掷出 5（步数 6）", SkipAnimRules.FormatDiceSummary("A", new[] { 5 }, 6));
            Assert.Equal("A 掷出 3+4（步数 7）", SkipAnimRules.FormatDiceSummary("A", new[] { 3, 4 }, 7));
        }

        [Fact]
        public void SettingsNormalize_ClampsDurations()
        {
            var s = new SkipAnimSettings
            {
                ToggleKey = " F8 ",
                MoveForkHoldMs = -10,
                BattleResultHoldMs = 99999
            }.CloneNormalized();

            Assert.Equal("F8", s.ToggleKey);
            Assert.Equal(0, s.MoveForkHoldMs);
            Assert.Equal(5000, s.BattleResultHoldMs);
        }

        [Fact]
        public void CardBattleIntroDiceRoundAndLandRules_RespectGuards()
        {
            var cfg = new SkipAnimSettings();

            Assert.True(SkipAnimRules.ShouldSkipCardAnim(cfg, false, false, 1, 0, useSkill: false));
            Assert.False(SkipAnimRules.ShouldSkipCardAnim(cfg, false, false, 1, 0, useSkill: true));
            Assert.True(SkipAnimRules.ShouldSkipAbandonCardAnim(cfg, false, false, 1, 0));
            Assert.True(SkipAnimRules.ShouldSkipFightIntro(cfg, false, false, 1, 0, isBattle: true));
            Assert.False(SkipAnimRules.ShouldSkipFightIntro(cfg, false, false, 1, 0, isBattle: false));
            Assert.True(SkipAnimRules.ShouldSkipBattleDice(cfg, false, false, 1, 0));
            Assert.True(SkipAnimRules.ShouldSkipRoundStartWait(cfg, false, false, 1, 0, hasUnpassedPveTutorial: false));
            Assert.False(SkipAnimRules.ShouldSkipRoundStartWait(cfg, false, false, 1, 0, hasUnpassedPveTutorial: true));
            Assert.True(SkipAnimRules.ShouldSkipLandWaits(cfg, false, false, 1, 0));

            Assert.Equal(1, SkipAnimRules.ComputeClampDisplayHp(-3, attackerIsMonster: true));
            Assert.Equal(0, SkipAnimRules.ComputeClampDisplayHp(-3, attackerIsMonster: false));
            Assert.Equal(4, SkipAnimRules.ComputeClampDisplayHp(4, attackerIsMonster: true));

            // CauseOrigin.Types.source 白名单校验（严禁误跳过 Battle=12 / BombDie=10 / Skill=1 / Card=2）
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Destiny, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Divination, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.RoundAward, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.ShopOpen, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.ShopBuy, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.BountyKill, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.BountyDefend, false));
            Assert.True(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Land, isUnsafeLandType: false));
            Assert.False(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Land, isUnsafeLandType: true));
            Assert.False(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.BombDie, false));
            Assert.False(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Battle, false));
            Assert.False(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Skill, false));
            Assert.False(SkipAnimRules.IsSafeAttrPerformSource((int)party.protocol.CauseOrigin.Types.source.Card, false));
        }

        [Fact]
        public void Manifest_DeclaresRequiredPermissionsAndWindowsPlatform()
        {
            var attr = (CesiumLoader.SDK.Manifests.ModManifestAttribute)System.Attribute.GetCustomAttribute(
                typeof(SkipAnimMod.ModEntry).Assembly,
                typeof(CesiumLoader.SDK.Manifests.ModManifestAttribute));

            Assert.NotNull(attr);
            Assert.Equal("动画跳过", attr.Name);
            Assert.Equal("1.0.0", attr.Version);
            Assert.Equal(CesiumLoader.SDK.Manifests.ModPlatform.Windows, attr.Platforms);
            Assert.Equal("4.13.0", attr.SdkVersion);

            var expectedPerms = CesiumLoader.SDK.Manifests.ModPermission.ReadGameState
                              | CesiumLoader.SDK.Manifests.ModPermission.FileWrite
                              | CesiumLoader.SDK.Manifests.ModPermission.ModifyGameState
                              | CesiumLoader.SDK.Manifests.ModPermission.Camera
                              | CesiumLoader.SDK.Manifests.ModPermission.Input
                              | CesiumLoader.SDK.Manifests.ModPermission.UI;
            Assert.Equal(expectedPerms, attr.Permissions);
            Assert.Equal(249, (int)attr.Permissions);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Networking;
using CesiumLoader.SDK.UserInterface;
using Core;
using Core.Camera;
using Core.Net;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using GameLogic;
using GameLogic.Replay;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;

namespace SkipAnimMod
{
    /// <summary>
    /// 通过 RpcCallbackHub.Intercept 接管下行 S2C 演播，使用 ctx.SuppressOriginal() + await next()
    /// 确保 GameEvents 及其他模组只读观察者照常收到消息，同时把游戏原版动画回调替换为瞬间结算。
    /// </summary>
    internal sealed class SkipAnimRuntime : IDisposable
    {
        private const string Tag = "SkipAnim";
        private const int InterceptPriority = -10;
        private const int HitValueAnimMaxWaitMs = 2200;
        private const int ClientReadyMaxWaitMs = 15000;
        private const int HospitalSelfVisualHoldMs = 350;

        private static bool _cameraBlendCacheInit;
        private static FieldInfo _brainField;
        private static PropertyInfo _brainProp;
        private static FieldInfo _blendField;
        private static FieldInfo _blendTimeField;

        private static readonly FieldInfo DirectorCounterAttackField =
            typeof(BattleShowDirector).GetField("COUNTERATTACK", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo DirectorDefendDiceResultField =
            typeof(BattleShowDirector).GetField("defendDiceResult", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo DirectorClearStatusMethod =
            typeof(BattleShowDirector).GetMethod("ClearStatus", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LandHastenNodeIdField =
            typeof(UnitLand).GetField("HastenRoadNodeId", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BattleCurPlayerIdField =
            typeof(BattleLogic).GetField("CurPlayerId", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo FightWinAttackerDataField =
            typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FightWinDefenderDataField =
            typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FightWinAtkCostField =
            typeof(FightWindow).GetField("attackCardCost", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FightWinDefCostField =
            typeof(FightWindow).GetField("defendCardCost", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FightWinBlurTexField =
            typeof(FightWindow).GetField("blurTex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo FightWinCalcAtkMethod =
            typeof(FightWindow).GetMethod("CalculateATK", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo FightWinCalcDefMethod =
            typeof(FightWindow).GetMethod("CalculateDEF", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly CounterAttackTracker _counterTracker = new CounterAttackTracker();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private readonly object _lock = new object();

        private SkipAnimSettings _settings = new SkipAnimSettings();
        private volatile bool _disposed;
        private int _epoch;
        private int _lastDefendDiceResult;
        private long _lastDefendBattleId;
        private bool _hasLastDefendDiceResult;

        public void Install()
        {
            DisposeSubscriptions();
            _disposed = false;

            _subscriptions.Add(RpcCallbackHub.Intercept<MoveS2CRPC, MoveS2C>(
                OnMoveInterceptAsync, InterceptPriority, Tag + "/Move"));
            _subscriptions.Add(RpcCallbackHub.Intercept<UseEffectCardS2CRPC, UseEffectCardS2C>(
                OnUseEffectCardInterceptAsync, InterceptPriority, Tag + "/UseEffectCard"));
            _subscriptions.Add(RpcCallbackHub.Intercept<UseQuickCardS2CRPC, UseQuickCardS2C>(
                OnUseQuickCardInterceptAsync, InterceptPriority, Tag + "/UseQuickCard"));
            _subscriptions.Add(RpcCallbackHub.Intercept<AbandonCardS2CRPC, AbandonCardS2C>(
                OnAbandonCardInterceptAsync, InterceptPriority, Tag + "/AbandonCard"));
            _subscriptions.Add(RpcCallbackHub.Intercept<AskBattleS2CRPC, AskBattleS2C>(
                OnAskBattleInterceptAsync, InterceptPriority, Tag + "/AskBattle"));
            _subscriptions.Add(RpcCallbackHub.Intercept<BattleThrowDiceS2CRPC, BattleThrowDiceS2C>(
                OnBattleThrowDiceInterceptAsync, InterceptPriority, Tag + "/BattleThrowDice"));
            _subscriptions.Add(RpcCallbackHub.Intercept<BattleChoiceS2CRPC, BattleChoiceS2C>(
                OnBattleChoiceInterceptAsync, InterceptPriority, Tag + "/BattleChoice"));
            _subscriptions.Add(RpcCallbackHub.Intercept<BattleS2CRPC, BattleS2C>(
                OnBattleInterceptAsync, InterceptPriority, Tag + "/Battle"));
            _subscriptions.Add(RpcCallbackHub.Intercept<ThrowDiceS2CRPC, ThrowDiceS2C>(
                OnThrowDiceInterceptAsync, InterceptPriority, Tag + "/ThrowDice"));
            _subscriptions.Add(RpcCallbackHub.Intercept<MovePointBuffS2CRPC, MovePointBuffS2C>(
                OnMovePointBuffInterceptAsync, InterceptPriority, Tag + "/MovePointBuff"));
            _subscriptions.Add(RpcCallbackHub.Intercept<ActionStartNotifyS2CRPC, ActionStartNotifyS2C>(
                OnActionStartInterceptAsync, InterceptPriority, Tag + "/ActionStart"));
            _subscriptions.Add(RpcCallbackHub.Intercept<RoundStartS2CRPC, RoundStartS2C>(
                OnRoundStartInterceptAsync, InterceptPriority, Tag + "/RoundStart"));
            _subscriptions.Add(RpcCallbackHub.Intercept<TriggerHospitalS2CRPC, TriggerHospitalS2C>(
                OnTriggerHospitalInterceptAsync, InterceptPriority, Tag + "/Hospital"));
            _subscriptions.Add(RpcCallbackHub.Intercept<MoveAgainS2CRPC, MoveAgainS2C>(
                OnMoveAgainInterceptAsync, InterceptPriority, Tag + "/MoveAgain"));
            _subscriptions.Add(RpcCallbackHub.Intercept<LotteryDrawS2CRPC, LotteryDrawS2C>(
                OnLotteryDrawInterceptAsync, InterceptPriority, Tag + "/LotteryDraw"));
            _subscriptions.Add(RpcCallbackHub.Intercept<PursuitS2CRPC, PursuitS2C>(
                OnPursuitInterceptAsync, InterceptPriority, Tag + "/Pursuit"));
            _subscriptions.Add(RpcCallbackHub.Intercept<UpdateHeroAttrS2CRPC, UpdateHeroAttrS2C>(
                OnUpdateHeroAttrInterceptAsync, InterceptPriority, Tag + "/UpdateHeroAttr"));

            RpcCallbackHub.EnsureAllHooked();
            SdkLog.Write(Tag, "已注册 17 条下行 RPC 跳过拦截器（共享 RpcCallbackHub 单层包装）");
        }

        public void UpdateSettings(SkipAnimSettings settings)
        {
            lock (_lock)
            {
                _settings = (settings ?? new SkipAnimSettings()).CloneNormalized();
            }
        }

        public SkipAnimSettings CurrentSettings
        {
            get
            {
                lock (_lock) return _settings;
            }
        }

        public void ResetMatchState()
        {
            Interlocked.Increment(ref _epoch);
            _counterTracker.Reset();
            lock (_lock)
            {
                _lastDefendDiceResult = 0;
                _lastDefendBattleId = 0L;
                _hasLastDefendDiceResult = false;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            Interlocked.Increment(ref _epoch);
            DisposeSubscriptions();
            _counterTracker.Reset();
        }

        private void DisposeSubscriptions()
        {
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                try { _subscriptions[i]?.Dispose(); }
                catch { }
            }
            _subscriptions.Clear();
        }

        // ---------- 1. 行走跳过 MoveS2C ----------

        private async UniTask OnMoveInterceptAsync(RpcCallbackContext<MoveS2C> ctx, Func<UniTask> next)
        {
            MoveS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !gm.battle.clientFinishReady)
            {
                await next();
                return;
            }

            BattlePlayerData data = gm.battle.GetPlayerDataById(model.PlayerId);
            Character cc = data != null ? data.CharacterInst : null;
            if (cc == null || cc.standLand == null || !SimpleSingletonProvider<LandManager>.hasInstance)
            {
                await next();
                return;
            }

            bool isSelf = gm.account != null && gm.account.IsSelf(model.PlayerId);
            bool hasHasten = cfg.FallbackOnHastenRoad && PathHasHastenRoad(cc.standLand, model.NodeIds);
            if (!SkipAnimRules.ShouldSkipMove(
                    cfg, isReplay, isReconnecting, mapType, ctx.ErrorId,
                    ctx.IsDispatch, isSelf, model.NodeIds != null ? model.NodeIds.Count : 0, hasHasten))
            {
                await next();
                return;
            }

            int lastNodeId = model.NodeIds[model.NodeIds.Count - 1];
            UnitLand destLand = SimpleSingletonProvider<LandManager>.inst.GetLandById(lastNodeId);
            if (destLand == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            int startEpoch = Interlocked.CompareExchange(ref _epoch, 0, 0);
            try
            {
                await ApplyInstantMoveAsync(gm, data, cc, model, destLand, cfg, startEpoch);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "行走跳过执行异常，已尝试兜底落位: " + e.Message);
                TryHardSnapCharacter(gm, cc, destLand, model.End);
            }
        }

        private async UniTask ApplyInstantMoveAsync(
            GameLogicManager gm,
            BattlePlayerData data,
            Character cc,
            MoveS2C model,
            UnitLand destLand,
            SkipAnimSettings cfg,
            int startEpoch)
        {
            SafeHideMoveTips(model.PlayerId);
            gm.tutorial?.TryCloseCampaignTutorial();
            if (SimpleSingletonProvider<MoveArrowManager>.hasInstance)
            {
                SimpleSingletonProvider<MoveArrowManager>.inst.CloseArrow();
            }

            UnitLand startLand = cc.standLand;
            if (startLand != null) startLand.LandCloseFlash();

            gm.battle.DeployPlayers(cc, willMove: true);

            if (!await cc.SwitchCamera()) return;
            if (_disposed || startEpoch != Interlocked.CompareExchange(ref _epoch, 0, 0)) return;

            MoveSkipPlan plan = SkipAnimRules.ComputeMovePlan(
                startLand != null ? startLand.Id : destLand.Id,
                cc.fromLandId,
                cc.canStep,
                model.NodeIds,
                model.End,
                destLand.IsNeedStop());

            SnapCharacterTransformAndFacing(gm, cc, startLand, model.NodeIds, destLand);

            cc.ResetFromLandId(plan.NewFromLandId);
            cc.ResetStandLand(destLand);
            cc.ResetStep(plan.NewCanStep);
            gm.battle.signal.minimapMove.Dispatch(model.PlayerId, destLand.Id);

            if (gm.action != null)
            {
                for (int i = 0; i < model.NodeIds.Count; i++)
                {
                    await gm.action.TryShowMoveSkillEffect(model.PlayerId, model.NodeIds[i]);
                }
            }

            if (plan.ShouldStopMove)
            {
                cc.characterAnimator?.Move(walk: false);
                await cc.StopMove(moveAttr: true);
            }
            else if (!(cc.showComponent is IMoveAnimRule moveAnimRule) || moveAnimRule.ShouldStopMoveAnim())
            {
                cc.characterAnimator?.Move(walk: false);
            }

            if (plan.ShouldDeployAndNotify)
            {
                gm.battle.DeployPlayers(cc, willMove: false);
                if (data.characterType == CharacterType.Hero)
                {
                    gm.battle.signal.showLandTip.Dispatch(destLand.Id);
                    PlayStopLandVoice(gm, data.player.Id, destLand.LandType);
                }
                cc.ShowWalkDirections(null);
                destLand.LandShowFlash();
            }
            else if (destLand.IsSelectedDir())
            {
                cc.ShowWalkDirections(null);
                if (cfg.MoveForkHoldMs > 0)
                {
                    await HoldUtcAsync(cfg.MoveForkHoldMs, startEpoch);
                }
            }
        }

        // ---------- 2. 出牌与弃牌动画跳过 ----------

        private async UniTask OnUseEffectCardInterceptAsync(RpcCallbackContext<UseEffectCardS2C> ctx, Func<UniTask> next)
        {
            UseEffectCardS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipCardAnim(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId, model.UseSkill))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                gm.card?.signal.cancelUse.Dispatch();
                if (model.CardId != 0)
                {
                    BattlePlayerData playerData = gm.battle.GetPlayerDataById(model.PlayerId);
                    if (playerData != null)
                    {
                        if (playerData.Property.cardUseData.TryGetValue(model.CardId, out int usedCount))
                        {
                            playerData.Property.cardUseData[model.CardId] = usedCount + 1;
                        }
                        else
                        {
                            playerData.Property.cardUseData[model.CardId] = 1;
                        }
                    }

                    // 调头卡（Card_20011）的 CardCallBack 内含状态变更，必须保留。
                    if (model.CardId == 20011 && playerData?.CharacterInst != null)
                    {
                        playerData.CharacterInst.ResetFromLandId(-1);
                        playerData.CharacterInst.ShowWalkDirections(null);
                    }
                }

                if (SimpleSingletonProvider<UIManager>.hasInstance
                    && SimpleSingletonProvider<UIManager>.inst.cardWindow != null
                    && SimpleSingletonProvider<UIManager>.inst.cardWindow.isShowing)
                {
                    SimpleSingletonProvider<UIManager>.inst.cardWindow.OnCloseWin();
                }
                SafeHideThinkingTip(model.PlayerId);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "效果牌动画跳过异常: " + e.Message);
            }
        }

        private async UniTask OnUseQuickCardInterceptAsync(RpcCallbackContext<UseQuickCardS2C> ctx, Func<UniTask> next)
        {
            UseQuickCardS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipCardAnim(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId, useSkill: false))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                gm.card?.signal.cancelUse.Dispatch();
                if (SimpleSingletonProvider<UIManager>.hasInstance
                    && SimpleSingletonProvider<UIManager>.inst.cardWindow != null
                    && SimpleSingletonProvider<UIManager>.inst.cardWindow.isShowing)
                {
                    SimpleSingletonProvider<UIManager>.inst.cardWindow.OnCloseWin();
                }
                SafeHideThinkingTip(model.PlayerId);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "快速/反制牌动画跳过异常: " + e.Message);
            }
        }

        private async UniTask OnAbandonCardInterceptAsync(RpcCallbackContext<AbandonCardS2C> ctx, Func<UniTask> next)
        {
            AbandonCardS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out _, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipAbandonCardAnim(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    SimpleSingletonProvider<UIManager>.inst.loseCard.HideImmediately();
                }
                SafeHideThinkingTip(model.PlayerId);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "弃牌特效跳过异常: " + e.Message);
            }
        }

        // ---------- 3. 开战过场视频跳过 AskBattleS2C ----------

        private async UniTask OnAskBattleInterceptAsync(RpcCallbackContext<AskBattleS2C> ctx, Func<UniTask> next)
        {
            AskBattleS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipFightIntro(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId, model.IsBattle))
            {
                await next();
                return;
            }

            BattleShowDirector director = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
            FightWindow fightWin = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst.Fight : null;
            BattlePlayerData atkData = gm.battle.GetPlayerDataById(model.PlayerId);
            BattlePlayerData defData = gm.battle.GetPlayerDataById(model.AskPlayerId);
            if (director == null || fightWin == null || atkData == null || defData == null
                || FightWinAttackerDataField == null || FightWinDefenderDataField == null
                || FightWinCalcAtkMethod == null || FightWinCalcDefMethod == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                gm.card?.signal.recycleCard.Dispatch();
                if (!fightWin.isShowing)
                {
                    await fightWin.ShowWin();
                }

                UIFightWindow win = fightWin.contentPane as UIFightWindow;
                if (win == null) return;

                win.step.selectedIndex = 0;
                win.btn_Dodge.visible = true;
                win.btn_Defend.visible = true;
                win.com_Card.btn_FinishPkCard.visible = true;
                win.com_Card.com_CostLabel.visible = true;
                win.loader_FightShow.visible = false;
                win.com_Show.loader_Movie.visible = false;

                FightWinAtkCostField?.SetValue(fightWin, 0);
                FightWinDefCostField?.SetValue(fightWin, 0);
                FightWinAttackerDataField.SetValue(fightWin, atkData);
                FightWinDefenderDataField.SetValue(fightWin, defData);

                long selfId = gm.account != null ? gm.account.GetPlayerID() : 0L;
                win.playerState.selectedIndex = model.PlayerId == selfId ? 0 : (model.AskPlayerId == selfId ? 1 : 2);
                win.step.selectedIndex = 2;

                gm.fight.signal.readyFight.Dispatch(t1: true, UIPanelType.None);
                director.ActiveBattlePlatform(model.PlayerId, model.AskPlayerId);
                ResetFightActorUiState(director);
                Texture2D blurTex = FightWinBlurTexField?.GetValue(fightWin) as Texture2D;
                director.battlePlatform?.SetCurrentFightBackGroundBlurBg(blurTex);
                await director.SyncBuffEffect();

                int atkVal = atkData.Property.ATK.Value;
                int defVal = defData.Property.DEF.Value;
                FightWinCalcAtkMethod.Invoke(fightWin, new object[] { model.PlayerId, atkVal, atkVal, null });
                FightWinCalcDefMethod.Invoke(fightWin, new object[] { model.AskPlayerId, defVal, defVal, null });
                gm.campaign?.campaignData?.TriggerFirstFight();
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "开战视频跳过异常: " + e.Message);
            }
        }

        // ---------- 4. 战斗投骰与靠近跳过 BattleThrowDiceS2C / BattleChoiceS2C ----------

        private async UniTask OnBattleThrowDiceInterceptAsync(RpcCallbackContext<BattleThrowDiceS2C> ctx, Func<UniTask> next)
        {
            BattleThrowDiceS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipBattleDice(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            BattleShowDirector director = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
            UIFight_PlayerInfo atkUI = director?.attacker?._UI;
            if (atkUI == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                gm.battle.PlayVoice(HeroVoiceType.ATK, model.PlayerId);
                atkUI.RefreshPoint_Attacker(1, model.Val);
                UIFight_Com_Point comPoint = atkUI.com_Attack?.com_Point;
                if (comPoint != null)
                {
                    comPoint.aMovie_Dice.playing = false;
                    if (model.Val >= 1 && model.Val <= 6)
                    {
                        comPoint.aMovie_Dice.SetPlaySettings(0, -1, 1, model.Val - 1);
                    }
                    comPoint.ShowDiceEffect.Stop();
                    comPoint.Image_DiceEffect.visible = false;
                    comPoint.group_Point.visible = true;
                }
                gm.fight.signal.dodgeShow.Dispatch(model.Val);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "攻击投骰跳过异常: " + e.Message);
            }
        }

        private async UniTask OnBattleChoiceInterceptAsync(RpcCallbackContext<BattleChoiceS2C> ctx, Func<UniTask> next)
        {
            BattleChoiceS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (ctx.ErrorId == 0 && model != null)
            {
                long battleId = 0L;
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    BattleFightData fd = SimpleSingletonProvider<GameLogicManager>.inst.fight?.battleFightData;
                    if (fd != null) battleId = fd.battleId;
                }
                _counterTracker.RecordChoice(battleId, model.ExistFightBack);
                lock (_lock)
                {
                    _lastDefendBattleId = battleId;
                    _lastDefendDiceResult = model.Val;
                    _hasLastDefendDiceResult = true;
                }
            }

            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipBattleDice(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            BattleShowDirector director = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
            FightWindow fightWin = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst.Fight : null;
            if (director?.attacker?._UI == null || director.victim?._UI == null || fightWin == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                gm.battle.PlayVoice(HeroVoiceType.DEF, model.PlayerId);
                fightWin.ShowChoiceResult(model.Dodge);

                // 同步游戏私有字段 COUNTERATTACK 与 defendDiceResult，确保反击判定与原版一致
                TrySetPrivateField(director, DirectorCounterAttackField, model.ExistFightBack);
                TrySetPrivateField(director, DirectorDefendDiceResultField, model.Val);

                director.attacker._UI.DestroyAttackMaxPointEffect();
                if (model.Dodge)
                {
                    director.victim._UI.RefreshState_Dodge(0);
                }
                else
                {
                    director.victim._UI.RefreshPoint_Defender(0, model.Val);
                }

                if (director.attacker._UI.com_Attack != null)
                {
                    director.attacker._UI.com_Attack.showPoint.selectedIndex = 2;
                    director.attacker._UI.com_Attack.ShowUp.selectedIndex = 1;
                }
                if (director.victim._UI.com_Defend != null)
                {
                    director.victim._UI.com_Defend.ShowUp.selectedIndex = 1;
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "防御投骰/靠近动画跳过异常: " + e.Message);
            }
        }

        // ---------- 5. 战斗结算跳过 BattleS2C（保留扣血飘字动画） ----------

        private async UniTask OnBattleInterceptAsync(RpcCallbackContext<BattleS2C> ctx, Func<UniTask> next)
        {
            BattleS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || model.Battle == null)
            {
                await next();
                return;
            }

            if (!SkipAnimRules.ShouldSkipBattleResult(
                    cfg, isReplay, isReconnecting, mapType, ctx.ErrorId,
                    model.Battle.IsEnd, gm.fight?.battleFightData != null && gm.fight.battleFightData.isReConnect))
            {
                await next();
                return;
            }

            BattleShowDirector director = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
            FightWindow fightWin = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst.Fight : null;
            if (director == null || fightWin == null || model.Battle.Attacker == null || model.Battle.Defender == null)
            {
                await next();
                return;
            }

            BattlePlayerData atkData = gm.battle.GetPlayerDataById(model.Battle.Attacker.PlayerId);
            BattlePlayerData defData = gm.battle.GetPlayerDataById(model.Battle.Defender.PlayerId);
            if (atkData == null || defData == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            int startEpoch = Interlocked.CompareExchange(ref _epoch, 0, 0);
            try
            {
                await ApplyInstantBattleResultAsync(gm, director, fightWin, model, atkData, defData, cfg, startEpoch);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "战斗结算跳过异常，尝试安全收尾: " + e.Message);
                TryFallbackCloseBattle(director, fightWin, model.Battle.BattleId);
            }
        }

        private async UniTask ApplyInstantBattleResultAsync(
            GameLogicManager gm,
            BattleShowDirector director,
            FightWindow fightWin,
            BattleS2C model,
            BattlePlayerData atkData,
            BattlePlayerData defData,
            SkipAnimSettings cfg,
            int startEpoch)
        {
            gm.fight.UpdateFightData(model.Battle);
            BattleFightData fightData = gm.fight.battleFightData;
            BattleRole atkRole = fightData.attackerInfo;
            BattleRole defRole = fightData.defenderInfo;

            bool? directorCounter = TryReadPrivateBool(director, DirectorCounterAttackField);
            bool isCounterAttack = _counterTracker.ConsumeForResult(fightData.battleId, directorCounter);

            int defendDiceResult = ReadDefendDiceResult(director, fightData.battleId, defRole.Point);
            bool dodgeSuccess = atkRole.Point == 6 ? defendDiceResult == 6 : atkRole.Point < defendDiceResult;
            bool hasChain = defRole.ChainAttacker != 0L;
            bool attackerIsMonster = atkData.characterType == CharacterType.Monster;
            int initialHp = defData.Property.HP.Value;

            BattleResultSummary summary = SkipAnimRules.BuildBattleSummary(
                initialHp,
                defRole.IncHp,
                defRole.ChainAttackDamage,
                hasChain,
                attackerIsMonster,
                defRole.Dodge,
                dodgeSuccess,
                atkRole.Atk,
                defRole.Dodge ? defendDiceResult : defRole.Def,
                GetDisplayName(atkData),
                GetDisplayName(defData),
                isCounterAttack);

            if (director.attacker?._UI != null)
            {
                director.attacker._UI.RefreshPoint_Attacker(2, atkRole.Atk);
                if (director.attacker._UI.com_Attack != null)
                {
                    director.attacker._UI.com_Attack.showPoint.selectedIndex = 2;
                }
            }
            if (director.victim?._UI != null)
            {
                if (defRole.Dodge)
                {
                    director.victim._UI.RefreshPoint_Defender(2, defendDiceResult, _dodge: true);
                    if (director.victim._UI.com_Defend != null)
                    {
                        director.victim._UI.com_Defend.showResult.selectedIndex = dodgeSuccess ? 1 : 2;
                    }
                }
                else
                {
                    director.victim._UI.RefreshPoint_Defender(2, defRole.Def);
                }
            }

            fightWin.HideFightValue();

            // 保留最后攻击扣了多少滴血的飘字动画（DamgeFloat / HugeDamage）
            UIFight_PlayerInfo victimUI = director.victim?._UI;
            if (cfg.KeepBattleHitValueAnim && victimUI != null)
            {
                int hpAfterMain = SkipAnimRules.ComputeClampDisplayHp(initialHp + defRole.IncHp, attackerIsMonster);
                if (defRole.IncHp != 0)
                {
                    StopHitValueTransitions(victimUI);
                    victimUI.RefreshLife(hpAfterMain);
                    victimUI.ShowHitValue(defRole.IncHp);
                    await WaitHitValueTransitionAsync(victimUI, startEpoch);
                }
                else
                {
                    victimUI.RefreshLife(hpAfterMain);
                }

                if (_disposed || startEpoch != Interlocked.CompareExchange(ref _epoch, 0, 0)) return;

                if (hasChain && defRole.ChainAttackDamage != 0)
                {
                    StopHitValueTransitions(victimUI);
                    victimUI.RefreshLife(summary.DisplayHp);
                    victimUI.ShowHitValue(defRole.ChainAttackDamage);
                    await WaitHitValueTransitionAsync(victimUI, startEpoch);
                }
                else
                {
                    victimUI.RefreshLife(summary.DisplayHp);
                }
            }
            else if (victimUI != null)
            {
                victimUI.RefreshLife(summary.DisplayHp);
            }

            if (_disposed || startEpoch != Interlocked.CompareExchange(ref _epoch, 0, 0)) return;

            fightWin.ShowResultTip(summary.IsDead);
            gm.fight.fightType = FightType.FIGHT_RESULT;

            if (cfg.ShowResultToast)
            {
                UiService.Notify(summary.SummaryText, UiNotificationLevel.Info, 2.2f);
            }

            if (cfg.BattleResultHoldMs > 0)
            {
                await HoldUtcAsync(cfg.BattleResultHoldMs, startEpoch);
            }

            if (_disposed || startEpoch != Interlocked.CompareExchange(ref _epoch, 0, 0)) return;

            if (isCounterAttack)
            {
                InvokeDirectorClearStatus(director);
            }
            else
            {
                director.CloseBattlePlatform();
                if (fightWin.isShowing) fightWin.HideImmediately();
                TryResetCameraBlendTime();
            }
        }

        private async UniTask WaitHitValueTransitionAsync(UIFight_PlayerInfo victimUI, int startEpoch)
        {
            UIFight_Com_Defenser def = victimUI?.com_Defend;
            if (def == null) return;

            // 先等 1 帧让 FairyGUI Transition 进入 playing 状态
            try { await UniTask.Yield(PlayerLoopTiming.Update); }
            catch { return; }

            DateTime deadlineUtc = DateTime.UtcNow.AddMilliseconds(HitValueAnimMaxWaitMs);
            while (!_disposed && startEpoch == Interlocked.CompareExchange(ref _epoch, 0, 0))
            {
                bool playing = false;
                try
                {
                    playing = (def.HugeDamage != null && def.HugeDamage.playing)
                           || (def.DamgeFloat != null && def.DamgeFloat.playing);
                }
                catch { break; }

                if (!playing) break;
                if (DateTime.UtcNow >= deadlineUtc) break;

                try { await UniTask.Delay(30, ignoreTimeScale: true); }
                catch { break; }
            }
        }

        // ---------- 6. 移动掷骰 ThrowDiceS2C ----------

        private async UniTask OnThrowDiceInterceptAsync(RpcCallbackContext<ThrowDiceS2C> ctx, Func<UniTask> next)
        {
            ThrowDiceS2C data = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || data == null
                || !SkipAnimRules.ShouldSkipMoveDice(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId, data.Vals != null ? data.Vals.Count : 0))
            {
                await next();
                return;
            }

            BattlePlayerData movePlayer = gm.battle.GetPlayerDataById(data.PlayerId);
            if (movePlayer == null || movePlayer.CharacterInst == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                SafeHideThinkingTip(data.PlayerId);
                gm.battle.ResetCurPlayerState(data.PlayerId);
                movePlayer.CharacterInst.ResetStep(data.MovePoint);
                await movePlayer.CharacterInst.SwitchCamera();
                gm.battle.signal.ThrowDice.Dispatch(data.PlayerId, data.Vals.Sum(), data.MovePoint, data.IsControlMovePoint);
                gm.battle.PlayVoice(HeroVoiceType.MOVE, data.PlayerId);
                if (cfg.ShowResultToast)
                {
                    UiService.Notify(
                        SkipAnimRules.FormatDiceSummary(GetDisplayName(movePlayer), data.Vals, data.MovePoint),
                        UiNotificationLevel.Info,
                        1.8f);
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "掷骰跳过异常: " + e.Message);
            }
        }

        // ---------- 7. 移动力 Buff 等待 MovePointBuffS2C ----------

        private async UniTask OnMovePointBuffInterceptAsync(RpcCallbackContext<MovePointBuffS2C> ctx, Func<UniTask> next)
        {
            MovePointBuffS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipBuffWait(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                BattlePlayerData playerData = gm.battle.GetPlayerDataById(model.PlayerId);
                if (playerData?.CharacterInst != null && model.MovePoint != 0)
                {
                    playerData.CharacterInst.signal.attrChange.Dispatch((0, 0, model.MovePoint, 6), "");
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "移动力 Buff 等待跳过异常: " + e.Message);
            }
        }

        // ---------- 8. 回合开始等待 ActionStartNotifyS2C ----------

        private async UniTask OnActionStartInterceptAsync(RpcCallbackContext<ActionStartNotifyS2C> ctx, Func<UniTask> next)
        {
            ActionStartNotifyS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipActionStartWait(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            BattlePlayerData data = gm.battle.GetPlayerDataById(model.PlayerId);
            if (data == null || data.CharacterInst == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                TrySetBattleCurPlayerId(gm.battle, model.PlayerId);
                gm.action?.signal.notifyAllPlayer.Dispatch(model.PlayerId);
                if ((gm.account != null && gm.account.IsSelf(model.PlayerId))
                    || (gm.watch != null && gm.watch.SubscribePlayerId.Value == model.PlayerId))
                {
                    if (SimpleSingletonProvider<CameraManager>.hasInstance)
                    {
                        SimpleSingletonProvider<CameraManager>.inst.CancelFreeStatus();
                    }
                }

                await data.CharacterInst.SwitchCamera();
                gm.tutorial?.TryStartTutorialSkill().Forget();
                data.CharacterInst.characterAnimator?.Hospitalized(model.IsHospital);

                if (gm.account != null && gm.account.IsSelf(model.PlayerId) && SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    SimpleSingletonProvider<UIManager>.inst.tips.ShowSingleStart(data.player.Slot);
                    GameSettings.PlayTipsVibrate();
                }

                if (model.IsHospital)
                {
                    SafeHideThinkingTip(model.PlayerId);
                    if (cfg.ShowResultToast)
                    {
                        UiService.Notify(GetDisplayName(data) + " 住院跳过本回合", UiNotificationLevel.Info, 1.5f);
                    }
                }
                else if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    int slotIndex = data.characterType == CharacterType.Hero ? data.player.Slot : 4;
                    SimpleSingletonProvider<UIManager>.inst.tips.ShowRoundStartTip(GetDisplayName(data), slotIndex, 0.5f).Forget();
                }

                if (!model.IsDie && data.CharacterInst.characterAnimator != null)
                {
                    await data.CharacterInst.characterAnimator.Die(die: false);
                }

                if (gm.watch != null && gm.watch.PlayerIsWatcher() && gm.watch.IsFollow.Value && data.characterType == CharacterType.Hero)
                {
                    gm.watch.UpdateSubscribePlayer(model.PlayerId);
                }

                if (data.CharacterInst.showComponent is IActionStartNotify actionStartNotify)
                {
                    actionStartNotify.ActionStartNotify();
                }

                gm.battle.BattleBGM?.PlayBattleBGM(data.player.Id);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "回合开始等待跳过异常: " + e.Message);
            }
        }

        // ---------- 9. 大回合开始弹窗等待跳过 RoundStartS2C ----------

        private async UniTask OnRoundStartInterceptAsync(RpcCallbackContext<RoundStartS2C> ctx, Func<UniTask> next)
        {
            RoundStartS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null)
            {
                await next();
                return;
            }

            RoomInfo curRoom = gm.room.curRoomInfo;
            bool hasUnpassedPveTutorial = model.Round == 1
                && curRoom != null
                && BattleConfig.IsPVE(curRoom.MapType)
                && gm.account != null
                && !gm.account.IsPassMap(curRoom.MapId);

            if (!SkipAnimRules.ShouldSkipRoundStartWait(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId, hasUnpassedPveTutorial))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            int startEpoch = Interlocked.CompareExchange(ref _epoch, 0, 0);
            try
            {
                gm.battle.UpdateRoundAwardPreview(model.Gold, model.CardNum);
                if (!gm.battle.clientFinishReady)
                {
                    if (!await WaitClientReadyAsync(gm, startEpoch)) return;
                }

                BattlePlayerData selfData = gm.battle.GetSelfPlayerData();
                if (selfData == null || selfData.CharacterInst == null
                    || (selfData.player.Id != model.PlayerId && gm.watch != null && gm.watch.PlayerIsWatcher()))
                {
                    return;
                }

                selfData.Property.cardUseTimes.JustSetValue(0);
                selfData.Property.OnCardCountChanged(model.UseCardMaxNum);

                foreach (HeroSkillCds playerSkillCd in model.PlayerSkillCds)
                {
                    BattlePlayerData pd = gm.battle.GetPlayerDataById(playerSkillCd.PlayerId);
                    if (pd?.CharacterInst != null)
                    {
                        pd.CharacterInst.UpdateActiveSkillCD(playerSkillCd.SkillCds);
                    }
                }

                curRoom?.UpdateRound(model.Round);
                gm.campaign?.campaignData?.TriggerRound();
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "大回合开始等待跳过异常: " + e.Message);
            }
        }

        // ---------- 10. 地块纯等待与追击传送过场跳过 ----------

        private async UniTask OnTriggerHospitalInterceptAsync(RpcCallbackContext<TriggerHospitalS2C> ctx, Func<UniTask> next)
        {
            TriggerHospitalS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipLandWaits(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            int startEpoch = Interlocked.CompareExchange(ref _epoch, 0, 0);
            try
            {
                gm.land.InHospital = model.InHospital;
                bool isSelf = gm.account != null && gm.account.IsSelf(model.PlayerId);
                if (isSelf && SimpleSingletonProvider<UIManager>.hasInstance && SimpleSingletonProvider<UIManager>.inst.landHospital != null)
                {
                    SimpleSingletonProvider<UIManager>.inst.landHospital.SwitchCheckingView(model.InHospital);
                    if (!cfg.ShowResultToast)
                    {
                        await HoldUtcAsync(HospitalSelfVisualHoldMs, startEpoch);
                        if (_disposed || startEpoch != Interlocked.CompareExchange(ref _epoch, 0, 0)) return;
                    }
                    SimpleSingletonProvider<UIManager>.inst.landHospital.HideImmediately();
                }
                SafeHideThinkingTip(model.PlayerId);
                if (cfg.ShowResultToast)
                {
                    BattlePlayerData pd = gm.battle.GetPlayerDataById(model.PlayerId);
                    UiService.Notify(GetDisplayName(pd) + (model.InHospital ? "：进入住院" : "：住院判定通过"), UiNotificationLevel.Info, 1.5f);
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "住院判定等待跳过异常: " + e.Message);
            }
        }

        private async UniTask OnMoveAgainInterceptAsync(RpcCallbackContext<MoveAgainS2C> ctx, Func<UniTask> next)
        {
            MoveAgainS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipLandWaits(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            BattlePlayerData pd = gm.battle.GetPlayerDataById(model.PlayerId);
            Character cc = pd?.CharacterInst;
            if (cc == null)
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                cc.ResetStep(model.MovePoint);
                if (await cc.SwitchCamera())
                {
                    gm.battle.signal.ThrowDice.Dispatch(model.PlayerId, model.MovePoint, model.MovePoint, t4: false);
                    if (SimpleSingletonProvider<RoadLineManager>.hasInstance)
                    {
                        await SimpleSingletonProvider<RoadLineManager>.inst.GeneratePath(cc, model.MovePoint);
                    }
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "再动格等待跳过异常: " + e.Message);
            }
        }

        private async UniTask OnLotteryDrawInterceptAsync(RpcCallbackContext<LotteryDrawS2C> ctx, Func<UniTask> next)
        {
            LotteryDrawS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipLandWaits(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    await (await SimpleSingletonProvider<UIManager>.inst.landLottery.ShowLand(2))
                        .RefreshLotteryResultWin(model.PlayerIds, model.Val, model.AwardGold);
                }
                gm.battle.CLearLottery();
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "彩票提示跳过异常: " + e.Message);
            }
        }

        private async UniTask OnPursuitInterceptAsync(RpcCallbackContext<PursuitS2C> ctx, Func<UniTask> next)
        {
            PursuitS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || !SkipAnimRules.ShouldSkipLandWaits(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                if (gm.account != null && gm.account.IsSelf(model.PlayerId))
                {
                    if (SimpleSingletonProvider<UIManager>.hasInstance)
                    {
                        SimpleSingletonProvider<UIManager>.inst.landPursuit.HideImmediately();
                    }
                }
                else
                {
                    SafeHideThinkingTip(model.PlayerId);
                }

                if (!model.Exit)
                {
                    BattlePlayerData pd = gm.battle.GetPlayerDataById(model.PlayerId);
                    if (pd?.CharacterInst != null)
                    {
                        gm.battle.DeployPlayers(pd.CharacterInst, willMove: false);
                        await pd.CharacterInst.SwitchCamera();
                        pd.CharacterInst.SendCharacter(model.NodeId, model.FrontIds);
                        gm.battle.DeployPlayers(pd.CharacterInst, willMove: false);
                    }
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "追击传送过场跳过异常: " + e.Message);
            }
        }

        // ---------- 11. 可选：属性演出 Perform 白名单跳过 UpdateHeroAttrS2C ----------

        private async UniTask OnUpdateHeroAttrInterceptAsync(RpcCallbackContext<UpdateHeroAttrS2C> ctx, Func<UniTask> next)
        {
            UpdateHeroAttrS2C model = ctx.Model;
            SkipAnimSettings cfg = CurrentSettings;
            if (!cfg.SkipAttrPerform
                || !TryGetBattleContext(out GameLogicManager gm, out bool isReplay, out bool isReconnecting, out int mapType)
                || model == null
                || model.Cause == null
                || !SkipAnimRules.CanSkipInContext(cfg, isReplay, isReconnecting, mapType, ctx.ErrorId))
            {
                await next();
                return;
            }

            bool isUnsafeLandType = false;
            if (model.Cause.S == CauseOrigin.Types.source.Land)
            {
                if (!SimpleSingletonProvider<LandManager>.hasInstance)
                {
                    await next();
                    return;
                }
                UnitLand land = SimpleSingletonProvider<LandManager>.inst.GetLandById(Convert.ToInt32(model.Cause.Id));
                if (land == null
                    || land.LandType == LandType.Portal
                    || land.LandType == LandType.Jump
                    || land.LandType == LandType.Gimmick
                    || land.LandType == LandType.Battery)
                {
                    isUnsafeLandType = true;
                }
            }

            if (!SkipAnimRules.IsSafeAttrPerformSource((int)model.Cause.S, isUnsafeLandType))
            {
                await next();
                return;
            }

            ctx.SuppressOriginal();
            await next();

            try
            {
                await gm.battle.UpdateAllHeroAttr(model.EffectDatas);
            }
            catch (Exception e)
            {
                SdkLog.Warn(Tag, "属性演出跳过异常: " + e.Message);
            }
        }

        // ---------- 辅助方法（ECall 隔离 & 兜底） ----------

        private static bool PathHasHastenRoad(UnitLand startLand, IList<int> nodeIds)
        {
            if (LandHastenNodeIdField == null || startLand == null || nodeIds == null || nodeIds.Count == 0)
            {
                return false;
            }
            if (!SimpleSingletonProvider<LandManager>.hasInstance) return false;
            LandManager landMgr = SimpleSingletonProvider<LandManager>.inst;

            UnitLand cur = startLand;
            for (int i = 0; i < nodeIds.Count; i++)
            {
                int nextId = nodeIds[i];
                try
                {
                    object raw = LandHastenNodeIdField.GetValue(cur);
                    if (raw is int hastenId && hastenId == nextId) return true;
                }
                catch { }
                cur = landMgr.GetLandById(nextId);
                if (cur == null) break;
            }
            return false;
        }

        private static bool TryGetBattleContext(
            out GameLogicManager gm,
            out bool isReplay,
            out bool isReconnecting,
            out int mapType)
        {
            gm = null;
            isReplay = false;
            isReconnecting = false;
            mapType = 0;

            if (!SimpleSingletonProvider<SceneManager>.hasInstance
                || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle)
            {
                return false;
            }
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;

            gm = SimpleSingletonProvider<GameLogicManager>.inst;
            if (gm.battle == null || gm.room?.roomController == null || gm.room.roomController.roomStateType != RoomStateType.RUNNING)
            {
                return false;
            }

            isReconnecting = gm.connectRoomId != 0L;
            RoomInfo room = gm.room.curRoomInfo;
            if (room != null) mapType = room.MapType;

            ReplaySession replaySession = gm.replay?.Session;
            isReplay = replaySession != null && replaySession.IsReplay;
            return true;
        }

        private int ReadDefendDiceResult(BattleShowDirector director, long battleId, int fallbackPoint)
        {
            bool hasCached;
            int cachedVal;
            lock (_lock)
            {
                hasCached = _hasLastDefendDiceResult && _lastDefendBattleId == battleId;
                cachedVal = _lastDefendDiceResult;
            }

            if (DirectorDefendDiceResultField != null && director != null)
            {
                try
                {
                    object raw = DirectorDefendDiceResultField.GetValue(director);
                    // 允许合法 0 点：仅在“非 0”或“已记录到本场防御选择”时采用导演私有字段。
                    if (raw is int v && (v != 0 || hasCached)) return v;
                }
                catch { }
            }
            if (hasCached) return cachedVal;
            return fallbackPoint;
        }

        private async UniTask<bool> WaitClientReadyAsync(GameLogicManager gm, int startEpoch)
        {
            DateTime deadlineUtc = DateTime.UtcNow.AddMilliseconds(ClientReadyMaxWaitMs);
            while (!_disposed && startEpoch == Interlocked.CompareExchange(ref _epoch, 0, 0))
            {
                if (!SimpleSingletonProvider<SceneManager>.hasInstance
                    || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle)
                {
                    return false;
                }
                if (gm.battle != null && gm.battle.clientFinishReady) return true;
                if (DateTime.UtcNow >= deadlineUtc) return false;
                try { await UniTask.Delay(40, ignoreTimeScale: true); }
                catch { return false; }
            }
            return false;
        }

        private static void StopHitValueTransitions(UIFight_PlayerInfo victimUI)
        {
            UIFight_Com_Defenser def = victimUI?.com_Defend;
            if (def == null) return;
            try
            {
                if (def.HugeDamage != null && def.HugeDamage.playing) def.HugeDamage.Stop();
                if (def.DamgeFloat != null && def.DamgeFloat.playing) def.DamgeFloat.Stop();
            }
            catch { }
        }

        private static void ResetFightActorUiState(BattleShowDirector director)
        {
            try
            {
                if (director?.attacker?._UI?.com_Attack != null)
                {
                    director.attacker._UI.com_Attack.showReady.selectedIndex = 0;
                    director.attacker._UI.com_Attack.showPoint.selectedIndex = 0;
                }
                if (director?.victim?._UI?.com_Defend != null)
                {
                    director.victim._UI.com_Defend.showReady.selectedIndex = 0;
                    director.victim._UI.com_Defend.showResult.selectedIndex = 0;
                    director.victim._UI.com_Defend.showPoint.selectedIndex = 0;
                }
            }
            catch { }
        }

        private static bool? TryReadPrivateBool(object target, FieldInfo field)
        {
            if (target == null || field == null) return null;
            try
            {
                object raw = field.GetValue(target);
                return raw is bool b ? (bool?)b : null;
            }
            catch { return null; }
        }

        private static void TrySetPrivateField(object target, FieldInfo field, object value)
        {
            if (target == null || field == null) return;
            try { field.SetValue(target, value); }
            catch { }
        }

        private async UniTask HoldUtcAsync(int durationMs, int startEpoch)
        {
            DateTime deadlineUtc = DateTime.UtcNow.AddMilliseconds(durationMs);
            while (!_disposed && startEpoch == Interlocked.CompareExchange(ref _epoch, 0, 0))
            {
                double remainMs = (deadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                if (remainMs <= 0) break;
                int step = remainMs > 40 ? 40 : (int)Math.Ceiling(remainMs);
                try { await UniTask.Delay(step, ignoreTimeScale: true); }
                catch { break; }
            }
        }

        private static void PlayStopLandVoice(GameLogicManager gm, long playerId, LandType landType)
        {
            if (landType == LandType.Shop || landType == LandType.Pveshop)
            {
                gm.battle.PlayVoice(HeroVoiceType.SHOP, playerId);
            }
            else if (landType == LandType.Event || landType == LandType.Destiny || landType == LandType.Divination)
            {
                gm.battle.PlayVoice(HeroVoiceType.EVENT, playerId);
            }
        }

        private static string GetDisplayName(BattlePlayerData data)
        {
            if (data?.player == null) return "";
            if (data.characterType == CharacterType.Hero) return data.player.GetNick();
            return CharacterHandle.GetCharacterName(data.player.Hero.HeroId);
        }

        private static void SafeHideMoveTips(long playerId)
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            SimpleSingletonProvider<UIManager>.inst.tips.HideTopTip();
            SimpleSingletonProvider<UIManager>.inst.tips.HideThinkingTip(playerId);
        }

        private static void SafeHideThinkingTip(long playerId)
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            SimpleSingletonProvider<UIManager>.inst.tips.HideThinkingTip(playerId);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SnapCharacterTransformAndFacing(
            GameLogicManager gm,
            Character cc,
            UnitLand startLand,
            IList<int> nodeIds,
            UnitLand destLand)
        {
            if (cc == null || destLand == null) return;
            float y = gm.battle.mapCharacterOffsetHeight;
            cc.transform.position = new Vector3(destLand.X, y, destLand.Z);

            UnitLand prevLand = startLand;
            if (nodeIds != null && nodeIds.Count >= 2 && SimpleSingletonProvider<LandManager>.hasInstance)
            {
                UnitLand candidate = SimpleSingletonProvider<LandManager>.inst.GetLandById(nodeIds[nodeIds.Count - 2]);
                if (candidate != null) prevLand = candidate;
            }
            if (prevLand != null && cc.characterObject != null)
            {
                float dx = destLand.X - prevLand.X;
                float dz = destLand.Z - prevLand.Z;
                Vector3 curScale = cc.characterObject.localScale;
                float facingX = SkipAnimRules.ComputeFacingScaleX(dx, dz, curScale.x);
                Vector3 nextScale = new Vector3(facingX, curScale.y, curScale.z);
                cc.characterObject.localScale = nextScale;
                if (cc.CharacterEffectParent != null)
                {
                    cc.CharacterEffectParent.localScale = nextScale;
                }
            }
        }

        private static void TryHardSnapCharacter(GameLogicManager gm, Character cc, UnitLand destLand, bool isEnd)
        {
            try { HardSnapCharacterCore(gm, cc, destLand, isEnd); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HardSnapCharacterCore(GameLogicManager gm, Character cc, UnitLand destLand, bool isEnd)
        {
            if (cc == null || destLand == null) return;
            float y = gm.battle.mapCharacterOffsetHeight;
            cc.transform.position = new Vector3(destLand.X, y, destLand.Z);
            cc.ResetStandLand(destLand);
            if (isEnd) cc.ResetStep(0);
            cc.characterAnimator?.Move(walk: false);
            gm.battle.DeployPlayers(cc, willMove: false);
        }

        private static void InvokeDirectorClearStatus(BattleShowDirector director)
        {
            if (director == null) return;
            if (DirectorClearStatusMethod != null)
            {
                try
                {
                    DirectorClearStatusMethod.Invoke(director, null);
                    return;
                }
                catch { }
            }
            TrySetPrivateField(director, DirectorDefendDiceResultField, 0);
            director.BattleEffect?.DestroyBattleElement();
            director.attacker?.DestroyBuffEffect();
            director.victim?.DestroyBuffEffect();
            director.victim?.ClearState();
        }

        private static void TrySetBattleCurPlayerId(BattleLogic battle, long playerId)
        {
            TrySetPrivateField(battle, BattleCurPlayerIdField, playerId);
        }

        private void TryFallbackCloseBattle(BattleShowDirector director, FightWindow fightWin, long battleId)
        {
            try
            {
                bool? directorCounter = TryReadPrivateBool(director, DirectorCounterAttackField);
                if (_counterTracker.ConsumeForResult(battleId, directorCounter))
                {
                    InvokeDirectorClearStatus(director);
                }
                else
                {
                    director.CloseBattlePlatform();
                    if (fightWin.isShowing) fightWin.HideImmediately();
                    TryResetCameraBlendTime();
                }
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TryResetCameraBlendTime()
        {
            try
            {
                BattleSceneController controller = BattleSceneController.inst;
                if (controller == null) return;
                if (!_cameraBlendCacheInit)
                {
                    _brainField = typeof(BattleSceneController).GetField("cinemachineBrain", BindingFlags.Instance | BindingFlags.Public);
                    _brainProp = _brainField == null
                        ? typeof(BattleSceneController).GetProperty("cinemachineBrain", BindingFlags.Instance | BindingFlags.Public)
                        : null;
                    _cameraBlendCacheInit = true;
                }

                object brain = _brainField != null ? _brainField.GetValue(controller) : _brainProp?.GetValue(controller);
                if (brain == null) return;

                if (_blendField == null)
                {
                    _blendField = brain.GetType().GetField("m_DefaultBlend", BindingFlags.Instance | BindingFlags.Public);
                }
                if (_blendField == null) return;

                object blendDef = _blendField.GetValue(brain);
                if (blendDef == null) return;

                if (_blendTimeField == null)
                {
                    _blendTimeField = blendDef.GetType().GetField("m_Time", BindingFlags.Instance | BindingFlags.Public);
                }
                if (_blendTimeField == null) return;

                float defaultTime = (float)StaticGlobalData.GAME_CAMERA_SWITCH_TIME / 1000f;
                _blendTimeField.SetValue(blendDef, defaultTime);
                _blendField.SetValue(brain, blendDef);
            }
            catch { }
        }
    }
}

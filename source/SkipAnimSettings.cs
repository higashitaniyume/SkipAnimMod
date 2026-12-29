using System;

namespace SkipAnimMod
{
    /// <summary>模组运行期配置快照（无 Unity 依赖，便于离线单元测试）。</summary>
    internal sealed class SkipAnimSettings
    {
        public bool Enabled { get; set; } = true;
        public string ToggleKey { get; set; } = "F8";
        public bool OnlyInReplay { get; set; } = false;
        public bool SkipMove { get; set; } = true;
        public bool SkipMoveSelf { get; set; } = true;
        public int MoveForkHoldMs { get; set; } = 0;
        public bool SkipCardAnim { get; set; } = true;
        public bool SkipAbandonCardAnim { get; set; } = true;
        public bool SkipFightIntroVideo { get; set; } = true;
        public bool SkipBattleDice { get; set; } = true;
        public bool SkipBattleResult { get; set; } = true;
        public bool KeepBattleHitValueAnim { get; set; } = true;
        public int BattleResultHoldMs { get; set; } = 150;
        public bool ShowResultToast { get; set; } = true;
        public bool SkipMoveDice { get; set; } = false;
        public bool SkipBuffWait { get; set; } = true;
        public bool SkipActionStartWait { get; set; } = false;
        public bool SkipRoundStartWait { get; set; } = true;
        public bool SkipLandWaits { get; set; } = true;
        public bool SkipAttrPerform { get; set; } = false;
        public bool FallbackOnHastenRoad { get; set; } = true;

        public SkipAnimSettings CloneNormalized()
        {
            return new SkipAnimSettings
            {
                Enabled = Enabled,
                ToggleKey = (ToggleKey ?? string.Empty).Trim(),
                OnlyInReplay = OnlyInReplay,
                SkipMove = SkipMove,
                SkipMoveSelf = SkipMoveSelf,
                MoveForkHoldMs = Clamp(MoveForkHoldMs, 0, 5000),
                SkipCardAnim = SkipCardAnim,
                SkipAbandonCardAnim = SkipAbandonCardAnim,
                SkipFightIntroVideo = SkipFightIntroVideo,
                SkipBattleDice = SkipBattleDice,
                SkipBattleResult = SkipBattleResult,
                KeepBattleHitValueAnim = KeepBattleHitValueAnim,
                BattleResultHoldMs = Clamp(BattleResultHoldMs, 0, 5000),
                ShowResultToast = ShowResultToast,
                SkipMoveDice = SkipMoveDice,
                SkipBuffWait = SkipBuffWait,
                SkipActionStartWait = SkipActionStartWait,
                SkipRoundStartWait = SkipRoundStartWait,
                SkipLandWaits = SkipLandWaits,
                SkipAttrPerform = SkipAttrPerform,
                FallbackOnHastenRoad = FallbackOnHastenRoad,
            };
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}

using CesiumLoader.SDK.Configuration;

namespace SkipAnimMod
{
    /// <summary>SkipAnimMod 配置默认值与四语说明。</summary>
    public static class SkipAnimConfigDocs
    {
        public const bool DefaultEnabled = true;
        public const string DefaultToggleKey = "F8";
        public const bool DefaultOnlyInReplay = false;
        public const bool DefaultSkipMove = true;
        public const bool DefaultSkipMoveSelf = true;
        public const int DefaultMoveForkHoldMs = 0;
        public const bool DefaultSkipCardAnim = true;
        public const bool DefaultSkipAbandonCardAnim = true;
        public const bool DefaultSkipFightIntroVideo = true;
        public const bool DefaultSkipBattleDice = true;
        public const bool DefaultSkipBattleResult = true;
        public const bool DefaultKeepBattleHitValueAnim = true;
        public const int DefaultBattleResultHoldMs = 150;
        public const bool DefaultShowResultToast = true;
        public const bool DefaultSkipMoveDice = false;
        public const bool DefaultSkipBuffWait = true;
        public const bool DefaultSkipActionStartWait = false;
        public const bool DefaultSkipRoundStartWait = true;
        public const bool DefaultSkipLandWaits = true;
        public const bool DefaultSkipAttrPerform = false;
        public const bool DefaultFallbackOnHastenRoad = true;

        [ModConfigDefaults]
        public static bool Populate(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.SetDefault("enabled", DefaultEnabled);
            changed |= config.SetDefault("toggleKey", DefaultToggleKey);
            changed |= config.SetDefault("onlyInReplay", DefaultOnlyInReplay);
            changed |= config.SetDefault("skipMove", DefaultSkipMove);
            changed |= config.SetDefault("skipMoveSelf", DefaultSkipMoveSelf);
            changed |= config.SetDefault("moveForkHoldMs", DefaultMoveForkHoldMs);
            changed |= config.SetDefault("skipCardAnim", DefaultSkipCardAnim);
            changed |= config.SetDefault("skipAbandonCardAnim", DefaultSkipAbandonCardAnim);
            changed |= config.SetDefault("skipFightIntroVideo", DefaultSkipFightIntroVideo);
            changed |= config.SetDefault("skipBattleDice", DefaultSkipBattleDice);
            changed |= config.SetDefault("skipBattleResult", DefaultSkipBattleResult);
            changed |= config.SetDefault("keepBattleHitValueAnim", DefaultKeepBattleHitValueAnim);
            changed |= config.SetDefault("battleResultHoldMs", DefaultBattleResultHoldMs);
            changed |= config.SetDefault("showResultToast", DefaultShowResultToast);
            changed |= config.SetDefault("skipMoveDice", DefaultSkipMoveDice);
            changed |= config.SetDefault("skipBuffWait", DefaultSkipBuffWait);
            changed |= config.SetDefault("skipActionStartWait", DefaultSkipActionStartWait);
            changed |= config.SetDefault("skipRoundStartWait", DefaultSkipRoundStartWait);
            changed |= config.SetDefault("skipLandWaits", DefaultSkipLandWaits);
            changed |= config.SetDefault("skipAttrPerform", DefaultSkipAttrPerform);
            changed |= config.SetDefault("fallbackOnHastenRoad", DefaultFallbackOnHastenRoad);

            changed |= Apply(config);
            return changed;
        }

        public static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.Describe("enabled", D(
                "总开关：关闭后全部动画恢复原版播放。",
                "總開關：關閉後全部動畫恢復原版播放。",
                "Master switch: restores all vanilla animations when false.",
                "全体スイッチ：オフにするとすべてのアニメーションを標準再生に戻します。"));

            changed |= config.Describe("toggleKey", D(
                "一键开关快捷键（默认 F8）。留空表示不绑定；输入框聚焦时不会误触发。",
                "一鍵開關快捷鍵（預設 F8）。留空表示不綁定；輸入框聚焦時不會誤觸發。",
                "Hotkey to toggle animation skipping on/off (default F8). Leave empty to disable; ignored while typing in an input field.",
                "アニメーションスキップを切り替えるショートカットキー（既定 F8）。空で無効、入力中は反応しません。"));

            changed |= config.Describe("onlyInReplay", D(
                "仅在回放模式生效（默认关闭）。开启后实时联机对局保持原版动画。",
                "僅在回放模式生效（預設關閉）。開啟後即時連線對局保持原版動畫。",
                "Only skip animations during replays (default false). Keeps live matches vanilla when enabled.",
                "リプレイ再生中のみ有効（既定オフ）。オンにするとリアルタイム対戦では標準再生のままです。"));

            changed |= config.Describe("skipMove", D(
                "跳过行走动画：直接将角色落到本段终点；遇到岔路口时会精准停在岔路口等待选择方向。",
                "跳過行走動畫：直接將角色落到本段終點；遇到岔路口時會精準停在岔路口等待選擇方向。",
                "Skip walking animation: snap directly to the segment destination and stop at forks waiting for direction selection.",
                "移動アニメーションをスキップ：区間終点まで即座に移動し、分岐路では正確に停止して方向選択を待ちます。"));

            changed |= config.Describe("skipMoveSelf", D(
                "跳过自己的行走动画（默认开启）。关闭后仅跳过其他玩家与怪物的行走。",
                "跳過自己的行走動畫（預設開啟）。關閉後僅跳過其他玩家與怪物的行走。",
                "Also skip your own walking animation (default true). When false, only skips other players and monsters.",
                "自身の移動アニメーションもスキップ（既定オン）。オフにすると他プレイヤーとモンスターのみスキップします。"));

            changed |= config.Describe("moveForkHoldMs", D(
                "停在岔路口后的额外停留时间（毫秒，0–5000，默认 0），便于看清角色位置。",
                "停在岔路口後的額外停留時間（毫秒，0–5000，預設 0），便於看清角色位置。",
                "Optional pause in milliseconds after snapping to a fork (0–5000, default 0).",
                "分岐路に停止した後の追加待機時間（ミリ秒、0～5000、既定 0）。"));

            changed |= config.Describe("skipCardAnim", D(
                "跳过出牌展示动画（效果牌与快速/反制牌），保留使用次数、取消出牌状态及调头卡方向刷新。",
                "跳過出牌展示動畫（效果牌與快速/反制牌），保留使用次數、取消出牌狀態及調頭卡方向刷新。",
                "Skip effect and quick/counter card showcase animations while keeping card counts, close states, and U-turn direction updates.",
                "効果カード・クイック/カウンターカードの演出をスキップし、使用回数や方向更新などの状態を維持します。"));

            changed |= config.Describe("skipAbandonCardAnim", D(
                "跳过弃牌特效等待，立即收起弃牌界面。",
                "跳過棄牌特效等待，立即收起棄牌介面。",
                "Skip discard VFX wait and close the discard UI immediately.",
                "手札破棄エフェクトの待機をスキップし、即座に画面を閉じます。"));

            changed |= config.Describe("skipFightIntroVideo", D(
                "跳过进入战斗时的全屏开战过场视频，直接展开战斗舞台并同步攻击/防御面板。",
                "跳過進入戰鬥時的全螢幕開場影片，直接展開戰鬥舞台並同步攻擊/防禦面板。",
                "Skip the full-screen battle intro video and open the combat stage directly.",
                "戦闘開始時の全画面イントロ動画をスキップし、直接バトル画面を開きます。"));

            changed |= config.Describe("skipBattleDice", D(
                "跳过战斗攻防投骰子滚动动画与靠近演出（保留最终点数、闪避/防御选择与反击状态）。",
                "跳過戰鬥攻防投骰子滾動動畫與靠近演出（保留最終點數、閃避/防禦選擇與反擊狀態）。",
                "Skip battle attack/defense dice rolling and approach animations while keeping final points, dodge state, and counterattack tracking.",
                "戦闘の攻撃・防御ダイス回転と接近演出をスキップし、出目・回避・反撃状態を維持します。"));

            changed |= config.Describe("skipBattleResult", D(
                "跳过攻击/战斗结算 Timeline 演播：保留出牌、投骰与闪避/防御选择，直接显示最终结果并收尾（自动兼容反击二段战）。",
                "跳過攻擊/戰鬥結算 Timeline 演播：保留出牌、投骰與閃避/防禦選擇，直接顯示最終結果並收尾（自動相容反擊二段戰）。",
                "Skip battle resolution timeline animations while safely preserving counterattack phases.",
                "攻撃・戦闘結算タイムラインをスキップし、反撃フェーズにも対応します。"));

            changed |= config.Describe("keepBattleHitValueAnim", D(
                "跳过攻击动画时仍保留最后攻击扣了多少血的飘字动画（DamgeFloat / HugeDamage，含追击连击伤害）。",
                "跳過攻擊動畫時仍保留最後攻擊扣了多少血的飄字動畫（DamgeFloat / HugeDamage，含追擊連擊傷害）。",
                "Keep the final HP-loss floating number animation (including chain damage) when skipping battle animations.",
                "戦闘スキップ時も最終的なダメージ数値ポップアップ演出（追撃含む）を残します。"));

            changed |= config.Describe("battleResultHoldMs", D(
                "扣血飘字播放完成后在结果画面额外停留的时间（毫秒，0–5000，默认 150）。设为 0 可立即关闭战斗界面。",
                "扣血飄字播放完成後在結果畫面額外停留的時間（毫秒，0–5000，預設 150）。設為 0 可立即關閉戰鬥介面。",
                "Extra pause after the hit-value animation finishes before closing the battle screen (ms, 0–5000, default 150).",
                "ダメージ演出終了後に結果画面を保持する時間（ミリ秒、0～5000、既定 150）。0 で即座に閉じます。"));

            changed |= config.Describe("skipRoundStartWait", D(
                "跳过回合开始弹窗与轮次奖励 2 秒固定等待（第 1 回合未通关 PVE 教学自动放行原版）。",
                "跳過回合開始彈窗與輪次獎勵 2 秒固定等待（第 1 回合未通關 PVE 教學自動放行原版）。",
                "Skip the fixed 2s round-start and round-reward banner waits (keeps first-round PVE tutorials).",
                "ラウンド開始・報酬通知の固定 2 秒待機をスキップします（初回 PVE チュートリアルは維持）。"));

            changed |= config.Describe("skipLandWaits", D(
                "跳过地块纯等待演出：住院判定（5s）、再动格（1s）、彩票开奖提示（2s）及追击传送过场。",
                "跳過地塊純等待演出：住院判定（5s）、再動格（1s）、彩券開獎提示（2s）及追擊傳送過場。",
                "Skip pure land waits: hospital check (5s), move-again wait (1s), lottery banner (2s), and pursuit teleport cuts.",
                "マス演出の待機（入院判定 5 秒・再行動 1 秒・宝くじ通知 2 秒・追撃転送カット）をスキップします。"));

            changed |= config.Describe("skipAttrPerform", D(
                "跳过安全类型的属性演出 Perform（命运、占卜、非传送/非炮台地块、轮次奖励、商店开店与悬赏提示），直接同步数值（默认关闭）。",
                "跳過安全類型的屬性演出 Perform（命運、占卜、非傳送/非炮台地塊、輪次獎勵、商店開店與懸賞提示），直接同步數值（預設關閉）。",
                "Skip safe UpdateHeroAttrS2C perform animations (destiny, divination, non-teleport lands, round awards, shop open, bounty tips) and apply values directly (default false).",
                "安全な属性演出（運命・占い・非転送マス・ラウンド報酬・ショップ開店・懸賞通知）をスキップして数値を即時反映します（既定オフ）。"));

            changed |= config.Describe("showResultToast", D(
                "跳过战斗或移动掷骰时，弹出简短的结果摘要提示（默认开启）。",
                "跳過戰鬥或移動擲骰時，彈出簡短的結果摘要提示（預設開啟）。",
                "Show a brief summary notification when skipping battle results or movement dice (default true).",
                "戦闘結算や移動ダイスをスキップした際に短い結果通知を表示します（既定オン）。"));

            changed |= config.Describe("skipMoveDice", D(
                "跳过移动掷骰滚动动画（默认关闭）。保留步数更新与掷骰事件，建议搭配 showResultToast 使用。",
                "跳過移動擲骰滾動動畫（預設關閉）。保留步數更新與擲骰事件，建議搭配 showResultToast 使用。",
                "Skip movement dice rolling animation (default false). Preserves step updates and dice events.",
                "移動ダイスの回転アニメーションをスキップ（既定オフ）。歩数更新とダイスイベントは維持します。"));

            changed |= config.Describe("skipBuffWait", D(
                "跳过移动力变化 Buff 提示后的固定 1.5 秒等待（默认开启），仍立即显示数值飘字。",
                "跳過移動力變化 Buff 提示後的固定 1.5 秒等待（預設開啟），仍立即顯示數值飄字。",
                "Skip the fixed 1.5s wait after move-point buff updates (default true) while keeping floating numbers.",
                "移動力変化バフ表示後の固定 1.5 秒待機をスキップ（既定オン）。数値表示は維持します。"));

            changed |= config.Describe("skipActionStartWait", D(
                "跳过回合开始（含住院状态）固定 2 秒等待（默认关闭），保留全部回合切换状态与 BGM。",
                "跳過回合開始（含住院狀態）固定 2 秒等待（預設關閉），保留全部回合切換狀態與 BGM。",
                "Skip the fixed 2s wait on turn start / hospital notice (default false) while keeping turn state and BGM.",
                "ターン開始時（入院表示を含む）の固定 2 秒待機をスキップ（既定オフ）。状態更新と BGM は維持します。"));

            changed |= config.Describe("fallbackOnHastenRoad", D(
                "途径加速带时回退原版移动动画（默认开启），避免特殊机关轨迹缺失。",
                "途經加速帶時回退原版移動動畫（預設開啟），避免特殊機關軌跡缺失。",
                "Fall back to vanilla walking animation when crossing a hasten road gimmick (default true).",
                "加速帯ギミックを通過する際は標準の移動アニメーションに戻します（既定オン）。"));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}

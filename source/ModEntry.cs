using System;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkipAnimMod
{
    /// <summary>模组入口。加载器调用 <c>SkipAnimMod.ModEntry.Main()</c>。</summary>
    public static class ModEntry
    {
        public static void Main()
        {
            ModBase.Run(new SkipAnimModule(), tag: "SkipAnim");
        }
    }

    public sealed class SkipAnimModule : ModBase
    {
        private readonly SkipAnimRuntime _runtime = new SkipAnimRuntime();
        private ModConfig _config;
        private SkipAnimSettings _settings = new SkipAnimSettings();
        private KeyCode _toggleKey = KeyCode.F8;
        private bool _hasToggleKey = true;

        public override string Name => "动画跳过";
        public override string Version => "1.0.0";
        public override string Author => "shimikoi";
        public override string Description => "【提示：仅本地跳过演播，默认在联机对局生效】跳过行走、出牌、开战过场、攻防投骰、回合/地块等待等演播动画（保留攻击扣血飘字，岔路口精准停顿）；不修改上行发包，不加速服务端或他人。若遇特殊机制异常可按 F8 关闭或设为 onlyInReplay。";

        public override void OnInitialize()
        {
            _config = Config;
            if (_config != null)
            {
                bool changed = SkipAnimConfigDocs.Populate(_config);
                if (changed) _config.Save();
            }

            ReloadSettings();
            _runtime.Install();
            SdkLog.Write("SkipAnim", "初始化完成：enabled=" + _settings.Enabled + " onlyInReplay=" + _settings.OnlyInReplay + " key=" + _settings.ToggleKey);
        }

        public override void OnConfigChanged()
        {
            ReloadSettings();
            SdkLog.Write("SkipAnim", "配置已热重载：enabled=" + _settings.Enabled + " skipMove=" + _settings.SkipMove + " skipBattleResult=" + _settings.SkipBattleResult);
        }

        public override void OnUpdate()
        {
            if (!_hasToggleKey) return;
            if (FairyGuiHelper.IsAnyTextInputFocused()) return;
            if (!InputService.IsKeyDown(_toggleKey)) return;

            bool nextEnabled = !_settings.Enabled;
            _settings.Enabled = nextEnabled;
            if (_config != null)
            {
                _config.Set("enabled", nextEnabled);
                _config.Save();
            }
            _runtime.UpdateSettings(_settings);
            UiService.Notify(nextEnabled ? "动画跳过：已开启" : "动画跳过：已关闭", UiNotificationLevel.Info, 2f);
        }

        public override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _runtime.ResetMatchState();
        }

        public override void OnSceneUnloaded(Scene scene)
        {
            _runtime.ResetMatchState();
        }

        public override void OnUnload()
        {
            _runtime.Dispose();
        }

        private void ReloadSettings()
        {
            var next = new SkipAnimSettings();
            if (_config != null)
            {
                next.Enabled = _config.GetBool("enabled", SkipAnimConfigDocs.DefaultEnabled);
                next.ToggleKey = _config.GetString("toggleKey", SkipAnimConfigDocs.DefaultToggleKey);
                next.OnlyInReplay = _config.GetBool("onlyInReplay", SkipAnimConfigDocs.DefaultOnlyInReplay);
                next.SkipMove = _config.GetBool("skipMove", SkipAnimConfigDocs.DefaultSkipMove);
                next.SkipMoveSelf = _config.GetBool("skipMoveSelf", SkipAnimConfigDocs.DefaultSkipMoveSelf);
                next.MoveForkHoldMs = _config.GetInt("moveForkHoldMs", SkipAnimConfigDocs.DefaultMoveForkHoldMs);
                next.SkipCardAnim = _config.GetBool("skipCardAnim", SkipAnimConfigDocs.DefaultSkipCardAnim);
                next.SkipAbandonCardAnim = _config.GetBool("skipAbandonCardAnim", SkipAnimConfigDocs.DefaultSkipAbandonCardAnim);
                next.SkipFightIntroVideo = _config.GetBool("skipFightIntroVideo", SkipAnimConfigDocs.DefaultSkipFightIntroVideo);
                next.SkipBattleDice = _config.GetBool("skipBattleDice", SkipAnimConfigDocs.DefaultSkipBattleDice);
                next.SkipBattleResult = _config.GetBool("skipBattleResult", SkipAnimConfigDocs.DefaultSkipBattleResult);
                next.KeepBattleHitValueAnim = _config.GetBool("keepBattleHitValueAnim", SkipAnimConfigDocs.DefaultKeepBattleHitValueAnim);
                next.BattleResultHoldMs = _config.GetInt("battleResultHoldMs", SkipAnimConfigDocs.DefaultBattleResultHoldMs);
                next.ShowResultToast = _config.GetBool("showResultToast", SkipAnimConfigDocs.DefaultShowResultToast);
                next.SkipMoveDice = _config.GetBool("skipMoveDice", SkipAnimConfigDocs.DefaultSkipMoveDice);
                next.SkipBuffWait = _config.GetBool("skipBuffWait", SkipAnimConfigDocs.DefaultSkipBuffWait);
                next.SkipActionStartWait = _config.GetBool("skipActionStartWait", SkipAnimConfigDocs.DefaultSkipActionStartWait);
                next.SkipRoundStartWait = _config.GetBool("skipRoundStartWait", SkipAnimConfigDocs.DefaultSkipRoundStartWait);
                next.SkipLandWaits = _config.GetBool("skipLandWaits", SkipAnimConfigDocs.DefaultSkipLandWaits);
                next.SkipAttrPerform = _config.GetBool("skipAttrPerform", SkipAnimConfigDocs.DefaultSkipAttrPerform);
                next.FallbackOnHastenRoad = _config.GetBool("fallbackOnHastenRoad", SkipAnimConfigDocs.DefaultFallbackOnHastenRoad);
            }

            _settings = next.CloneNormalized();
            _hasToggleKey = TryParseKeyCode(_settings.ToggleKey, out _toggleKey);
            _runtime.UpdateSettings(_settings);
        }

        private static bool TryParseKeyCode(string raw, out KeyCode key)
        {
            key = KeyCode.None;
            if (string.IsNullOrEmpty(raw)) return false;
            return Enum.TryParse(raw.Trim(), ignoreCase: true, out key) && key != KeyCode.None;
        }
    }
}

using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Manifests;

[assembly: InternalsVisibleTo("SkipAnimMod.Tests")]

[assembly: ModManifest("动画跳过", "1.0.0", "shimikoi",
    "【提示：仅本地跳过演播，默认在联机对局生效】跳过行走、出牌、开战过场、攻防投骰、回合/地块等待等演播动画（保留攻击扣血飘字，岔路口精准停顿）；不修改上行发包，不加速服务端或他人。若遇特殊机制异常可按 F8 关闭或设为 onlyInReplay。",
    Permissions = ModPermission.ReadGameState
                | ModPermission.FileWrite
                | ModPermission.ModifyGameState
                | ModPermission.Camera
                | ModPermission.Input
                | ModPermission.UI,
    SdkVersion = "4.13.0",
    Platforms = ModPlatform.Windows)]

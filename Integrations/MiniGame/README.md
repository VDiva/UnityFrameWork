# 微信与抖音小游戏适配器

桌面和普通 WebGL 构建无需安装本目录。主热更通过 `FrameWork.Sdk.MiniGamePlatformBridge` 调用已注册的适配器，业务层使用 `SdkMrg` 和 `GameNet`。两个平台均支持 SDK 登录、版本检查、键盘、前后台事件和本地存储。微信另提供原生语音录制和畅玩卡桥接。

## 安装一个渠道

1. 先安装该渠道的 Unity SDK，核对下表中的程序集。框架没有打包厂商 SDK、游戏应用 ID 或广告位。若微信 SDK 和框架都带有 `LitJson.dll`，请确保同一构建目标只启用其中一份兼容的插件。
2. 将本目录内的 `Platform/<渠道>` 和相应的 `.meta` 复制到 `Assets/FrameWork/Platform/`。首次创建父目录时一并复制 `Platform.meta`，已有目录则保持原 GUID。两个渠道可同时安装，构建时只启用一个渠道宏。
3. 微信还需将本目录 `WX-WASM-SDK-V2/Runtime/` 下的 `WXAdSkipCardBridge.cs`、`Plugins/WXAdSkipCard.jslib` 和各自的 `.meta` 合并到微信 SDK 的 `Runtime/` 目录。已有同名扩展时先核对版本，避免重复定义。旧版 `Tool/Net/WeChatPlatformMrg.cs` 已随适配器移动，保留原脚本 GUID。
4. 在 `Assets/FrameWork/Tool/Bootstrap/FrameWork.Bootstrap.asmdef` 中添加下表对应的启动程序集引用。主程序集 `HotUpdate.asmdef` 不需要添加厂商 SDK 引用。
5. 切换 Unity 构建目标到 WebGL，在框架控制中心选择渠道。等编译完成后重新准备该渠道客户端基线、AOT 元数据和热更新 DLL，再构建 YooAsset 资源和安装包。检查入口 DLL 顺序，第一项应为 `HotUpdate.dll`，第二项为对应的渠道 DLL。

| 渠道目录 | 宏 | 启动程序集引用 | 适配器额外引用 | 渠道 DLL |
| --- | --- | --- | --- | --- |
| WeChat | `WX_MINIGAME_BUILD` | `Wx` | 无 | `HotUpdate.WeChat.dll` |
| DouYin | `Dy_MINIGAME_BUILD` | `com.bytedance.ttsdk.ref` | `TTLitJson`、`TTWebGL` | `HotUpdate.DouYin.dll` |

## 接入与验证

- 游戏入口按需填写 `SdkMrg` 对应渠道的广告位字段。奖励、道具消费和畅玩卡核销由业务通过 `OnRewardedVideoCompleted`、`TryUseAdSkipTicket`、`OnAdSkipCardUsed` 等接口接入。
- 网络连接建立后通过 `MiniGamePlatformBridge.NetLifecycle.GetLoginCodeAsync()` 获取临时凭证，再调用 `GameNet.Login(code, serverId)`。仅在 `NetLifecycle` 已注册时使用该路径。平台 SDK 的登录凭证需要由服务端按 `__login_provider` 校验。抖音需要支持 `douyin` 的服务端。
- 有玩家渠道查询服务时，再填写 `YooResourceSettings.playerAccessServerUrl`。该服务应提供 `POST /api/bootstrap/access`，并返回 `isTrialServer`、`isWhitelisted`、`isBlacklisted`。不使用时保持地址为空。
- 真机验证应覆盖首次启动、授权/拒绝、切后台后恢复、版本过低、登录会话过期，以及平台广告。微信语音需额外检查麦克风授权、静音和退房后停止采集。

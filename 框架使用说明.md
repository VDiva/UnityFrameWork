# UnityFrameWork 框架使用说明

在 Unity 中打开 **FrameWork → 框架控制台（工具与双端打包）**，可切换渠道、查看启动配置、运行校验并发布热更新。原来的独立菜单仍可用。

从旧版升级后，先执行 **FrameWork → 刷新资源索引**。本次修改了启动壳和 YooAsset 插件，正式发布前需要重新准备客户端基线及安装包。参见[本次迁移记录](Sync/20261229/REPORT.md)和[热更新流程](Assets/FrameWork/Editor/HotUpdateWorkflow.md)。

## 1. 框架组成

框架使用 Unity 2022.3.62f3，主要由以下部分组成：

| 模块 | 作用 |
| --- | --- |
| YooAsset | 资源收集、AssetBundle 构建、版本清单、下载与加载 |
| HybridCLR | IL2CPP 平台加载热更新 C# DLL、补充 AOT 元数据 |
| UniTask | 异步初始化、资源加载和生命周期任务 |
| Actor / UiActor | 将预制体封装成可管理的业务对象 |
| UiManager | UI 根节点、窗口打开关闭、层级和提示接入 |
| 配置表工具 | 从 XLSX 生成 C# 类型、零反射查询代码及运行时数据 |
| GameNet | WebSocket / TCP / KCP 双通道传输、Steam 传输预留、消息、房间、RPC、对象同步、网络质量监控及语音 |
| Pathfinding | 跨平台 2D/3D 地面与飞行通用寻路（非 Web 多线程 Burst Job，WebGL 主线程分帧） |
| Video | 跨平台视频播放组件（Windows / Android 优先 LibVLC，WebGL 等平台自动回退 Unity VideoPlayer） |
| 资源优化面板 | 可视化扫描纹理、音频、模型、预制体/材质与大文件，支持筛选与批量自动修复 |
| Steam 集成与打包上传 | Steamworks.NET 运行时、Steam 联机传输预留，以及一体化打包、SteamCMD 账号验证与上传面板 |
| 编辑器发布工具 | 客户端基线检查、热更新 DLL 和资源发布 |

当前资源后端是 **YooAsset**。`ABMrg` 名称作为原调用入口保留，并不表示仍在使用 Addressables。Game 项目中的旧 Addressables 包、配置及扩展已移除。

## 2. 目录结构

```text
Assets/FrameWork/
├─ HotUpdate.asmdef                 # 框架业务和游戏代码所属程序集
├─ Asset/                           # YooAsset 管理的业务资源
│  ├─ Base/ConfigData.asset          # 业务版本、服务器地址等配置
│  ├─ Dll/                          # 构建工具生成的 DLL.bytes
│  ├─ Ui/                           # UI 预制体
│  ├─ Scene/                        # 业务场景（Game 项目使用）
│  └─ Xlsx/                         # 生成的配置表数据
├─ Editor/                          # 生成代码、资源收集/优化、Steam 打包上传、视频构建与发布工具
│  ├─ AssetOptimizer/               # 资源优化面板
│  ├─ SteamDeploy/                  # Steam 打包、账号验证与上传面板
│  ├─ Video/                        # 视频播放器 Inspector 与 LibVLC 打包后处理
│  └─ NetRpcWeaver/                 # NetRPC IL 后处理
├─ Generated/HybridCLR/             # 生成的 link.xml、AOT 泛型引用等
├─ Networking/Protocol/             # 共享网络协议
├─ Plugins/                         # 框架依赖（YooAsset、HybridCLR、Pathfinding、LibVLC、Steamworks.NET 等）
├─ Resources/                       # 安装包内的启动和资源系统配置
│  ├─ FrameworkBootSettings.asset
│  └─ YooResourceSettings.asset
├─ Scenes/
│  ├─ Boot.unity                    # 安装包启动场景
│  └─ TestVideo.unity               # 视频播放器示例场景
├─ Scripts/
│  ├─ GameEntry.cs                  # 热更新业务入口
│  ├─ PrefabScript/                 # 预制体生成代码与业务扩展
│  └─ Xlsx/                         # 配置表生成代码
├─ Tool/
│  ├─ Bootstrap/                    # AOT 启动壳
│  │  ├─ FrameWork.Bootstrap.asmdef
│  │  ├─ FrameworkLauncher.cs
│  │  ├─ AbMrg.cs
│  │  └─ FrameworkBootSettings.cs
│  ├─ Base/                         # Actor、UiActor 等
│  ├─ UiTool/                       # UI 管理
│  ├─ ObjectPool/                   # 对象池
│  ├─ Video/                        # 跨平台视频播放器（FrameworkVideoPlayer、LibVlcRuntime）
│  └─ Net/                          # 网络运行时（Transport、Network、RPC、质量监控、Steam 传输）
├─ Xlsx/                            # XLSX 源表格
└─ YooAssetSettings/                # 资源收集配置
```

Game 项目有自己的业务目录、SDK 和资源，不要求将 Assets 下所有内容移入 FrameWork。移动已有脚本或资源时，应同时保留对应 `.meta`，避免场景和预制体引用丢失。

## 3. 程序集与热更新边界

当前采用两个主要运行时程序集：

| 程序集 | 内容 | 修改后的发布方式 |
| --- | --- | --- |
| `FrameWork.Bootstrap` | 启动器、资源加载器、启动配置和资源系统配置类型 | 重新准备客户端基线并构建安装包 |
| `HotUpdate` | Actor、UI、网络等框架业务代码，以及游戏逻辑 | 在基线兼容时发布热更新 |
| `HotUpdate.WeChat` 或 `HotUpdate.DouYin` | 可选的小游戏平台适配器，排在主热更 DLL 之后 | 按当前渠道生成并发布 |

普通 WebGL 和桌面平台无需小游戏 SDK。微信和抖音的接入步骤见[客户端适配器](Integrations/MiniGame/README.md)和[配套服务端](Net/GameServer/MiniGame.md)。平台适配器默认放在 `Integrations` 下，启用前需安装对应 SDK 并配置启动程序集引用。

`FrameWork.Editor` 仅供编辑器使用。旧的 `FrameWork.Runtime.asmdef` 和 `Scripts/HotUpdate.asmdef` 已被当前布局替代；HotUpdate 定义位于 FrameWork 根目录。

依赖方向为：

```text
FrameWork.Editor ──→ HotUpdate ──→ FrameWork.Bootstrap
                          两者按需引用独立插件程序集
```

启动壳不能直接引用 HotUpdate 中的业务类型。启动场景也不能提前挂载或引用热更新脚本及其业务预制体。业务对象应在 DLL 加载完成后创建。

“可以热更新”不代表任何修改都可以沿用旧安装包。启动代码、AOT 插件、安装包内 Resources、原生库及构建配置等变化，需要由基线检查判断是否重建客户端。

## 4. 启动流程

```text
Boot.unity
  → FrameworkLauncher
  → ABMrg.Init（可选渠道查询、YooAsset 初始化、版本和资源清单、别名表）
  → 按启动配置下载 startup 标签资源
  → 并行读取 DLL，IL2CPP Player 先补充当前客户端对应的 AOT 元数据
  → 按依赖顺序加载热更新 DLL
  → Player 中补充执行热更新程序集的启动回调
  → 调用 HotUpdate.GameEntry.Start
  → 初始化业务配置、UI、网络接入及首个业务场景
```

编辑器的 `useEditorAssemblies` 可以使用已编译的编辑器程序集，便于调试；这不能替代真实 Player 的 DLL 加载与 AOT 验证。

Game 项目的入口保留了游戏接入逻辑，启动顺序为 `Boot → HotUpdate → LoadScene → StartScene`。独立框架中的入口仅提供基础示例。

## 5. 首次配置与编辑器运行

1. 使用项目指定的 Unity 版本打开项目，等待包解析和编译完成。
2. 选择实际发布平台。微信小游戏使用 WebGL，并检查微信 SDK 的配置。
3. 执行 `FrameWork/初始化抽离框架`，生成或更新资源、HybridCLR 和启动场景配置。
4. 查看 `FrameworkBootSettings.asset`，编辑器调试时按需开启 `useEditorAssemblies`。
5. 查看 `YooResourceSettings.asset`，本地调试可使用编辑器模拟模式。
6. 执行 `FrameWork/打开启动场景`，再运行游戏。

初始化菜单会调整启动场景列表及部分构建设置。Game 项目中的业务场景通过 YooAsset 加载，当前安装包场景列表只保留 Boot。

## 6. 配置文件

### 6.1 FrameworkBootSettings

位置：`Assets/FrameWork/Resources/FrameworkBootSettings.asset`。

| 字段 | 含义 |
| --- | --- |
| `downloadBeforeStart` | 是否在业务启动前下载 startup 标签资源 |
| `useEditorAssemblies` | 编辑器是否优先使用当前已编译程序集 |
| `clientBuildId` | 客户端基线标识，由发布流程维护 |
| `hotUpdateDlls` | 按依赖顺序加载的 DLL 名称 |
| `aotMetadataDlls` | 当前客户端对应的 AOT 元数据 DLL |
| `entryAssembly` / `entryType` / `entryMethod` | 热更新入口，默认 HotUpdate / HotUpdate.GameEntry / Start |

不要将其他平台、其他客户端基线或其他构建版本的 AOT DLL 混入当前资源包。

### 6.2 YooResourceSettings

位置：`Assets/FrameWork/Resources/YooResourceSettings.asset`。

- `packageName`：资源包名称，默认 `DefaultPackage`。
- `editorSimulate`：编辑器是否使用模拟资源构建。
- `playerMode`：`Offline` 为离线模式，`Host` 为远端资源模式。
- `remoteUrl` / `fallbackRemoteUrl`：正式环境资源地址。
- `testRemoteUrl` / `testFallbackRemoteUrl` 用于测试环境。
- `playerAccessServerUrl` 默认留空，沿用 `FRAMEWORK_TEST` 选择资源环境。填写服务根地址后，Host 模式启动时会先查询玩家渠道，以服务端返回的 `isTrialServer` 选择资源环境。离线和编辑器模拟模式跳过查询。
- URL 支持 `{platform}`、`{client}`、`{package}` 占位符。
- `packageVersion`：固定资源版本；留空时向文件系统请求版本。
- `timeoutSeconds`、`downloadConcurrency`、`downloadRetryCount`：请求及下载参数。

测试模式下测试 URL 留空会报错，不会自动改用正式 URL。资源 URL 与游戏 WebSocket 服务器地址是两套配置。

### 6.3 ConfigData

位置：`Assets/FrameWork/Asset/Base/ConfigData.asset`，通过 YooAsset 加载。

当前类型包含：

- 基础配置：业务版本 `versions`、服务端兼容版本 `serverVersion`、正式服 WebSocket 地址 `serverIp`、调试服 WebSocket 地址 `debugServerIp`。
- 原生平台传输配置（WebGL / 微信小游戏自动使用 WebSocket）：`nativeTransportMode`（支持 `TcpAndKcp`、`Tcp`、`Kcp`、`WebSocket`、`Steam`）、`tcpPort`、`kcpPort`，以及可选的显式地址 `tcpServerIp`、`debugTcpServerIp`、`kcpServerIp`、`debugKcpServerIp`、`steamTargetAddress`。留空时原生 TCP/KCP 地址会自动从正式/调试服地址提取主机并拼接对应端口。

业务入口应先执行：

```csharp
await Config.InitializeAsync();
```

完成后再读取 `Config.ServerIp` 等属性。不要在静态字段初始化时提前读取尚未加载的配置。

## 7. 资源收集与加载

将资源放到 `Assets/FrameWork/Asset` 的业务子目录中，避免直接散放在 Asset 根目录。执行 `FrameWork/YooAsset/配置资源收集`，或通过兼容入口 `FrameWork/更新资源` 更新收集配置。

工具按一级目录补充收集器，默认使用目录打包规则；已有收集器会按 GUID 跟随移动或重命名，并保留已有打包规则和标签。`Dll`、`Ui`、`Xlsx`、`Base` 默认标记为 `startup`。

### 7.1 异步加载与释放

以下示例放在已初始化框架的异步业务方法中；资源名替换为项目实际地址：

```csharp
var prefab = await ABMrg.LoadAsync<UnityEngine.GameObject>("MyPrefab");
var icon = await ABMrg.LoadAsync<UnityEngine.Sprite>("MyIcon");

// 确定没有使用者需要此缓存资源后，再释放对应缓存句柄。
ABMrg.ReleaseAsset<UnityEngine.Sprite>("MyIcon");
```

每次成功的 `LoadAsync<T>`、`Load<T>` 和预加载都会增加引用计数，即使命中缓存也要配对调用 `ReleaseAsset<T>`。只读已有缓存可用 `TryGetLoaded<T>`，只检查地址可用 `HasAsset<T>`。切换场景后默认调用 `ABMrg.UnloadUnusedAssetsAsync()` 卸载未引用的资源包。实例化对象可单独管理。

```csharp
var instance = await ABMrg.InstantiateAsync("MyPrefab", parent);

// 该实例独立持有资源句柄，销毁时由挂载的 lease 释放。
ABMrg.ReleaseInstantiate(instance);
```

不要把普通资源缓存、实例自身持有的句柄和对象池回收混为一件事。对象池回收通常只是停用或重新入池，并不代表资源已经销毁。

### 7.2 WebGL 同步加载限制

WebGL Player 不支持用同步等待阻塞主线程。优先使用 `LoadAsync`；需要调用 `Load<T>` 的代码，应先异步预加载同类型、同地址的资源。

```csharp
await ABMrg.PreloadAsync<UnityEngine.Sprite>(new[] { "IconA", "IconB" });
var icon = ABMrg.Load<UnityEngine.Sprite>("IconA");
```

### 7.3 场景与下载

```csharp
ABMrg.LoadSceneAsync("StartScene",
    progress: value => UnityEngine.Debug.Log(value),
    call: () => UnityEngine.Debug.Log("场景加载完成"),
    failure: error => UnityEngine.Debug.LogException(error));

await ABMrg.DownloadByTagAsync("startup");
```

可通过 `BeforeSceneLoading`、`SceneLoading`、`SceneLoaded`、`SceneLoadingFinished` 接入加载窗口及业务状态。`UiManager.Init` 会设置切场景前隐藏 UI 的回调，自定义时需注意不要误覆盖该行为。

新场景可以在 `Awake` 中调用 `ABMrg.RegisterSceneInitialization(() => ready.Task)`。加载器会等注册的任务完成后再报告 100% 进度。业务入口可用 `FrameworkLauncher.ReportStartupProgress` 更新启动进度。

### 7.4 同名资源按类型加载

`GameResourceAddressRule` 保留文件名短地址。刷新索引或构建资源时会生成 `Assets/FrameWork/Asset/Base/GameResourceAliasTable.json`，使同名文本、音效、图片、预制体按请求类型分别加载。移动或新增同名资源后，请刷新资源索引。同名且同类型时请使用完整资源路径。

## 8. Actor 与 UI

### 8.1 预制体代码生成

选择预制体后执行右键菜单 `FrameWork/预制体/生成代码`。生成路径为 `Assets/FrameWork/Scripts/PrefabScript`。

带 RectTransform 的预制体生成 UiActor 类型，普通预制体使用 Actor。生成代码通常拆为 `.H`、`.Awake`、`.Attr`、`.Extend`、`.Fun` 等部分；优先将手写业务放在 `.Fun` 或独立 partial 文件中，重新生成前检查工具会覆盖哪些文件。

需要绑定的子节点可使用 `AddScripts` 标记，再重新生成组件引用。

### 8.2 等待 Actor 初始化

Actor 构造时会启动异步实例化，`new` 返回并不代表 GameObject 已经准备好。

```csharp
var actor = new MyGeneratedActor(); // 项目中已生成的 Actor 类型
await actor.Initialization;
actor.GetGameObject().SetActive(true);
```

初始化失败会反映到 `Initialization` 任务。需要可靠地等待创建结果时，应等待该任务，而不是一直轮询 GameObject 是否非空。

### 8.3 UI 根节点及窗口

在业务入口中初始化生成的 UI 根节点：

```csharp
await UiManager.InitAsync(new UiRoot());

var window = await UiManager.OpenUi<MyWindow>();
UiManager.HideUi<MyWindow>();   // 隐藏，保留窗口对象
UiManager.RemoveUi<MyWindow>(); // 移除窗口
```

示例中的 UiRoot、MyWindow 必须是项目实际生成的类型，UiRoot 应包含项目所需的层级和 Camera。

同一窗口类型正在打开时，后续调用会等待同一个请求，打开参数以第一次调用为准。隐藏、移除或切场景会使尚未完成的对应请求失效，异步加载结束后窗口不会再弹出。打开失败或请求失效时，调用方应检查返回值是否为 `null`。

隐藏后的窗口默认会在 `UiManager.DefaultAutoDestroyDelaySeconds`（默认 60 秒，采用忽略 `timeScale` 的真实时间）内未被再次打开时自动销毁，并在下一帧通过 `ABMrg.UnloadUnusedAssetsAsync()` 卸载未引用的资源内存；期间若再次调用 `OpenUi` 会自动取消计时。单个窗口可通过 `[UiMode(Mode.Normal, Permanent = true)]` 设为常驻，或通过 `AutoDestroyDelaySeconds` 自定义超时时间（`0` 表示隐藏时立即销毁）。

提示与 UI 特效由业务接入：

```csharp
UiManager.TipsHandler = ShowTipsAsync;
UiManager.UiFxHandler = ShowUiFxAsync;
```

两个处理方法分别返回 `UniTask`，参数分别为 `(string text)` 和 `(string effectName, float seconds)`。未设置处理器时调用 `ShowTips` 或 `ShowUiFx` 会抛出异常。

## 9. 配置表

| 内容 | 路径 |
| --- | --- |
| XLSX 源文件 | `Assets/FrameWork/Xlsx` |
| 运行时数据 | `Assets/FrameWork/Asset/Xlsx` |
| 生成代码 | `Assets/FrameWork/Scripts/Xlsx` |

表格基本格式为第一行描述、第二行类型、第三行字段名，第四行开始是数据。执行 `FrameWork/配置表/生成所有配置表代码`，等待 Unity 编译后生成每张表的 `XlsxAsset_表名.asset` 和预加载清单 `AllXlsxAssets.json`。每一行是继承自 ScriptableObject 的子资源，按表格顺序保存在资产的 `Rows` 中。

在业务管理器和查询类的静态初始化触发前，先预加载配置表：

```csharp
await FrameWork.Tool.LoadAllXlsx();
```

随后通过 `Xlsx_表名_Query.data` 直接取得资产中的列表，或通过 `XlsxDataAsOneKey` 按主键查询。旧表可继续使用原文本资产，重新生成并验证后可清理对应的旧文本资产，再执行一次生成以刷新清单。修改表格结构后，需要同时发布匹配的 HotUpdate DLL 与 YooAsset 配置数据。

以仓库内的 Test 表为例，`Xlsx_Test` 是行类型，`XlsxAsset_Test.Rows` 保存行对象列表，预加载后可通过 `Xlsx_Test_Query.data` 直接使用该列表。业务代码应把列表和行对象当作只读配置，避免原地修改后影响其他使用方或让查询索引与列表不同步。

## 10. 网络接入

连接入口是 `FrameWork.Net.GameNet`，配置初始化完成后可按业务需要调用 `Connect()`、`Connect(address)`、原生双通道 `ConnectTcpAndKcp(tcpAddress, kcpAddress)`（WebGL 自动回退为 WebSocket）或 Steam 传输 `ConnectSteam(hostSteamId)` / `ConnectSteam(steamAddress)`。前后台恢复可调用 `ReconnectAfterResume()`，断开使用 `Disconnect()`。

主要组件：

| 类型 | 作用 |
| --- | --- |
| NetworkRoomManager | 房间进入、退出、场景切换等 |
| NetworkManager | 网络对象创建、注册、集中 Tick 驱动与回收 |
| NetworkIdentity | 网络对象及控制权身份 |
| NetworkBehaviour | 网络行为基类 |
| NetworkTransform | 位置等变换同步（含紧凑编解码与快照时间轴插值） |
| NetworkAnimator / NetworkSpineAnimator | 动画同步 |
| NetworkSyncVars / SyncVar | 同步变量 |
| NetworkVoiceManager | 语音采集、编码和播放 |
| NetworkQualityMonitor | 全局网络质量监控与 NTP 风格服务端时钟同步，按 RTT 与队列状态动态输出 AI 降频倍率与快照额外缓冲 |
| SteamNetTransport / ISteamLobbyService | Steam 网络传输层（`steam://<HostSteamId>`）与大厅服务接口，通过 `SteamNetTransport.RegisterBackendFactory(...)` 注入 SDK 后端 |
| NetTransportRegistry | 网络传输层注册与选择管理 |

`ClientRpc` 用于房间对象 RPC。被标记的方法必须返回 void，参数类型应在当前 RPC 分发器支持范围内；编译后的 `NetRpcILPostProcessor` Weaver 自动注入发送逻辑。`IncludeSender=false` 为本端先执行、转发给其他端；true 为本端也等待服务端回包执行。

业务规则通过 `NetworkIntegration` 接入，包括错误提示、首次登录的新手房间、地图准备、生成物配置、Spine 动画抑制及父节点解析。框架不会自动推断项目的关卡、掉落、UI 或布局规则。

游戏项目可在 `GameEntry` 中设置这些业务钩子。`ServerTime` 从网络响应校时，未同步时使用本机 UTC，按 UTC+8 计算游戏日期。`GameNet` 保留 HTTP、WebSocket 和原生传输模式。服务端需单独构建部署。

## 11. 跨平台视频播放

视频播放模块位于 `Assets/FrameWork/Tool/Video`，核心组件为 `FrameWork.Video.FrameworkVideoPlayer`（示例场景见 `Assets/FrameWork/Scenes/TestVideo.unity`）：

- **后端自动切换**：Windows / Windows Editor / Android 默认优先使用免费 LGPL 的 `LibVLC`（三缓冲零拷贝帧上传，支持全格式、流畅 Seek 以及 `http(s)://`、`rtsp://`、`rtmp://` 等网络流）；WebGL / 微信小游戏及其他平台自动无缝回退到 Unity 内置 `VideoPlayer`。
- **显示目标**：支持绑定 UI `RawImage` 或 3D `Renderer`（可二选一或同时绑定），自带自定义 Inspector（`FrameworkVideoPlayerEditor`）支持编辑模式下直接在面板内预览播放。
- **常用接口**：`Play(source, isLoop)`、`Pause()`、`Resume()`、`Stop()`、`Seek(normalizedProgress)`、`SetTimeMs(timeMs)`、`SetVolume(value01)`、`SetMute(isMuted)`、`SetPlaybackRate(rate)`、`SetLoop(isLoop)`，支持绝对路径、`StreamingAssets` 相对路径与网络流地址；提供 `OnPrepared`、`OnCompleted`、`OnLoopPointReached`、`OnSeekCompleted`、`OnTimeChanged`、`OnBuffering`、`OnError` 事件。
- **启动预热**：建议在启动或登录界面调用 `LibVlcRuntime.PrewarmInBackground()` 或 `await LibVlcRuntime.PrewarmAsync()`，消除首次播放视频时的主线程卡顿。
- **打包集成**：`LibVlcBuildProcessor` 在 Windows 64 位构建完成后会自动将 `Assets/FrameWork/Plugins/LibVLC/Native~/win-x64` 与 LGPL 声明复制到 `<Build>_Data/LibVLC/win-x64/`，不污染 WebGL / 微信小游戏包体；Android 直接通过 `libvlc-all-3.7.8.aar` 打包。

## 12. 编辑器辅助与 Steam 打包上传

### 12.1 资源优化面板

菜单入口：`FrameWork/资源优化面板`（源码位于 `Assets/FrameWork/Editor/AssetOptimizer`）。

- **扫描范围**：默认扫描 `Assets/FrameWork/Asset`（支持自定义根目录与排除目录，设置自动持久化）。
- **检查类别**：
  - **纹理**：Read/Write 开启、UI 纹理开启 MipMap、超限 MaxSize、未压缩、无用 Alpha 通道、非 2 次幂（NPOT）。
  - **音频**：长/中/短音频加载方式（Streaming / CompressedInMemory / DecompressOnLoad）、长音频 PCM 压缩、Force To Mono。
  - **模型**：Read/Write 开启、网格压缩、导入多余相机/灯光、网格优化、动画压缩。
  - **预制体与材质**：Missing Script、无用 `RaycastTarget`、材质残留废弃属性。
  - **大文件**：超过阈值（默认 5 MB）的资源文件预警。
- **处理能力**：支持按分类、严重级别、仅看可自动修复、关键词筛选与分页浏览，并支持单条或批量一键自动修复。

### 12.2 Steam 打包上传面板

菜单入口：`FrameWork/Steam 打包上传面板`（源码位于 `Assets/FrameWork/Editor/SteamDeploy`）。

- **配置管理**：配置保存在 `ProjectSettings/SteamDeployConfig.json`（首次加载会自动读取根目录 `steam_appid.txt` 作为默认 AppID）；支持 Windows 64-bit、Linux 64-bit、macOS 目标平台，默认构建输出到 `Builds/Steam/v<版本>_<时间戳>/` 并写入 `steam_build_meta.json`，支持排除规则（默认排除 `*.pdb`、`*_BurstDebugInformation_DoNotShip*` 等调试目录）。
- **SteamCMD 账号验证**：支持配置 `steamcmd.exe` 路径与开发者账号，直接在面板中填入密码或 Steam Guard 验证码执行账号验证，也支持点击「弹窗登录」完成首次交互授权。
- **打包与上传**：支持单独打包、从历史构建列表中选择指定版本生成 VDF 并上传到指定 Branch，或一键打包并上传，实时输出脱敏后的 SteamCMD 日志。

## 13. 打包与发布

### 13.1 首次发布或原生客户端变更

1. 切换正确的平台、环境和 SDK 配置。
2. 检查服务器地址、资源 URL、包名及启动入口。
3. 执行 `FrameWork/发布/准备新的客户端基线（含 AOT）`。
4. 等待本地解释器安装、脚本编译、HybridCLR 代码生成、AOT 元数据整理和资源构建完成。
5. 使用对应平台的构建流程生成安装包；微信小游戏继续使用微信 SDK 导出流程。
6. 在真实 Player 中验证 DLL 加载、资源下载、登录和主要业务流程。

准备流程会检查是否能复用现有基线。需要明确重新生成时，使用 `FrameWork/发布/强制重建客户端基线（含 AOT）`。

**准备客户端基线并不等于已经生成并发布最终安装包。** 构建过程中应先处理 Console 中最早的错误，不要只看后续 DLL 缺失提示。

### 13.2 基线兼容的热更新

业务或资源修改后执行 `FrameWork/发布/发布热更新版本（DLL 和资源）`。工具会检查客户端基线、重新编译和复制热更新 DLL，并构建发布资源。

当前发布主目录结构为：

```text
Publish/<平台>/<客户端基线ID>/<资源包名>/
```

发布流程还保存历史版本及差异清单，避免重复发布同一资源版本。资源与清单先写入，版本指针后更新。

生成本地 Publish 目录不代表已经上传 CDN。部署时应保持目录结构，并使配置中的远端 URL 指向实际资源目录。旧 Addressables 的 catalog 和 bundle 不能直接用作 YooAsset 发布资源。

### 13.3 哪些修改需要新客户端

| 修改 | 处理方式 |
| --- | --- |
| HotUpdate 内业务代码、动态配置或资源 | 基线兼容时可发布热更新 |
| Bootstrap、AOT 插件或原生库 | 重新准备基线并构建客户端 |
| 嵌入安装包的 Resources、启动场景或构建设置 | 检查基线；输入变化时重建客户端 |
| 新平台或不同客户端版本的 AOT 元数据 | 使用对应平台和对应基线重新生成 |
| 引入原生接口、调整插件程序集边界 | 单独确认兼容性，不默认当作纯业务热更 |

## 14. 验证与常见问题

可在控制台的“校验与诊断”页运行项目资源检查、热更新边界检查、启动检查或编译当前平台 Player 脚本。

编辑器运行通过，只能说明编辑器路径正常；正式发布仍需检查 WebGL/IL2CPP 的脚本编译、原生构建和真实运行。

| 现象 | 检查方式 |
| --- | --- |
| 缺少 `Data~/hybridclr_version.json` | 检查 HybridCLR 对应版本的完整 Data~ 目录；同时保留 NetStandard 参考程序集 |
| Player 编译找不到 `WX` | 检查微信 SDK 的程序集引用和平台条件；Game 已使用 SDK asmdef GUID 引用 |
| Duplicate references: Wx / WxEditor | 同一 SDK 不要同时保留名称和 GUID 两种引用 |
| 找不到 HotUpdate.dll | 先修复最早的 Player 编译错误，确认当前平台 DLL 实际生成 |
| 提示 Config 未初始化 | 在业务代码访问配置前等待 `Config.InitializeAsync()` |
| UI 或 Actor 的 GameObject 为空 | 等待 `Initialization` 或 `UiManager.InitAsync`，并检查真实初始化异常 |
| WebGL 同步加载异常 | 改用异步加载，或先预加载同类型资源 |
| YooAsset 地址重复 | 刷新索引，检查收集器的地址规则和同名同类型资源的完整路径 |
| 发布提示客户端输入已变化 | 重新准备客户端基线，不要直接沿用旧 AOT 元数据 |
| 修改框架后游戏画面没有变化 | 程序集、异步初始化、资源和发布检查等底层更新不会自动改变业务界面 |

## 15. 维护约定

- 修改生成代码前区分自动生成部分与手写 partial 文件。
- 配置表数据、生成代码和对应 DLL 应保持版本一致。
- DLL、AOT 元数据、资源清单和客户端基线应成套管理，不手工混用历史输出。
- Game 项目的服务器配置、业务入口和兼容代码不能直接被框架示例覆盖。
- 框架差异同步后，至少检查编辑器编译、目标平台 Player 编译、热更新边界及启动流程。
- `Library`、`Temp` 和验证输出属于生成内容；资源和脚本的 `.meta` 属于引用身份，应正确保留。

旧版同步记录保留在 `Sync/20261028`。迁移方向和版本不同，请勿直接重跑历史同步脚本。

## 16. 编辑器依赖与原生插件

- **编辑器依赖** 中，Odin（`Sirenix`）和 `NodeGraphProcessor` 位于 `Assets/FrameWork/Plugins`。复制模块时保留相应插件目录及其 `.meta`。
- **NetRPC 代码生成** 通过 `Packages/manifest.json` 声明的 `com.unity.nuget.mono-cecil` 获取 Mono.Cecil。同步框架后若 `Unity.NetRpc.CodeGen` 找不到 Mono.Cecil，检查该包是否已解析。
- **寻路模块 (`FrameWork.Pathfinding`)** 位于 `Assets/FrameWork/Plugins/Pathfinding`，属于 AOT 程序集并由 `HotUpdate.asmdef` 引用，依赖 `com.unity.burst`、`com.unity.collections`、`com.unity.mathematics`。详细 API 与基准测试入口见 `Assets/FrameWork/Plugins/Pathfinding/README.md`。
- **视频原生库 (`LibVLC`)** 位于 `Assets/FrameWork/Plugins/LibVLC`（LGPL 许可，含 `Managed/LibVLCSharp.dll`、Windows `Native~/win-x64`、Android `libvlc-all-3.7.8.aar`），属于 AOT/原生依赖，新增或升级需重新准备客户端基线并构建安装包。
- **Steamworks.NET** 位于 `Assets/FrameWork/Plugins/com.rlabrecque.steamworks.net`，拥有独立 Runtime/Editor 程序集，属于 AOT 原生依赖；根目录 `steam_appid.txt` 供本地调试及 Steam 打包面板读取。

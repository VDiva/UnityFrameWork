using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HybridCLR;
using UnityEngine;
using UnityEngine.Scripting;

namespace FrameWork
{
    /// <summary>启动场景唯一入口：资源初始化 → 更新下载 → AOT 元数据 → DLL → 游戏。</summary>
    [DefaultExecutionOrder(-10000)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, null, "FrameWork.Runtime", null)]
    public sealed class FrameworkLauncher : MonoBehaviour
    {
        private static FrameworkLauncher _instance;
        private UniTaskCompletionSource _launch;
        private float _progress;
        private string _stage;
        private bool _failed;
        private bool _canRetry;
        private StartupFallbackOverlay _overlay;
        public static bool HotUpdateStarted { get; private set; }
        public static event Action<float, string> ProgressChanged;
        public static event Action<Exception> LaunchFailed;

        /// <summary>独立挂载启动兜底 IMGUI，启动完成后即销毁，避免 DontDestroyOnLoad 常驻空跑 OnGUI。</summary>
        [AddComponentMenu("")]
        private sealed class StartupFallbackOverlay : MonoBehaviour
        {
            internal FrameworkLauncher Owner;
            private void OnGUI() => Owner?.DrawFallbackPanel();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            HotUpdateStarted = false;
            ProgressChanged = null;
            LaunchFailed = null;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            if (_instance == this) LaunchAsync().Forget(Debug.LogException);
        }

        private void SetPanelVisible(bool visible)
        {
            if (visible)
            {
                if (_overlay == null)
                {
                    _overlay = gameObject.AddComponent<StartupFallbackOverlay>();
                    _overlay.Owner = this;
                }
            }
            else if (_overlay != null)
            {
                Destroy(_overlay);
                _overlay = null;
            }
        }

        private void DrawFallbackPanel()
        {
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            GUI.Box(screen, GUIContent.none);
            float width = Mathf.Min(420, screen.width * 0.9f);
            GUILayout.BeginArea(new Rect((screen.width - width) / 2, screen.height * 0.32f, width, 200), GUI.skin.box);
            GUILayout.Label("Game startup", GUI.skin.label);
            GUILayout.Space(8);
            GUILayout.Label(_stage);
            GUILayout.Box($"{Mathf.RoundToInt(_progress * 100)}%");
            if (_failed)
            {
                GUILayout.Label(_canRetry ? "Check your connection and try again." : "Please restart the game.");
                if (_canRetry && GUILayout.Button("Retry")) LaunchAsync().Forget(Debug.LogException);
            }
            GUILayout.EndArea();
        }

        private void ReportProgress(float progress, string panelStage, string eventStage)
        {
            _progress = Mathf.Clamp01(progress);
            _stage = panelStage;
            try { ProgressChanged?.Invoke(_progress, eventStage); }
            catch (Exception error) { Debug.LogException(error); }
        }

        public UniTask LaunchAsync(bool forceLoadDllInEditor = false)
        {
            if (_launch != null) return _launch.Task;
            var completion = _launch = new UniTaskCompletionSource();
            SetPanelVisible(ProgressChanged == null);
            _failed = false;
            _canRetry = false;
            LaunchCore(completion, forceLoadDllInEditor).Forget();
            return completion.Task;
        }

        private async UniTask LaunchCore(UniTaskCompletionSource completion, bool forceLoadDll)
        {
            try
            {
                var settings = Resources.Load<FrameworkBootSettings>("FrameworkBootSettings");
                if (settings == null) throw new InvalidOperationException("缺少 FrameworkBootSettings，请执行初始化菜单。");
                ReportProgress(0, "Checking resource version", "初始化资源与版本");
                await ABMrg.Init();
                ReportProgress(0.08f, "Downloading resources", "下载基础资源更新");
                if (settings.downloadBeforeStart)
                    await ABMrg.DownloadByTagAsync("startup", p => ReportProgress(0.08f + p * 0.08f, "Downloading resources", "下载基础资源更新"));
                Assembly entryAssembly = FindLoadedAssembly(settings.entryAssembly);
                bool useHybridCLR = ShouldUseHybridCLR(settings, entryAssembly, forceLoadDll);
                Debug.Log($"[Startup] HybridCLR code hot-update {(useHybridCLR ? "ENABLED" : "DISABLED (AOT)")}");

                if (useHybridCLR)
                {
                    ReportProgress(0.16f, "Preparing game runtime", "加载游戏程序");
                    string[] hotDlls = settings.hotUpdateDlls ?? Array.Empty<string>();
                    var loadedAssemblies = new Assembly[hotDlls.Length];
                    var hotData = new byte[hotDlls.Length][];
                    var requests = new List<UniTask>();
                    // 下载可并行，加载顺序仍由配置决定。单项取完字节就释放，其他项失败也不会泄漏引用。
                    for (int i = 0; i < hotDlls.Length; i++)
                    {
#if UNITY_EDITOR
                        if (settings.useEditorAssemblies && !forceLoadDll)
                            loadedAssemblies[i] = FindLoadedAssembly(System.IO.Path.GetFileNameWithoutExtension(hotDlls[i]));
#endif
                        if (loadedAssemblies[i] == null)
                            requests.Add(ReadDllAsync(hotDlls[i], hotData, i));
                    }
#if ENABLE_IL2CPP && !UNITY_EDITOR
                    string[] aotDlls = settings.aotMetadataDlls ?? Array.Empty<string>();
                    var aotData = new byte[aotDlls.Length][];
                    for (int i = 0; i < aotDlls.Length; i++)
                        requests.Add(ReadDllAsync(aotDlls[i], aotData, i));
#endif
                    await UniTask.WhenAll(requests);
                    ReportProgress(0.24f, "Loading game code", "加载热更新程序集");
#if ENABLE_IL2CPP && !UNITY_EDITOR
                    for (int i = 0; i < aotDlls.Length; i++)
                    {
                        var code = RuntimeApi.LoadMetadataForAOTAssembly(aotData[i], HomologousImageMode.SuperSet);
                        if (code != LoadImageErrorCode.OK && code != LoadImageErrorCode.HOMOLOGOUS_ASSEMBLY_HAS_LOADED)
                            throw new InvalidOperationException($"AOT 元数据加载失败：{aotDlls[i]} / {code}");
                    }
#endif
                    entryAssembly = null;
                    for (int i = 0; i < hotDlls.Length; i++)
                    {
                        var assembly = loadedAssemblies[i] ??= Assembly.Load(hotData[i]);
                        if (assembly.GetName().Name == settings.entryAssembly) entryAssembly = assembly;
                    }
#if !UNITY_EDITOR
                    // 动态加载 DLL 后 Unity 不会自动执行这些启动回调，需在业务入口前补齐。
                    InitializeHotUpdateAssemblies(loadedAssemblies);
#endif
                }
                else
                {
                    ReportProgress(0.24f, "Loading game code", "加载程序集");
                }

                if (entryAssembly == null)
                    throw new InvalidOperationException($"找不到入口程序集：{settings.entryAssembly}");
                var type = entryAssembly.GetType(settings.entryType, true);
                var method = type?.GetMethod(settings.entryMethod, BindingFlags.Public | BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                if (method == null) throw new MissingMethodException($"找不到热更新入口 {settings.entryType}.{settings.entryMethod}()");
                ReportProgress(0.32f, "Starting game", "启动游戏");
                object result = method.Invoke(null, null);
                if (result is UniTask task) await task;
                else if (result is System.Threading.Tasks.Task standardTask) await standardTask;
                else if (method.ReturnType != typeof(void))
                    throw new InvalidOperationException("热更新入口必须返回 void、UniTask 或 Task。");
                HotUpdateStarted = true;
                SetPanelVisible(false);
                ReportProgress(1f, "Ready", "启动完成");
                completion.TrySetResult();
            }
            catch (Exception error)
            {
                var actual = error is TargetInvocationException invocation && invocation.InnerException != null
                    ? invocation.InnerException : error;
                _launch = null;
                _failed = true;
                _canRetry = _progress < 0.24f && (actual is ABMrg.ResourceOperationException ||
                    actual is Cysharp.Threading.Tasks.UnityWebRequestException ||
                    actual is InvalidOperationException ||
                    actual is TimeoutException);
                _stage = _canRetry ? "Could not check or download resources." : "Game startup failed.";
                if (LaunchFailed == null)
                    SetPanelVisible(true);
                try { LaunchFailed?.Invoke(actual); } catch (Exception callbackError) { Debug.LogException(callbackError); }
                completion.TrySetException(actual);
            }
        }

        private static async UniTask ReadDllAsync(string name, byte[][] data, int index)
        {
            var asset = await ABMrg.LoadAsync<TextAsset>(name);
            try { data[index] = asset.bytes; }
            finally { ABMrg.ReleaseAsset<TextAsset>(name); }
        }

        [Preserve]
        public static void ReportStartupProgress(float progress, string stage)
        {
            Debug.Log($"[Startup] {stage} at {Time.realtimeSinceStartup:F2}s");
            if (_instance != null) _instance.ReportProgress(progress, stage, stage);
            else ProgressChanged?.Invoke(Mathf.Clamp01(progress), stage);
        }

        [Preserve]
        public static void MarkHotUpdateStarted() => HotUpdateStarted = true;

        private static Assembly FindLoadedAssembly(string assemblyName)
        {
            if (string.IsNullOrEmpty(assemblyName)) return null;
            return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(
                a => string.Equals(a.GetName().Name, assemblyName, StringComparison.Ordinal));
        }

        private static bool ShouldUseHybridCLR(FrameworkBootSettings settings, Assembly loadedEntryAssembly, bool forceLoadDll)
        {
#if UNITY_EDITOR
            if (!IsHybridCLREnabledInEditor())
                return false;
            return forceLoadDll || !settings.useEditorAssemblies || loadedEntryAssembly == null;
#else
            // 未开启 HybridCLR 时，入口程序集（如 HotUpdate）已随主包 AOT 编译并加载到 AppDomain 中；
            // 开启 HybridCLR 时，入口程序集在构建阶段会被剔除，此处为 null，需走 AOT 元数据补充 + 热更 DLL 加载流程。
            return loadedEntryAssembly == null;
#endif
        }

#if UNITY_EDITOR
        private static bool IsHybridCLREnabledInEditor()
        {
            var settingsType = Type.GetType("HybridCLR.Settings.HybridCLRSettings, HybridCLR.Editor");
            if (settingsType == null) return false;
            var instanceProp = settingsType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            var instance = instanceProp?.GetValue(null);
            if (instance == null) return false;
            var enableField = settingsType.GetField("enable", BindingFlags.Public | BindingFlags.Instance);
            return enableField != null && enableField.GetValue(instance) is bool enabled && enabled;
        }
#endif

        private static void InitializeHotUpdateAssemblies(IEnumerable<Assembly> assemblies)
        {
            var phases = new[]
            {
                RuntimeInitializeLoadType.SubsystemRegistration,
                RuntimeInitializeLoadType.AfterAssembliesLoaded,
                RuntimeInitializeLoadType.BeforeSplashScreen,
                RuntimeInitializeLoadType.BeforeSceneLoad,
                RuntimeInitializeLoadType.AfterSceneLoad
            };
            var byPhase = new Dictionary<RuntimeInitializeLoadType, List<MethodInfo>>(phases.Length);
            foreach (var phase in phases) byPhase[phase] = new List<MethodInfo>();

            var attrType = typeof(RuntimeInitializeOnLoadMethodAttribute);
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                if (types == null) continue;

                foreach (var t in types)
                {
                    if (t == null || t.IsInterface || t.IsEnum || t.IsGenericTypeDefinition) continue;
                    // 跳过编译器生成的异步状态机和闭包。
                    string typeName = t.Name;
                    if (string.IsNullOrEmpty(typeName) || typeName[0] == '<') continue;

                    var methods = t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < methods.Length; i++)
                    {
                        var method = methods[i];
                        if (method.IsSpecialName) continue;
                        var attrs = method.GetCustomAttributes(attrType, false);
                        if (attrs == null || attrs.Length == 0) continue;
                        var attr = attrs[0] as RuntimeInitializeOnLoadMethodAttribute;
                        if (attr != null && byPhase.TryGetValue(attr.loadType, out var list))
                            list.Add(method);
                    }
                }
            }

            foreach (var phase in phases)
            {
                foreach (var method in byPhase[phase])
                {
                    if (method.GetParameters().Length != 0 || method.ReturnType != typeof(void) || method.ContainsGenericParameters)
                        throw new InvalidOperationException("热更新启动回调必须是无参数的静态 void 方法：" + method);
                    method.Invoke(null, null);
                }
            }
        }
    }
}

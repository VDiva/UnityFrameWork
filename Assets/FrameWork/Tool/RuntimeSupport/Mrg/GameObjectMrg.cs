using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using FrameWork;
using FrameWork.Script.Role;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrameWork.Script.Mrg
{
    public class GameObjectMrg : SingletonAsMono<GameObjectMrg>
    {
        private static readonly List<Camera> _cameraScratch = new List<Camera>(4);
        Dictionary<string, ObjectPool<GameObject>> _actorsPool = new Dictionary<string, ObjectPool<GameObject>>();
        private readonly List<GameObject> _goList = new List<GameObject>();
        private readonly Dictionary<GameObject, int> _goIndex = new Dictionary<GameObject, int>();
        private static UniTaskCompletionSource _pendingFailedBundleCleanup;
        private Transform _inactiveSpawnRoot;
        private bool _isDestroyed;

        /// <summary>
        /// 清理 YooAsset 中零引用的失败资源包，确保旧 AOT 客户端在单次下载失败后也能重新发起下载。
        /// </summary>
        internal static UniTask EvictFailedBundlesAsync()
        {
            if (_pendingFailedBundleCleanup != null)
                return _pendingFailedBundleCleanup.Task;

            var completion = new UniTaskCompletionSource();
            _pendingFailedBundleCleanup = completion;
            EvictFailedBundlesCoreAsync(completion).Forget();
            return completion.Task;
        }

        private static async UniTask EvictFailedBundlesCoreAsync(UniTaskCompletionSource completion)
        {
            try
            {
                await ABMrg.UnloadUnusedAssetsAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameObjectMrg] 清理失败资源包异常：{ex.Message}");
            }
            finally
            {
                _pendingFailedBundleCleanup = null;
                completion.TrySetResult();
            }
        }

        protected override void Awake()
        {
            base.Awake();
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        protected override void OnApplicationQuit()
        {
            _isDestroyed = true;
            base.OnApplicationQuit();
        }

        protected override void OnDestroy()
        {
            _isDestroyed = true;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            base.OnDestroy();
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            PruneDestroyedTrackedObjects();
        }

        private void PruneDestroyedTrackedObjects()
        {
            if (_goList.Count == 0)
                return;

            int writeIndex = 0;
            for (int readIndex = 0; readIndex < _goList.Count; readIndex++)
            {
                GameObject go = _goList[readIndex];
                if (go == null)
                    continue;
                _goList[writeIndex++] = go;
            }

            if (writeIndex == _goList.Count)
                return;

            _goList.RemoveRange(writeIndex, _goList.Count - writeIndex);
            _goIndex.Clear();
            for (int i = 0; i < _goList.Count; i++)
                _goIndex[_goList[i]] = i;
        }

        private static void MoveToActiveSceneIfNeeded(GameObject go)
        {
            if (go == null) return;
            var activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded && go.scene != activeScene)
                SceneManager.MoveGameObjectToScene(go, activeScene);
        }

        private static bool IsInUnloadingScene(GameObject go)
        {
            if (go == null) return true;
            var scene = go.scene;
            return scene.IsValid() && !scene.isLoaded;
        }

        private void TrackActiveObject(GameObject go)
        {
            if (go == null || _goIndex.ContainsKey(go))
                return;
            _goIndex[go] = _goList.Count;
            _goList.Add(go);
        }

        private void UntrackActiveObject(GameObject go)
        {
            if (go == null || !_goIndex.TryGetValue(go, out int idx))
                return;
            int lastIdx = _goList.Count - 1;
            if (idx != lastIdx)
            {
                GameObject moved = _goList[lastIdx];
                _goList[idx] = moved;
                if (moved != null)
                    _goIndex[moved] = idx;
            }
            _goList.RemoveAt(lastIdx);
            _goIndex.Remove(go);
        }

        private ObjectPool<GameObject> GetOrCreatePool(string id)
        {
            if (!_actorsPool.TryGetValue(id, out ObjectPool<GameObject> pool))
            {
                pool = Application.isBatchMode
                    ? new ObjectPool<GameObject>(() => CreateInactive(id), 50)
                    : new ObjectPool<GameObject>(() => CreateInactive(id));
                _actorsPool[id] = pool;
            }
            return pool;
        }

        private async UniTask<GameObject> CreateInactive(string id, CancellationToken cancellationToken = default)
        {
            if (_inactiveSpawnRoot == null)
            {
                var root = new GameObject("InactiveSpawnRoot");
                root.SetActive(false);
                root.transform.SetParent(transform, false);
                _inactiveSpawnRoot = root.transform;
            }

            // 资源层已处理普通下载重试，清理失败资源包后只额外重试一次。
            const int retryCount = 1;
            int maxAttempts = !ABMrg.IsInitialized || ABMrg.HasAsset<GameObject>(id) ? retryCount + 1 : 1;
            Exception lastError = null;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (this == null || _isDestroyed)
                    throw new OperationCanceledException("GameObjectMrg 已销毁");
                try
                {
                    // 在禁用的父节点下实例化，避免 OnEnable 和特效在出生坐标设置前执行。
                    var instance = await ABMrg.InstantiateAsync(id, _inactiveSpawnRoot, cancellationToken);
                    if (this == null || _isDestroyed)
                    {
                        ABMrg.ReleaseInstantiate(instance);
                        throw new OperationCanceledException("GameObjectMrg 已销毁");
                    }
                    if (instance != null)
                        instance.SetActive(false);
                    return instance;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    await EvictFailedBundlesAsync();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (attempt >= maxAttempts || this == null || _isDestroyed)
                        throw;

                    Debug.LogWarning($"[GameObjectMrg] 实例化资源失败，准备第 {attempt}/{retryCount} 次重试：{id}，{ex.Message}");
                    await UniTask.Delay(TimeSpan.FromSeconds(0.4 * attempt), ignoreTimeScale: true, cancellationToken: cancellationToken);
                }
            }
            throw lastError ?? new InvalidOperationException("实例化资源失败：" + id);
        }

        /// <summary>预热指定预制体的对象池，池中空闲数量已满足则直接跳过。</summary>
        public async UniTask PrewarmAsync(string id, int count, RoleType type = RoleType.Fx, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(id) || count <= 0 || this == null)
                return;

            var pool = GetOrCreatePool(id);
            int need = count - pool.GetSize();
            for (int i = 0; i < need; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (this == null)
                    return;

                GameObject go = null;
                try
                {
                    go = await CreateInactive(id, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GameObjectMrg] 预热预制体失败：{id}，{ex.Message}");
                    return;
                }

                if (go == null)
                    continue;

                if (this == null || cancellationToken.IsCancellationRequested)
                {
                    Destroy(go);
                    cancellationToken.ThrowIfCancellationRequested();
                    return;
                }

                if (!go.TryGetComponent<RoleId>(out var roleId))
                    roleId = go.AddComponent<RoleId>();
                roleId.objectName = id;
                roleId.roleType = type;
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.zero;
                if (!pool.EnQueue(go))
                    Destroy(go);
            }
        }

        public sealed class PrewarmEntry
        {
            public readonly string Id;
            public readonly int Count;
            public readonly RoleType Type;

            public PrewarmEntry(string id, int count, RoleType type = RoleType.Fx)
            {
                Id = id;
                Count = count;
                Type = type;
            }
        }

        /// <summary>按受控并发批量预热对象池，避免进入关卡时瞬间拉高并发或主线程卡顿。</summary>
        public async UniTask PrewarmBatchAsync(IReadOnlyList<PrewarmEntry> plan, CancellationToken cancellationToken = default)
        {
            if (plan == null || plan.Count == 0 || this == null)
                return;

            int maxConcurrency = Math.Max(1,
#if UNITY_WEBGL && !UNITY_EDITOR
                Mathf.Clamp(ABMrg.WebGLMaxConcurrentRequests, 1, 4)
#else
                6
#endif
            );

            var batch = new List<UniTask>(maxConcurrency);
            for (int i = 0; i < plan.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = plan[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Count <= 0)
                    continue;

                if (_actorsPool.TryGetValue(item.Id, out var existingPool) && existingPool.GetSize() >= item.Count)
                    continue;

                batch.Add(PrewarmAsync(item.Id, item.Count, item.Type, cancellationToken));
                if (batch.Count >= maxConcurrency)
                {
                    await UniTask.WhenAll(batch);
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
                await UniTask.WhenAll(batch);
        }

        public async UniTask<GameObject> Dequeue(string id, RoleType type = RoleType.Other, bool activate = true)
        {
            var pool = GetOrCreatePool(id);

            var g = await pool.DeQueue();
            if (g != null)
            {
                if (type != RoleType.Fx && type != RoleType.DiaoLuo)
                    TrackActiveObject(g);
                if (!g.TryGetComponent<RoleId>(out var roleId))
                    roleId = g.AddComponent<RoleId>();
                g.transform.SetParent(null);
                // 对象在 DontDestroyOnLoad 下的对象池/隐藏节点中创建或缓存，SetParent(null) 仍会停留在 DontDestroyOnLoad，
                // 必须迁回当前活动场景，避免未挂载到场景节点的对象跨场景残留。
                MoveToActiveSceneIfNeeded(g);
                roleId.objectName = id;
                roleId.roleType = type;
                g.SetActiveAsCheck(activate);
                return g;
            }

            var go = await CreateInactive(id);
            if (!go.TryGetComponent<RoleId>(out var roleType))
                roleType = go.AddComponent<RoleId>();
            go.transform.SetParent(null);
            MoveToActiveSceneIfNeeded(go);
            roleType.objectName = id;
            roleType.roleType = type;
            go.SetActiveAsCheck(activate);
            if (type != RoleType.Fx && type != RoleType.DiaoLuo)
                TrackActiveObject(go);
            return go;
        }

        public void Enqueue(GameObject go)
        {
            if (go == null) return;
            UntrackActiveObject(go);
            if (this == null || _isDestroyed || !gameObject.scene.isLoaded || IsInUnloadingScene(go))
                return;

            bool hasRole = go.TryGetComponent<RoleId>(out var roleId);
            if (hasRole && roleId.roleType == RoleType.Player)
                DetachPlayerCameras(go);
            go.SetActiveAsCheck(false);
            if (hasRole && !string.IsNullOrEmpty(roleId.objectName) &&
                _actorsPool.TryGetValue(roleId.objectName, out ObjectPool<GameObject> pool))
            {
                go.transform.SetParent(transform);
                go.transform.localPosition = Vector3.zero;
                if (!pool.EnQueue(go))
                    Destroy(go);
            }
            else
            {
                Destroy(go);
            }
        }


        /// <summary>场景摄像机不能跟随玩家进入跨场景对象池。</summary>
        public static void DetachPlayerCameras(GameObject player)
        {
            if (player == null || IsInUnloadingScene(player)) return;
            _cameraScratch.Clear();
            player.GetComponentsInChildren(true, _cameraScratch);
            for (int i = 0; i < _cameraScratch.Count; i++)
            {
                Camera camera = _cameraScratch[i];
                if (camera == null || !camera.CompareTag("MainCamera") || camera.gameObject == player)
                    continue;
                DetachSceneCamera(camera);
            }
            _cameraScratch.Clear();
        }

        public static void DetachSceneCamera(Camera camera)
        {
            if (camera == null || IsInUnloadingScene(camera.gameObject)) return;
            camera.transform.SetParent(null, true);
            // 兼容此前已随玩家进入 DontDestroyOnLoad 的摄像机，切图时由旧场景卸载。
            var scene = SceneManager.GetActiveScene();
            if (scene.IsValid() && scene.isLoaded && camera.gameObject.scene != scene)
                SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
        }

        public List<GameObject> GetAllGo()
        {
            return _goList;
        }
        
    }
}

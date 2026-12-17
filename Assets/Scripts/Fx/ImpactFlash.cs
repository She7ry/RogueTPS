using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>
    /// 命中和枪口的小闪光：一个很快缩小的发光球。
    /// 实例在场景加载后一次性预建好，之后只做取出/归还，不再每次新建对象。
    /// </summary>
    public sealed class ImpactFlash : MonoBehaviour
    {
        private const float Lifetime = 0.07f;
        private const int PrewarmCount = 16;
        private const int MaxCount = 48;
        private static readonly Color FlashColor = new Color(1f, 0.9f, 0.5f);

        private static readonly Stack<ImpactFlash> Idle = new Stack<ImpactFlash>();
        private static Transform _root;

        /// <summary>池里一共存在的实例数（空闲 + 正在显示）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>当前正在显示的实例数。</summary>
        public static int ActiveCount { get; private set; }

        private float _age;
        private float _size;
        private bool _active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Idle.Clear();
            _root = null;
            TotalCount = 0;
            ActiveCount = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void PrewarmOnLoad()
        {
            Prewarm();
        }

        /// <summary>一次性把池里的实例建好。</summary>
        public static void Prewarm()
        {
            EnsureRoot();
            while (TotalCount < PrewarmCount)
            {
                Idle.Push(CreateInstance());
            }
        }

        public static void Spawn(Vector3 position, float size)
        {
            ImpactFlash flash = Rent();
            if (flash == null) return;

            flash._size = size;
            flash._age = 0f;
            flash._active = true;
            ActiveCount++;

            Transform t = flash.transform;
            t.position = position;
            t.localScale = Vector3.one * size;
            flash.gameObject.SetActive(true);
        }

        private static ImpactFlash Rent()
        {
            EnsureRoot();
            while (Idle.Count > 0)
            {
                ImpactFlash candidate = Idle.Pop();
                if (candidate != null) return candidate; // 被外部销毁的实例直接丢掉
            }
            return ActiveCount >= MaxCount ? null : CreateInstance();
        }

        private static ImpactFlash CreateInstance()
        {
            EnsureRoot();

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ImpactFlash";
            go.transform.SetParent(_root, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = FxMaterials.Unlit(FlashColor);
            Destroy(go.GetComponent<Collider>());
            var flash = go.AddComponent<ImpactFlash>();

            // 同帧就关掉：碰撞体来不及进入物理世界，同一帧后面的射线不会打到它。
            go.SetActive(false);
            TotalCount++;
            return flash;
        }

        private static void EnsureRoot()
        {
            if (_root != null) return;

            var root = new GameObject("ImpactFlashPool");
            if (Application.isPlaying) DontDestroyOnLoad(root);
            _root = root.transform;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = _age / Lifetime;
            if (t >= 1f)
            {
                Release();
                return;
            }
            transform.localScale = Vector3.one * (_size * (1f - t * 0.6f));
        }

        private void Release()
        {
            if (!_active) return;
            _active = false;
            ActiveCount--;
            gameObject.SetActive(false);
            Idle.Push(this);
        }

        private void OnDestroy()
        {
            if (_active)
            {
                _active = false;
                ActiveCount--;
            }
            TotalCount--;
        }
    }
}

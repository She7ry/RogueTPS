using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>
    /// 子弹曳光：一根细长的发光方块，几十毫秒后消失。
    /// 实例在场景加载后一次性预建好，之后开火只做取出/归还，不再每发新建对象。
    /// </summary>
    public sealed class Tracer : MonoBehaviour
    {
        private const float Lifetime = 0.05f;
        private const float Width = 0.035f;
        private const int PrewarmCount = 16;
        private const int MaxCount = 48;
        private static readonly Color TracerColor = new Color(1f, 0.85f, 0.35f);

        private static readonly Stack<Tracer> Idle = new Stack<Tracer>();
        private static Transform _root;

        /// <summary>池里一共存在的实例数（空闲 + 正在显示）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>当前正在显示的实例数。</summary>
        public static int ActiveCount { get; private set; }

        private float _age;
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

        public static void Spawn(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.05f) return;

            Tracer tracer = Rent();
            if (tracer == null) return;

            Vector3 forward = delta / length;
            Vector3 up = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            Transform t = tracer.transform;
            t.SetPositionAndRotation(from + delta * 0.5f, Quaternion.LookRotation(forward, up));
            t.localScale = new Vector3(Width, Width, length);
            tracer._age = 0f;
            tracer._active = true;
            ActiveCount++;
            tracer.gameObject.SetActive(true);
        }

        private static Tracer Rent()
        {
            EnsureRoot();
            while (Idle.Count > 0)
            {
                Tracer candidate = Idle.Pop();
                if (candidate != null) return candidate; // 被外部销毁的实例直接丢掉
            }
            return ActiveCount >= MaxCount ? null : CreateInstance();
        }

        private static Tracer CreateInstance()
        {
            EnsureRoot();

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Tracer";
            go.transform.SetParent(_root, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = FxMaterials.Unlit(TracerColor);
            Destroy(go.GetComponent<Collider>());
            var tracer = go.AddComponent<Tracer>();

            // 同帧就关掉：碰撞体来不及进入物理世界，同一帧后面的射线不会打到它。
            go.SetActive(false);
            TotalCount++;
            return tracer;
        }

        private static void EnsureRoot()
        {
            if (_root != null) return;

            var root = new GameObject("TracerPool");
            if (Application.isPlaying) DontDestroyOnLoad(root);
            _root = root.transform;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= Lifetime) Release();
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

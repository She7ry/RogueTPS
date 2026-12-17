using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>
    /// 伤害飘字：世界空间 TMP 文本，1 秒内上浮并淡出消失。
    /// 世界空间文本的字号换算是「字号 × 0.1 = 1 个字高的世界单位」（透视相机下），
    /// 所以 6 号字大约 0.4 米高，出现在敌人头顶时和角色身高成比例。
    /// </summary>
    public sealed class DamageText : MonoBehaviour
    {
        private const float Lifetime = 1f;
        private const float RiseDistance = 1f;
        private const float FadeStart = 0.6f;
        private const float NormalFontSize = 6f;
        private const float CritFontSize = 8f;
        private const int MaxActive = 40;

        private static readonly Color NormalColor = new Color(1f, 0.93f, 0.5f);
        private static readonly Color CritColor = new Color(1f, 0.36f, 0.26f);

        private static readonly List<DamageText> Active = new List<DamageText>();

        /// <summary>当前还在显示的飘字数量。</summary>
        public static int ActiveCount => Active.Count;

        private TextMeshPro _text;
        private Vector3 _start;
        private Color _color;
        private float _age;

        /// <summary>在指定位置飘一个伤害数字。超过上限时直接跳过，不影响玩法。</summary>
        public static void Spawn(Vector3 position, float amount, bool crit)
        {
            if (Active.Count >= MaxActive) return;

            // RectTransform 必须先有：世界空间 TMP 的文本容器就是它。
            var go = new GameObject("DamageText", typeof(RectTransform), typeof(TextMeshPro));
            go.transform.position = position;
            FaceCamera(go.transform);

            var text = go.GetComponent<TextMeshPro>();
            text.text = Mathf.RoundToInt(amount).ToString();
            text.fontSize = crit ? CritFontSize : NormalFontSize;
            text.fontStyle = crit ? FontStyles.Bold : FontStyles.Normal;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.rectTransform.sizeDelta = new Vector2(2f, 1f);
            text.color = crit ? CritColor : NormalColor;

            Active.Add(go.AddComponent<DamageText>());
        }

        /// <summary>世界空间 TMP 的正面朝本地 -Z，所以让 +Z 背对相机，文字才是正的。</summary>
        private static void FaceCamera(Transform target)
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 toCamera = cam.transform.position - target.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude < 0.0001f) return;
            target.rotation = Quaternion.LookRotation(-toCamera, Vector3.up);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
        }

        private void Awake()
        {
            _text = GetComponent<TextMeshPro>();
            _start = transform.position;
            _color = _text != null ? _text.color : Color.white;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / Lifetime);

            // 缓出上浮：开头快，接近消失时慢。
            float rise = 1f - (1f - t) * (1f - t);
            transform.position = _start + Vector3.up * (RiseDistance * rise);

            if (_text != null && t > FadeStart)
            {
                float alpha = 1f - (t - FadeStart) / (1f - FadeStart);
                _text.color = new Color(_color.r, _color.g, _color.b, Mathf.Clamp01(alpha));
            }

            if (_age >= Lifetime) Expire();
        }

        private void Expire()
        {
            Active.Remove(this);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Active.Remove(this);
        }
    }
}

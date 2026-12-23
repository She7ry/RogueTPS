using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 砂眼的程序化动态：身体（Visual 子节点）上下浮动，碎石环（Ring 子节点）绕自身 Y 轴自转。
    /// 悬浮高度本身由 EnemyController 的飞行开关维持，这里只做表现层的运动，不参与碰撞。
    /// </summary>
    public sealed class SandEyeMotion : MonoBehaviour
    {
        [Tooltip("上下浮动的身体节点。留空时按名字找 Visual。")]
        [SerializeField] private Transform visual;

        [Tooltip("碎石环节点。留空时按名字找 Ring。")]
        [SerializeField] private Transform ring;

        [Header("浮动")]
        [Tooltip("上下浮动的振幅（米）。0 = 不浮动。")]
        [SerializeField] private float bobAmplitude = 0.08f;

        [Tooltip("上下浮动的频率（Hz）。")]
        [SerializeField] private float bobFrequency = 0.8f;

        [Header("碎石环")]
        [Tooltip("碎石环绕自身 Y 轴自转的角速度（度/秒）。")]
        [SerializeField] private float ringSpinDegreesPerSecond = 20f;

        private Vector3 _visualBase;
        private float _time;

        private void Awake()
        {
            if (visual == null) visual = transform.Find("Visual");
            if (ring == null) ring = transform.Find("Ring");
            if (visual != null) _visualBase = visual.localPosition;
        }

        private void Update()
        {
            _time += Time.deltaTime;

            if (visual != null && bobAmplitude > 0f)
            {
                Vector3 local = _visualBase;
                local.y += bobAmplitude * Mathf.Sin(_time * bobFrequency * Mathf.PI * 2f);
                visual.localPosition = local;
            }

            if (ring != null && !Mathf.Approximately(ringSpinDegreesPerSecond, 0f))
            {
                ring.Rotate(Vector3.up, ringSpinDegreesPerSecond * Time.deltaTime, Space.Self);
            }
        }
    }
}

using System.Collections.Generic;
using RogueTPS.Characters;
using RogueTPS.UI;
using UnityEngine;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营门两侧的武器架：木架 + 14 把枪分两排展示，枪由 WeaponPreviewRig 实例化并自己缓慢自转。
    /// 木架保留 BoxCollider（能挡人）；枪只做展示，不带碰撞。
    /// </summary>
    public sealed class HubArmory : MonoBehaviour
    {
        private const int RowCount = 2;
        private const int GunsPerRow = 7;
        private const float RackHalfWidth = 2.25f;
        private const float LowerShelfY = 0.95f;
        private const float UpperShelfY = 1.72f;
        private const float LowerGunY = 1.32f;
        private const float UpperGunY = 2.08f;
        private const float GunSpacing = 0.62f;
        private const float GunZ = 0.3f;
        private const float GunScale = 0.62f;
        private const float TopBeamY = 2.48f;

        private readonly List<WeaponPreviewRig> _slots = new List<WeaponPreviewRig>();

        /// <summary>本架有效展示枪槽（仅 HasModel 且 WeaponName 非空，保持 WeaponNames 创建顺序）。</summary>
        public IReadOnlyList<WeaponPreviewRig> Slots => _slots;

        private void Awake()
        {
            // Create 末尾才 AddComponent<HubArmory>，此刻全部 14 个预览枪模已实例化完毕，可直接收集。
            WeaponPreviewRig[] rigs = GetComponentsInChildren<WeaponPreviewRig>(true);
            for (int i = 0; i < rigs.Length; i++)
            {
                WeaponPreviewRig rig = rigs[i];
                if (rig != null && rig.HasModel && !string.IsNullOrEmpty(rig.WeaponName))
                {
                    _slots.Add(rig);
                }
            }

            int expected = Mathf.Min(CharacterVisual.WeaponNames.Count, RowCount * GunsPerRow);
            if (_slots.Count < expected)
            {
                Debug.LogWarning($"[HubArmory] 有效展示枪位 {_slots.Count}/{expected}，Create 失败的预览槽已跳过。");
            }
        }

        /// <summary>在 parent 的 localPosition 处搭一个武器架；yawDegrees 是架子的正面朝向（本地 +Z 为正面）。</summary>
        public static HubArmory Create(Transform parent, Vector3 localPosition, float yawDegrees)
        {
            var root = new GameObject("HubArmory");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Material wood = HubBuilder.CreateLitMaterial(new Color(0.36f, 0.24f, 0.14f, 1f), 0.12f, 0f);

            // 两根立柱（带柱脚）+ 上下两块搁板 + 顶梁。
            AddBeam(root.transform, wood, "FootLeft", new Vector3(-RackHalfWidth, 0.06f, 0f), new Vector3(0.6f, 0.12f, 0.7f));
            AddBeam(root.transform, wood, "FootRight", new Vector3(RackHalfWidth, 0.06f, 0f), new Vector3(0.6f, 0.12f, 0.7f));
            AddBeam(root.transform, wood, "PostLeft", new Vector3(-RackHalfWidth, 1.24f, 0f), new Vector3(0.16f, 2.48f, 0.42f));
            AddBeam(root.transform, wood, "PostRight", new Vector3(RackHalfWidth, 1.24f, 0f), new Vector3(0.16f, 2.48f, 0.42f));
            AddBeam(root.transform, wood, "ShelfLower", new Vector3(0f, LowerShelfY, 0f), new Vector3(RackHalfWidth * 2f + 0.2f, 0.08f, 0.46f));
            AddBeam(root.transform, wood, "ShelfUpper", new Vector3(0f, UpperShelfY, 0f), new Vector3(RackHalfWidth * 2f + 0.2f, 0.08f, 0.46f));
            AddBeam(root.transform, wood, "TopBeam", new Vector3(0f, TopBeamY, 0f), new Vector3(RackHalfWidth * 2f + 0.3f, 0.12f, 0.46f));

            // 14 把枪按 CharacterVisual.WeaponNames 的顺序分两排：下排 7 把、上排 7 把。
            IReadOnlyList<string> names = CharacterVisual.WeaponNames;
            int total = Mathf.Min(names.Count, RowCount * GunsPerRow);
            for (int i = 0; i < total; i++)
            {
                int row = i / GunsPerRow;
                int column = i % GunsPerRow;
                float x = (column - (GunsPerRow - 1) * 0.5f) * GunSpacing;
                float y = row == 0 ? LowerGunY : UpperGunY;
                WeaponPreviewRig.Create(root.transform, new Vector3(x, y, GunZ), GunScale, names[i]);
            }

            return root.AddComponent<HubArmory>();
        }

        /// <summary>木条：方块 + 木材质，保留方块自带的 BoxCollider。</summary>
        private static void AddBeam(Transform parent, Material material, string beamName, Vector3 localPosition, Vector3 localScale)
        {
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beam.name = beamName;
            beam.transform.SetParent(parent, false);
            beam.transform.localPosition = localPosition;
            beam.transform.localScale = localScale;
            beam.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}

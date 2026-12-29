using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E5 隐藏裂缝墙：250 HP，带非触发器 BoxCollider 阻挡通行的同时也能被武器 / 范围伤害命中。
    /// 深色墙面上嵌有紫色发光裂纹，生命越低裂纹越多越亮；击破后把对应迷宫格设为可走、补地板并销毁自身。
    /// </summary>
    public sealed class BreakableSecretWall : MonoBehaviour, IDamageable
    {
        private const float MaxHealthValue = 250f;
        private const float FloorThickness = 0.05f;
        private const float FloorTopOffset = 0.025f;
        private const float CrackThickness = 0.06f;
        private const float CrackSurfaceOffset = 0.035f;

        private static readonly Color BodyColor = new Color(0.17f, 0.14f, 0.22f, 1f);
        private static readonly Color BodyAccentColor = new Color(0.11f, 0.09f, 0.15f, 1f);
        private static readonly Color CrackDimColor = new Color(0.34f, 0.12f, 0.52f, 1f);
        private static readonly Color CrackBrightColor = new Color(0.95f, 0.4f, 1f, 1f);
        private static readonly Color FloorColor = new Color(0.22f, 0.18f, 0.32f, 1f);

        private readonly List<MeshRenderer> _cracks = new List<MeshRenderer>();
        private MaterialPropertyBlock _crackBlock;
        private Collider _collider;
        private Vector2Int[] _cells;
        private Vector3 _size;
        private float _health = MaxHealthValue;
        private bool _broken;

        /// <summary>当前生命值。</summary>
        public float Health => _health;

        /// <summary>生命上限（250）。</summary>
        public float MaxHealth => MaxHealthValue;

        /// <summary>是否已被击破。</summary>
        public bool IsBroken => _broken;

        /// <summary>IDamageable：已击破即视为死亡。</summary>
        public bool IsDead => _broken;

        /// <summary>
        /// 创建一面隐藏裂缝墙。center / rotation / size 定义墙体碰撞与外观，
        /// cells 为击破后需要打通并补地板的迷宫格子。
        /// </summary>
        public static BreakableSecretWall Create(Vector3 center, Quaternion rotation, Vector3 size, IReadOnlyList<Vector2Int> cells)
        {
            var root = new GameObject("BreakableSecretWall");
            root.layer = 0;
            root.transform.SetPositionAndRotation(center, rotation);

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.size = size;
            box.isTrigger = false;

            BreakableSecretWall wall = root.AddComponent<BreakableSecretWall>();
            wall._collider = box;
            wall._size = size;
            wall._cells = CopyCells(cells);
            wall.BuildVisual();
            wall.RefreshCracks();
            Physics.SyncTransforms();
            return wall;
        }

        /// <summary>受击扣血并返回本次实际造成的伤害；生命归零时击破墙体。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (_broken || amount <= 0f) return 0f;

            float before = _health;
            _health = Mathf.Max(0f, _health - amount);
            float dealt = before - _health;

            SfxPlayer.PlayHit();
            RefreshCracks();
            if (_health <= 0f) Break();
            return dealt;
        }

        /// <summary>击破墙体：打开迷宫格、补地板并销毁自身视觉与碰撞。</summary>
        public void Break()
        {
            if (_broken) return;
            _broken = true;
            _health = 0f;

            if (_collider != null)
            {
                _collider.enabled = false;
                Destroy(_collider);
                _collider = null;
            }

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            MazeGrid grid = MazeGrid.Current;
            if (grid != null)
            {
                for (int i = 0; i < _cells.Length; i++)
                {
                    grid.SetWalkable(_cells[i].x, _cells[i].y, true);
                }
                grid.Recount();
            }

            BuildFloorPatches(grid);
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.5f, 2f);
        }

        private static Vector2Int[] CopyCells(IReadOnlyList<Vector2Int> cells)
        {
            if (cells == null || cells.Count == 0) return new Vector2Int[0];
            var result = new Vector2Int[cells.Count];
            for (int i = 0; i < cells.Count; i++) result[i] = cells[i];
            return result;
        }

        private void BuildVisual()
        {
            CreateBoxChild("WallBody", Vector3.zero, _size * 0.98f, BodyColor, 0f);
            CreateBoxChild("WallBandTop", new Vector3(0f, _size.y * 0.38f, 0f),
                new Vector3(_size.x * 1.01f, _size.y * 0.08f, _size.z * 1.01f), BodyAccentColor, 0f);
            CreateBoxChild("WallBandBottom", new Vector3(0f, -_size.y * 0.38f, 0f),
                new Vector3(_size.x * 1.01f, _size.y * 0.08f, _size.z * 1.01f), BodyAccentColor, 0f);

            _crackBlock = new MaterialPropertyBlock();
            bool cracksOnZ = _size.x >= _size.z;
            float longLength = cracksOnZ ? _size.x : _size.z;
            float faceOffset = (cracksOnZ ? _size.z : _size.x) * 0.5f + CrackSurfaceOffset;

            const int cracksPerFace = 6;
            for (int i = 0; i < cracksPerFace; i++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float t = cracksPerFace > 1 ? (float)i / (cracksPerFace - 1) : 0.5f;
                    float y = Mathf.Lerp(-_size.y * 0.38f, _size.y * 0.38f, t);
                    float along = Mathf.Sin(i * 1.7f + side * 1.3f) * 0.26f * longLength;
                    float stripHeight = Mathf.Max(0.18f, _size.y * 0.16f);
                    float stripWidth = Mathf.Max(0.08f, _size.y * 0.045f);
                    float tilt = Mathf.Sin(i * 2.1f + side) * 24f;

                    Vector3 position;
                    Vector3 scale;
                    Quaternion rotation;
                    if (cracksOnZ)
                    {
                        position = new Vector3(along, y, side * faceOffset);
                        scale = new Vector3(stripWidth, stripHeight, CrackThickness);
                        rotation = Quaternion.Euler(0f, 0f, tilt);
                    }
                    else
                    {
                        position = new Vector3(side * faceOffset, y, along);
                        scale = new Vector3(CrackThickness, stripHeight, stripWidth);
                        rotation = Quaternion.Euler(tilt, 0f, 0f);
                    }

                    GameObject crack = CreateBoxChild("Crack", position, scale, CrackDimColor, 0f);
                    crack.transform.localRotation = rotation;
                    MeshRenderer renderer = crack.GetComponent<MeshRenderer>();
                    if (renderer != null) _cracks.Add(renderer);
                }
            }
        }

        private GameObject CreateBoxChild(string name, Vector3 localPosition, Vector3 localScale, Color color, float yRotation)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = 0;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Transform t = go.transform;
            t.SetParent(transform, false);
            t.localPosition = localPosition;
            t.localRotation = Quaternion.Euler(0f, yRotation, 0f);
            t.localScale = localScale;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(color);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return go;
        }

        private void RefreshCracks()
        {
            if (_cracks.Count == 0) return;
            if (_crackBlock == null) _crackBlock = new MaterialPropertyBlock();

            float ratio = Mathf.Clamp01(_health / MaxHealthValue);
            float damageLevel = 1f - ratio;
            int visible = Mathf.Clamp(Mathf.CeilToInt(Mathf.Lerp(_cracks.Count * 0.35f, _cracks.Count, damageLevel)), 2, _cracks.Count);
            Color color = Color.Lerp(CrackDimColor, CrackBrightColor, damageLevel);
            _crackBlock.SetColor("_BaseColor", color);
            _crackBlock.SetColor("_Color", color);

            for (int i = 0; i < _cracks.Count; i++)
            {
                MeshRenderer crack = _cracks[i];
                if (crack == null) continue;
                crack.gameObject.SetActive(i < visible);
                crack.SetPropertyBlock(_crackBlock);
            }
        }

        private void BuildFloorPatches(MazeGrid grid)
        {
            if (grid == null || _cells.Length == 0) return;

            var floorRoot = new GameObject("SecretFloorPatch");
            floorRoot.layer = 0;
            if (transform.parent != null) floorRoot.transform.SetParent(transform.parent, false);

            float cellSize = Mathf.Max(0.5f, grid.CellSize);
            Vector3 scale = new Vector3(cellSize, FloorThickness, cellSize);
            for (int i = 0; i < _cells.Length; i++)
            {
                Vector3 center = grid.CellToWorld(_cells[i]);
                center.y = FloorTopOffset - FloorThickness * 0.5f;

                GameObject tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = "SecretFloor";
                tile.layer = 0;
                tile.transform.SetParent(floorRoot.transform, false);
                tile.transform.position = center;
                tile.transform.rotation = Quaternion.identity;
                tile.transform.localScale = scale;

                MeshRenderer renderer = tile.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = FxMaterials.Unlit(FloorColor);
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
        }
    }
}

using System.Collections.Generic;
using RogueTPS.Game;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E5 迷宫隐藏密室：由 MazeBuilder 在生成时登记（2×2 隐藏格 + 入口裂缝墙格），
    /// 场景生成后由这里铺地板、放可破坏的裂缝墙、免费稀有宝箱与 3 堆共 60 晶币。
    /// </summary>
    public static class ExtraMazeSecrets
    {
        public struct SecretRoomInfo
        {
            public Vector2Int EntryCell;
            public Vector2Int[] RoomCells;
            public Vector3 EntryCenter;
            public Vector3 RoomCenter;
            public float CellSize;
        }

        private static readonly List<SecretRoomInfo> Pending = new List<SecretRoomInfo>();

        /// <summary>本局是否找到并布置了隐藏密室（测试观察）。</summary>
        public static bool HasSecretRoom { get; private set; }

        /// <summary>上次布置的裂缝墙（测试观察）。</summary>
        public static BreakableSecretWall LastWall { get; private set; }

        /// <summary>上次布置的免费宝箱（测试观察）。</summary>
        public static ChestInteractable LastChest { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pending.Clear();
            HasSecretRoom = false;
            LastWall = null;
            LastChest = null;
        }

        /// <summary>MazeBuilder 生成物理格时调用，登记候选隐藏密室。</summary>
        public static void Register(Vector2Int entryCell, Vector2Int[] roomCells, Vector3 entryCenter, Vector3 roomCenter, float cellSize)
        {
            Pending.Add(new SecretRoomInfo
            {
                EntryCell = entryCell,
                RoomCells = roomCells,
                EntryCenter = entryCenter,
                RoomCenter = roomCenter,
                CellSize = cellSize,
            });
        }

        /// <summary>GameDirector 在迷宫生成后调用：搭建密室内容。</summary>
        public static void TryBuild(GameDirector game)
        {
            if (Pending.Count == 0) return;
            HasSecretRoom = true;
            for (int i = 0; i < Pending.Count; i++)
            {
                SecretRoomInfo info = Pending[i];
                float c = Mathf.Max(0.5f, info.CellSize);

                // 密室地板（薄板，顶面略高于主地面确保可站立）。
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "SecretRoomFloor";
                floor.transform.position = new Vector3(info.RoomCenter.x, 0.02f, info.RoomCenter.z);
                floor.transform.localScale = new Vector3(c * 2f + 0.1f, 0.08f, c * 2f + 0.1f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = RogueTPS.Fx.FxMaterials.Unlit(new Color(0.28f, 0.2f, 0.36f, 1f));

                // 入口裂缝树墙：占据入口物理格，打爆后该格 SetWalkable(true)。
                Vector3 wallCenter = new Vector3(info.EntryCenter.x, 1.5f, info.EntryCenter.z);
                LastWall = BreakableSecretWall.Create(
                    wallCenter,
                    Quaternion.identity,
                    new Vector3(c * 0.96f, 3f, c * 0.96f),
                    new[] { info.EntryCell });

                // 免费稀有宝箱 + 3 堆合计 60 晶币。
                Vector3 roomPosition = new Vector3(info.RoomCenter.x, 0f, info.RoomCenter.z + c * 0.35f);
                LastChest = ChestInteractable.Create(roomPosition, true, true);
                CoinPickup.Spawn(new Vector3(info.RoomCenter.x - c * 0.4f, 0.6f, info.RoomCenter.z - c * 0.4f), 20);
                CoinPickup.Spawn(new Vector3(info.RoomCenter.x + c * 0.4f, 0.6f, info.RoomCenter.z - c * 0.4f), 20);
                CoinPickup.Spawn(new Vector3(info.RoomCenter.x, 0.6f, info.RoomCenter.z - c * 0.5f), 20);
            }
            Pending.Clear();
            Physics.SyncTransforms();
        }
    }
}

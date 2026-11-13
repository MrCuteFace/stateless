using System.Reflection;
using Stateless.Player;
using UnityEngine;

namespace Stateless.Tests
{
    public sealed class TestRoom
    {
        public GameObject Root;     // floor + props
        public GameObject Player;   // scene root, per PLAN 0.5
        public PlayerMotor Motor;
        public PlayerStateMachine StateMachine;

        public void Destroy()
        {
            if (Player != null) Object.Destroy(Player);
            if (Root != null) Object.Destroy(Root);
        }
    }

    public static class TestRooms
    {
        /// <summary>Flat floor (top at y = 0) of size x size metres plus a Player assembled in code at the origin.</summary>
        public static TestRoom CreateFlatRoom(float size = 20f)
        {
            var room = new TestRoom();
            room.Root = new GameObject("TestRoom");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(room.Root.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(size, 1f, size);
            floor.layer = 7;

            room.Player = CreatePlayer(new Vector3(0f, 0.05f, 0f));
            room.Motor = room.Player.GetComponent<PlayerMotor>();
            room.StateMachine = room.Player.GetComponent<PlayerStateMachine>();
            return room;
        }

        /// <summary>Same flat floor as CreateFlatRoom, but the Player is the real Assets/Prefabs/Player/Player.prefab (scene root).</summary>
        public static TestRoom CreateWithPrefabPlayer(float size = 30f)
        {
            var room = new TestRoom();
            room.Root = new GameObject("TestRoom");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(room.Root.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(size, 1f, size);
            floor.layer = 7;

#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab");
            if (prefab == null) throw new System.InvalidOperationException("Player.prefab missing");
            room.Player = Object.Instantiate(prefab, new Vector3(0f, 0.05f, 0f), Quaternion.identity);
            room.Player.name = "Player";
#endif
            room.Motor = room.Player.GetComponent<PlayerMotor>();
            room.StateMachine = room.Player.GetComponent<PlayerStateMachine>();
            return room;
        }

        public static GameObject CreateSlab(TestRoom room, Vector3 centre, Vector3 size)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Slab";
            slab.transform.SetParent(room.Root.transform, false);
            slab.transform.position = centre;
            slab.transform.localScale = size;
            slab.layer = 7;
            return slab;
        }

        private static GameObject CreatePlayer(Vector3 pos)
        {
            var go = new GameObject("Player") { layer = 6 };
            go.transform.position = pos;
            go.AddComponent<Rigidbody>();
            go.AddComponent<CapsuleCollider>();
            var sm = go.AddComponent<PlayerStateMachine>();
            go.AddComponent<PlayerMotor>();

            // Mirror the planned Player prefab: Liquid capsule is 0.30 / 0.60 (PLAN 0.4).
            var field = typeof(PlayerStateMachine).GetField("liquid", BindingFlags.Instance | BindingFlags.NonPublic);
            var liquid = (StateTuning)field.GetValue(sm);
            liquid.colliderRadius = 0.30f;
            liquid.colliderHeight = 0.60f;
            return go;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>Owns the chamber instances, the current checkpoint chamber, respawn and per-chamber reset (PLAN 4.8).</summary>
    public class ChamberManager : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public GameObject prefab;
            public GameObject instance;
            public Vector3 spawnLocal = new Vector3(0f, 0.1f, -1.5f);
        }

        [SerializeField] private Slot[] chambers = new Slot[0];
        [SerializeField] private PlayerStateMachine player;
        [SerializeField] private Key resetKey = Key.R;

        public static ChamberManager Instance { get; private set; }
        public int CurrentIndex { get; private set; }

        public event Action<int> ChamberChanged;
        public event Action<int> ChamberReset;

        public Vector3 CurrentSpawnWorld
        {
            get
            {
                if (chambers == null || chambers.Length == 0) return new Vector3(0f, 0.1f, -1.5f);
                var s = chambers[Mathf.Clamp(CurrentIndex, 0, chambers.Length - 1)];
                return s.instance != null ? s.instance.transform.TransformPoint(s.spawnLocal) : s.spawnLocal;
            }
        }

        /// <summary>
        /// World-space frame of the current chamber for the camera: its centre x, south-edge z
        /// (the instance origin) and north-edge z (the next chamber's origin, or origin - 12 for
        /// the last one). Returns false when no chamber instance exists.
        /// </summary>
        public bool TryGetCurrentFrame(out float centerX, out float southZ, out float northZ)
        {
            centerX = southZ = northZ = 0f;
            if (chambers == null || chambers.Length == 0) return false;
            int i = Mathf.Clamp(CurrentIndex, 0, chambers.Length - 1);
            var cur = chambers[i].instance;
            if (cur == null) return false;
            centerX = cur.transform.position.x;
            southZ = cur.transform.position.z;
            var next = i + 1 < chambers.Length ? chambers[i + 1].instance : null;
            northZ = next != null ? next.transform.position.z : southZ - 12f;
            return true;
        }

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            if (chambers == null) return;
            foreach (var s in chambers)
                if (s != null && s.instance == null && s.prefab != null)
                    s.instance = Instantiate(s.prefab);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[resetKey].wasPressedThisFrame) ResetCurrentChamber();
        }

        private PlayerStateMachine Player
        {
            get
            {
                if (player == null) player = FindFirstObjectByType<PlayerStateMachine>();
                return player;
            }
        }

        public void SetCurrent(int index)
        {
            if (chambers == null || index < 0 || index >= chambers.Length || index == CurrentIndex) return;
            CurrentIndex = index;
            ChamberChanged?.Invoke(index);
        }

        public void RespawnPlayer()
        {
            var p = Player;
            if (p == null) return;
            var carry = p.GetComponent<PlayerCarry>();
            if (carry != null && carry.IsHolding) carry.Drop();
            p.ForceSwitch(MatterState.Solid);
            p.GetComponent<PlayerMotor>().Teleport(CurrentSpawnWorld);
        }

        public void ResetCurrentChamber()
        {
            if (chambers == null || chambers.Length == 0) return;
            var p = Player;
            if (p != null)
            {
                var carry = p.GetComponent<PlayerCarry>();
                if (carry != null && carry.IsHolding) carry.Drop();
            }
            var slot = chambers[Mathf.Clamp(CurrentIndex, 0, chambers.Length - 1)];
            if (slot.prefab != null)
            {
                Vector3 pos = Vector3.zero;
                Quaternion rot = Quaternion.identity;
                if (slot.instance != null)
                {
                    pos = slot.instance.transform.position;
                    rot = slot.instance.transform.rotation;
                    slot.instance.SetActive(false); // stale triggers must not fire while Destroy is pending
                    Destroy(slot.instance);
                }
                slot.instance = Instantiate(slot.prefab, pos, rot);
            }
            ChamberReset?.Invoke(CurrentIndex);
            RespawnPlayer();
            if (p != null)
            {
                var pr = p.GetComponent<PlayerRespawn>();
                if (pr != null) pr.NotifyReset();   // C17: the reset plays the Reform visual at the spawn
            }
        }
    }
}

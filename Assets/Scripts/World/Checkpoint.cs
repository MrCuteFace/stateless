using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>Trigger: when the player enters, the owning chamber becomes the current respawn chamber (PLAN 4.8).</summary>
    [RequireComponent(typeof(Collider))]
    public class Checkpoint : MonoBehaviour
    {
        [SerializeField] private int chamberIndex;

        public int ChamberIndex { get => chamberIndex; set => chamberIndex = value; }

        private void OnTriggerEnter(Collider other) { Handle(other); }
        private void OnTriggerStay(Collider other) { Handle(other); }

        private void Handle(Collider other)
        {
            if (ChamberManager.Instance == null) return;
            if (ChamberManager.Instance.CurrentIndex == chamberIndex) return;
            if (other.GetComponentInParent<PlayerStateMachine>() == null) return;
            ChamberManager.Instance.SetCurrent(chamberIndex);
        }
    }
}

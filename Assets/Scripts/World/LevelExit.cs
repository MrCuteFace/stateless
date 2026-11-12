using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// End of the room. Fires once when the player reaches the corridor beyond the blast
    /// door — the only thing in the Junction Room that confirms the whole sequence
    /// actually resolved, rather than each signal having fired in isolation.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LevelExit : MonoBehaviour
    {
        [SerializeField] private bool logOnly = true;

        public bool Escaped { get; private set; }

        public event System.Action Reached;

        private void OnTriggerEnter(Collider other)
        {
            if (Escaped) return;
            if (other.GetComponentInParent<PlayerStateMachine>() == null) return;

            Escaped = true;
            Debug.Log("[WingA] ESCAPED", this);
            Reached?.Invoke();
            if (!logOnly) Time.timeScale = 0f;
        }
    }
}

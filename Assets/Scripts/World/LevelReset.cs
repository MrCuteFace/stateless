using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Stateless.World
{
    /// <summary>
    /// R reloads the room. Purely a playtest affordance, but the Junction Room has
    /// several one-way mistakes — a crate shoved off the wrong side of the ledge, a fuse
    /// socket already latched — and without this every one of them costs an exit and
    /// re-enter of play mode.
    ///
    /// Reads the keyboard directly, matching PlayerStateMachine and PlayerCarry rather
    /// than routing through the InputSystem_Actions asset for one key.
    /// </summary>
    public class LevelReset : MonoBehaviour
    {
        [SerializeField] private Key resetKey = Key.R;

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb[resetKey].wasPressedThisFrame)
            {
                Scene scene = SceneManager.GetActiveScene();
                Debug.Log($"[LevelReset] Reloading {scene.name}.");
                SceneManager.LoadScene(scene.buildIndex >= 0 ? scene.buildIndex : 0);
            }
        }
    }
}

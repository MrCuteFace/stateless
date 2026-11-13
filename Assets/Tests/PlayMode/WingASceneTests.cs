using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T28: the assembled Wing_A scene loads and spawns the player in chamber 1.</summary>
    public class WingASceneTests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { yield return SceneIsolation.RestoreEmpty(); }

        [UnityTest]
        public IEnumerator WingA_Scene_Loads_And_Player_Spawns_In_Chamber1()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Wing_A.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            yield return new WaitForSeconds(1f);

            var player = Object.FindFirstObjectByType<PlayerStateMachine>();
            Assert.IsNotNull(player, "Player missing");
            Assert.IsNull(player.transform.parent, "Player must be a root object");
            Assert.IsNotNull(ChamberManager.Instance);
            Assert.AreEqual(0, ChamberManager.Instance.CurrentIndex);
            var p = player.transform.position;
            Assert.That(p.x, Is.InRange(-6f, 6f));
            Assert.That(p.z, Is.InRange(-10f, 0f), "Player should be inside chamber 1, was " + p);
            Assert.That(p.y, Is.InRange(-0.2f, 1.5f), "Player fell: " + p);
            Assert.IsNotNull(Camera.main);
            Assert.IsNotNull(Camera.main.GetComponent<Stateless.Cameras.FollowCamera>());
        }
    }
}

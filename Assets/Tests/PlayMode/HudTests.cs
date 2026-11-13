using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T32. HUD exists in Wing_A, tracks state, shows death toast and end card.</summary>
    public class HudTests
    {
        [UnityEngine.TestTools.UnityTearDown]
        public IEnumerator RestoreScene() { yield return SceneIsolation.RestoreEmpty(); }

        static IEnumerator Load()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Wing_A.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            yield return new WaitForSeconds(1f);
        }

        static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            System.IO.Directory.CreateDirectory("Screenshots/WingA");
            System.IO.File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        [UnityTest]
        public IEnumerator Hud_Tracks_State_Toast_And_EndCard()
        {
            yield return Load();
            var hud = Object.FindFirstObjectByType<Stateless.UI.StateHud>();
            Assert.IsNotNull(hud, "HUD missing from Wing_A");
            var p = Object.FindFirstObjectByType<PlayerStateMachine>();
            var chips = hud.transform.Find("Chips");
            Assert.AreEqual(3, chips.childCount);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1f, chips.GetChild(0).GetComponent<CanvasGroup>().alpha, 0.05f);
            Assert.AreEqual(0.35f, chips.GetChild(1).GetComponent<CanvasGroup>().alpha, 0.05f);
            p.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(1f, chips.GetChild(1).GetComponent<CanvasGroup>().alpha, 0.05f);
            Assert.AreEqual(0.35f, chips.GetChild(0).GetComponent<CanvasGroup>().alpha, 0.05f);
            p.GetComponent<PlayerRespawn>().Kill("INCINERATED");
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("INCINERATED", hud.transform.Find("DeathToast/Text").GetComponent<UnityEngine.UI.Text>().text);
            Assert.Greater(hud.transform.Find("DeathToast").GetComponent<CanvasGroup>().alpha, 0.9f);
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T32()
        {
            yield return Load();
            var p = Object.FindFirstObjectByType<PlayerStateMachine>();
            yield return new WaitForSeconds(0.8f);
            yield return Shot("T32_hud_solid");
            p.TrySwitch(MatterState.Liquid); yield return new WaitForSeconds(0.8f);
            yield return Shot("T32_hud_liquid");
            p.TrySwitch(MatterState.Gas); yield return new WaitForSeconds(0.8f);
            yield return Shot("T32_hud_gas");
            p.GetComponent<PlayerRespawn>().Kill("INCINERATED");
            yield return new WaitForSeconds(0.45f);
            yield return Shot("T32_death_toast");
            yield return new WaitForSeconds(1.5f);
            var exit = Object.FindFirstObjectByType<LevelExit>();
            p.GetComponent<PlayerMotor>().Teleport(exit.GetComponent<Collider>().bounds.center);
            yield return new WaitForSeconds(1.2f);
            Assert.IsTrue(exit.Escaped);
            yield return Shot("T32_end_card");
        }
    }
}

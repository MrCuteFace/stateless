using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>
    /// Character-milestone strips (CHARACTER_PLAN 7.1). Run with: --include-explicit true --filter Strip_C01 (any ticket id: Strip_C07 ...).
    /// The ticket id is the output folder; later tickets copy these tests with their own id so before/after strips are comparable.
    /// </summary>
    public class CharacterStripTests
    {
        private const string Ticket = "C01";

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            Time.captureDeltaTime = 0f;
            yield return SceneIsolation.RestoreEmpty();
        }

        private static void CheckStrip(int frames, int columns, int cellW, int cellH)
        {
            var r = FrameStrip.Last;
            Assert.IsNotNull(r, "no strip captured");
            Assert.IsTrue(File.Exists(r.Path), "strip PNG missing: " + r.Path);
            var tex = FrameStrip.Load(r.Path);
            int rows = (frames + columns - 1) / columns;
            Assert.AreEqual(columns * cellW, tex.width, "strip width");
            Assert.AreEqual(rows * cellH, tex.height, "strip height");
            Assert.AreEqual(frames, r.Change.Count, "cell count");
            for (int i = 0; i < frames; i++)
                Assert.AreEqual(i + 1, FrameStrip.CountMarkers(tex, i, columns, cellW, cellH), "cell " + i + " marker count");
            Object.Destroy(tex);
        }

        // ---- push / pickup ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Push() { yield return FrameStrip.PushStrip(Ticket); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_PushLoop() { yield return FrameStrip.PushLoopStrip(Ticket); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Pickup() { yield return FrameStrip.PickupStrip(Ticket); CheckStrip(10, 5, 480, 360); }

        // ---- C02 push strips ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C02_Push() { yield return FrameStrip.PushStrip("C02"); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C02_PushLoop() { yield return FrameStrip.PushLoopStrip("C02"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C02_PushRelease() { yield return FrameStrip.PushReleaseStrip("C02"); CheckStrip(8, 4, 480, 360); }

        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C02_PushHands() { yield return FrameStrip.PushHandsStrip("C02"); CheckStrip(4, 2, 480, 360); }

        // ---- C04: push (heavy), loop, pickup ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C04_Push() { yield return FrameStrip.PushStrip("C04"); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C04_PushLoop() { yield return FrameStrip.PushLoopStrip("C04"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C04_Pickup() { yield return FrameStrip.PickupStrip("C04"); CheckStrip(10, 5, 480, 360); }

        // ---- C05: morph framework strips (crude visuals; shaders come in C07/C08) ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_SolidToLiquid() { yield return Morph(MatterState.Solid, MatterState.Liquid, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_LiquidToGas() { yield return Morph(MatterState.Liquid, MatterState.Gas, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Morph_GasToLiquid() { yield return Morph(MatterState.Gas, MatterState.Liquid, "C05"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C05_Interrupt_SolidLiquidSolid_150() { yield return FrameStrip.InterruptStrip("C05", MatterState.Solid, MatterState.Liquid, MatterState.Solid, 150); CheckStrip(12, 6, 480, 360); }

        // ---- C13: gas cloud ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Idle_Gas() { yield return FrameStrip.IdleStrip("C13", MatterState.Gas); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_IdleGameplay_Gas() { yield return FrameStrip.IdleStripGameplay("C13", MatterState.Gas); CheckStrip(6, 3, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_IdleClose_Gas() { yield return FrameStrip.IdleCloseStrip("C13", MatterState.Gas); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Fly_Gas() { yield return FrameStrip.FlyStrip("C13", "Fly_Gas", false); CheckStrip(8, 4, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_FlyRise_Gas() { yield return FrameStrip.FlyStrip("C13", "FlyRise_Gas", true); CheckStrip(8, 4, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C13"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C13"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Morph_LiquidToGas() { yield return Morph(MatterState.Liquid, MatterState.Gas, "C13"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C13_Morph_GasToLiquid() { yield return Morph(MatterState.Gas, MatterState.Liquid, "C13"); }


        // ---- C14: Solid <-> Gas ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C14"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C14"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_MorphGameplay_SolidToGas() { yield return MorphGameplay(MatterState.Solid, MatterState.Gas, "C14"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_MorphGameplay_GasToSolid() { yield return MorphGameplay(MatterState.Gas, MatterState.Solid, "C14"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_MorphAirborne_GasToSolid() { yield return FrameStrip.MorphStripAirborne("C14"); CheckStrip(10, 5, 480, 360); }
        // C14 also re-captures L->S (Rise edge change, lead review C09)
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C14_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid, "C14"); }

        // ---- C15: Liquid <-> Gas and the interruption pass ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Morph_LiquidToGas() { yield return Morph(MatterState.Liquid, MatterState.Gas, "C15"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Morph_GasToLiquid() { yield return Morph(MatterState.Gas, MatterState.Liquid, "C15"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_MorphGameplay_LiquidToGas() { yield return MorphGameplay(MatterState.Liquid, MatterState.Gas, "C15"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_MorphGameplay_GasToLiquid() { yield return MorphGameplay(MatterState.Gas, MatterState.Liquid, "C15"); }
        private static IEnumerator Interrupt(MatterState a, MatterState b, MatterState c, int ms) { yield return FrameStrip.InterruptStrip("C15", a, b, c, ms); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_SLS_150() { yield return Interrupt(MatterState.Solid, MatterState.Liquid, MatterState.Solid, 150); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_SLG_100() { yield return Interrupt(MatterState.Solid, MatterState.Liquid, MatterState.Gas, 100); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_LGL_150() { yield return Interrupt(MatterState.Liquid, MatterState.Gas, MatterState.Liquid, 150); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_GSG_120() { yield return Interrupt(MatterState.Gas, MatterState.Solid, MatterState.Gas, 120); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_GSL_200() { yield return Interrupt(MatterState.Gas, MatterState.Solid, MatterState.Liquid, 200); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C15_Interrupt_LSG_60() { yield return Interrupt(MatterState.Liquid, MatterState.Solid, MatterState.Gas, 60); }

        // ---- idle ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Idle_Solid() { yield return FrameStrip.IdleStrip(Ticket, MatterState.Solid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Idle_Liquid() { yield return FrameStrip.IdleStrip(Ticket, MatterState.Liquid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Idle_Gas() { yield return FrameStrip.IdleStrip(Ticket, MatterState.Gas); CheckStrip(6, 3, 480, 360); }

        // ---- morphs: three-quarter ----
        private static IEnumerator Morph(MatterState a, MatterState b, string ticket = Ticket)
        {
            yield return FrameStrip.MorphStrip(ticket, a, b);
            CheckStrip(10, 5, 480, 360);
            // Determinism: the cell in which the switch first shows must be the same on every run (the previous run's value is kept on disk).
            int cell = FrameStrip.Last.FirstChangedCell();
            string memo = Path.ChangeExtension(FrameStrip.Last.Path, ".switchcell.txt");
            Debug.Log("[C01] " + Path.GetFileNameWithoutExtension(FrameStrip.Last.Path) + " first changed cell = " + cell);
            if (File.Exists(memo)) Assert.AreEqual(int.Parse(File.ReadAllText(memo).Trim()), cell, "switch landed in a different cell than on the previous run");
            File.WriteAllText(memo, cell.ToString());
        }

        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_SolidToLiquid() { yield return Morph(MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_LiquidToGas() { yield return Morph(MatterState.Liquid, MatterState.Gas); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_Morph_GasToLiquid() { yield return Morph(MatterState.Gas, MatterState.Liquid); }

        // ---- morphs: gameplay crop ----
        private static IEnumerator MorphGameplay(MatterState a, MatterState b, string ticket = Ticket)
        {
            yield return FrameStrip.MorphStripGameplay(ticket, a, b);
            CheckStrip(10, 5, 320, 320);
        }

        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_SolidToLiquid() { yield return MorphGameplay(MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_LiquidToSolid() { yield return MorphGameplay(MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_SolidToGas() { yield return MorphGameplay(MatterState.Solid, MatterState.Gas); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_GasToSolid() { yield return MorphGameplay(MatterState.Gas, MatterState.Solid); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_LiquidToGas() { yield return MorphGameplay(MatterState.Liquid, MatterState.Gas); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01_MorphGameplay_GasToLiquid() { yield return MorphGameplay(MatterState.Gas, MatterState.Liquid); }

        // ---- the two remaining standard methods (smoke only; output goes to C01_extra so C01/ holds exactly the 18 required strips) ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01x_PushRelease() { yield return FrameStrip.PushReleaseStrip("C01_extra"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C01x_Interrupt() { yield return FrameStrip.InterruptStrip("C01_extra", MatterState.Solid, MatterState.Liquid, MatterState.Gas, 100); CheckStrip(12, 6, 480, 360); }

        // ---- C10: re-rigged robot ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Idle_Solid() { yield return FrameStrip.IdleStrip("C10", MatterState.Solid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Run() { yield return FrameStrip.RunStrip("C10"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_ShoulderRun() { yield return FrameStrip.ShoulderCloseup("C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_ShoulderPush() { yield return FrameStrip.ShoulderPush("C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Push() { yield return FrameStrip.PushStrip("C10"); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_PushHands() { yield return FrameStrip.PushHandsStrip("C10"); CheckStrip(4, 2, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_PushHandsTop() { yield return FrameStrip.PushHandsTopStrip("C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_PushLoop() { yield return FrameStrip.PushLoopStrip("C10"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Pickup() { yield return FrameStrip.PickupStrip("C10"); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Morph_SolidToLiquid() { yield return Morph(MatterState.Solid, MatterState.Liquid, "C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid, "C10"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C10_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C10"); }

        // ---- C12: morph clips wired, pose fixes ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Morph_SolidToLiquid() { yield return Morph(MatterState.Solid, MatterState.Liquid, "C12"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C12"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid, "C12"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C12"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Pickup() { yield return FrameStrip.PickupStrip("C12"); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_PushLoop() { yield return FrameStrip.PushLoopStrip("C12"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Push() { yield return FrameStrip.PushStrip("C12"); CheckStrip(12, 6, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Run() { yield return FrameStrip.RunStrip("C12"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_IdleFidget() { yield return FrameStrip.FidgetStrip("C12"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_Refuse() { yield return FrameStrip.RefuseStrip("C12"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_ShoulderRun() { yield return FrameStrip.ShoulderCloseup("C12"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C12_ShoulderPush() { yield return FrameStrip.ShoulderPush("C12"); }

        // ---- C16: eyes in every form ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Idle_Solid() { yield return FrameStrip.IdleStrip("C16", MatterState.Solid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Idle_Liquid() { yield return FrameStrip.IdleStrip("C16", MatterState.Liquid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Idle_Gas() { yield return FrameStrip.IdleStrip("C16", MatterState.Gas); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_IdleGameplay_Solid() { yield return FrameStrip.IdleStripGameplay("C16", MatterState.Solid); CheckStrip(6, 3, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_IdleGameplay_Liquid() { yield return FrameStrip.IdleStripGameplay("C16", MatterState.Liquid); CheckStrip(6, 3, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_IdleGameplay_Gas() { yield return FrameStrip.IdleStripGameplay("C16", MatterState.Gas); CheckStrip(6, 3, 320, 320); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_BlinkCloseup() { yield return FrameStrip.BlinkCloseup("C16"); CheckStrip(8, 4, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Expressions_Solid() { yield return FrameStrip.ExpressionSheet("C16", MatterState.Solid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Expressions_Liquid() { yield return FrameStrip.ExpressionSheet("C16", MatterState.Liquid); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Expressions_Gas() { yield return FrameStrip.ExpressionSheet("C16", MatterState.Gas); CheckStrip(6, 3, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_SolidToLiquid() { yield return Morph(MatterState.Solid, MatterState.Liquid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_LiquidToSolid() { yield return Morph(MatterState.Liquid, MatterState.Solid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_SolidToGas() { yield return Morph(MatterState.Solid, MatterState.Gas, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_GasToSolid() { yield return Morph(MatterState.Gas, MatterState.Solid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_LiquidToGas() { yield return Morph(MatterState.Liquid, MatterState.Gas, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Morph_GasToLiquid() { yield return Morph(MatterState.Gas, MatterState.Liquid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_SolidToLiquid() { yield return MorphGameplay(MatterState.Solid, MatterState.Liquid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_LiquidToSolid() { yield return MorphGameplay(MatterState.Liquid, MatterState.Solid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_SolidToGas() { yield return MorphGameplay(MatterState.Solid, MatterState.Gas, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_GasToSolid() { yield return MorphGameplay(MatterState.Gas, MatterState.Solid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_LiquidToGas() { yield return MorphGameplay(MatterState.Liquid, MatterState.Gas, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_MorphGameplay_GasToLiquid() { yield return MorphGameplay(MatterState.Gas, MatterState.Liquid, "C16"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C16_Interrupt_LGL_150() { yield return FrameStrip.InterruptStrip("C16", MatterState.Liquid, MatterState.Gas, MatterState.Liquid, 150); CheckStrip(12, 6, 480, 360); }

        // ---- C17: death, reform, ground shadow ----
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Death_Solid() { yield return FrameStrip.DeathStrip("C17", MatterState.Solid); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Death_Liquid() { yield return FrameStrip.DeathStrip("C17", MatterState.Liquid); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Death_Gas() { yield return FrameStrip.DeathStrip("C17", MatterState.Gas); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Reform_Solid() { yield return FrameStrip.ReformStrip("C17"); CheckStrip(10, 5, 480, 360); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_Solid() { yield return FrameStrip.ShadowStill("C17", "Shadow_Solid", MatterState.Solid, new Vector3(0f, 0.1f, -2f)); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_Liquid() { yield return FrameStrip.ShadowStill("C17", "Shadow_Liquid", MatterState.Liquid, new Vector3(0f, 0.1f, -2f)); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_Gas() { yield return FrameStrip.ShadowStill("C17", "Shadow_Gas", MatterState.Gas, new Vector3(0f, 0.1f, -2f)); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_GasHigh() { yield return FrameStrip.ShadowStill("C17", "Shadow_GasHigh_2p8m", MatterState.Gas, new Vector3(0f, 0.1f, -2f), true, 400, 520, 1.4f); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_SolidOnPlate() { yield return FrameStrip.ShadowStill("C17", "Shadow_SolidOnPlate", MatterState.Solid, new Vector3(-4.2f, 0.1f, -4f)); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_LiquidOnPlate() { yield return FrameStrip.ShadowStill("C17", "Shadow_LiquidOnPlate", MatterState.Liquid, new Vector3(-4.2f, 0.1f, -4f)); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C17_Shadow_SolidByCrate() { yield return FrameStrip.ShadowStill("C17", "Shadow_SolidByCrate", MatterState.Solid, new Vector3(1.3f, 0.1f, -4f), false, 400, 360); }
    }
}

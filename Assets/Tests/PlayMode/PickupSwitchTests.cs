using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C04: pickup timing, object follow, buffered switch (CHARACTER_PLAN 4.2, 4.3).</summary>
    public class PickupSwitchTests
    {
        private TestRoom _room;
        private GameObject _item;

        [TearDown]
        public void TearDown()
        {
            if (_item != null) Object.Destroy(_item);
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.5f);
        }

        private Carryable SpawnItem(Vector3 pos)
        {
            _item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _item.transform.position = pos;
            _item.transform.localScale = Vector3.one * 0.3f;
            _item.layer = 8;
            _item.AddComponent<Rigidbody>();
            return _item.AddComponent<Carryable>();
        }

        [UnityTest]
        public IEnumerator Pickup_ReturnsToLocomotion_Within1s_AndObjectFollowsHoldPose()
        {
            yield return Setup();
            var carry = _room.Player.GetComponent<PlayerCarry>();
            var anim = _room.Player.GetComponentInChildren<SolidVisualController>(true).GetComponent<Animator>();
            var item = SpawnItem(new Vector3(0f, 0.15f, 0.6f));
            yield return new WaitForSeconds(0.5f);
            float y0 = item.transform.position.y;
            Assert.IsTrue(carry.TryPickup());
            float t0 = Time.time;
            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(y0, item.transform.position.y, 0.005f, "object moved in the first 0.15 s");
            yield return new WaitForSeconds(0.45f);
            float holdY = _room.Player.transform.position.y + 1.0f;
            Assert.AreEqual(holdY, item.transform.position.y, 0.05f, "object height at 0.6 s");

            bool pickUpSeen = false, backAt = false; float tBack = -1f;
            // PickUp state must have played, and Locomotion must be back within 1.0 s of the press.
            // (The state was entered ~0.08 s after the press; poll from now, the 0.6 s mark.)
            pickUpSeen = anim.GetCurrentAnimatorStateInfo(0).IsName("PickUp") || anim.IsInTransition(0) || anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion");
            while (Time.time - t0 < 1.0f)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                if (st.IsName("Locomotion") && !anim.IsInTransition(0)) { backAt = true; tBack = Time.time - t0; break; }
                yield return null;
            }
            Assert.IsTrue(pickUpSeen);
            Assert.IsTrue(backAt, "not back in Locomotion within 1.0 s of pickup");
            Debug.Log("[C04] pickup back in Locomotion at " + tBack.ToString("F2") + " s");
        }

        [UnityTest]
        public IEnumerator RequestSwitch_Succeeds_WhenCeilingClearsWithinBuffer()
        {
            yield return Setup();
            var sm = _room.StateMachine;
            sm.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.3f);
            var slab = TestRooms.CreateSlab(_room, new Vector3(0f, 1.9f, 0f), new Vector3(3f, 1f, 3f));   // underside at 1.4 m: Solid (1.7) does not fit
            yield return new WaitForFixedUpdate();
            int refused = 0;
            sm.SwitchRefused += _ => refused++;
            sm.RequestSwitch(MatterState.Solid);
            Assert.AreEqual(MatterState.Liquid, sm.CurrentState, "switched under the slab");
            yield return new WaitForSeconds(0.1f);
            Object.Destroy(slab);
            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(MatterState.Solid, sm.CurrentState, "buffered switch did not happen");
            Assert.AreEqual(0, refused, "SwitchRefused fired");
        }

        [UnityTest]
        public IEnumerator RequestSwitch_RefusedOnce_After250ms_WhenBlocked()
        {
            yield return Setup();
            var sm = _room.StateMachine;
            sm.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.3f);
            TestRooms.CreateSlab(_room, new Vector3(0f, 1.9f, 0f), new Vector3(3f, 1f, 3f));
            yield return new WaitForFixedUpdate();
            int refused = 0; float tRefused = -1f;
            sm.SwitchRefused += _ => { refused++; tRefused = Time.time; };
            float t0 = Time.time;
            sm.RequestSwitch(MatterState.Solid);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(0, refused, "refused before the buffer window expired");
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(1, refused, "SwitchRefused count");
            Assert.That(tRefused - t0, Is.InRange(0.24f, 0.30f), "refusal time");
            Assert.AreEqual(MatterState.Liquid, sm.CurrentState);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(1, refused, "SwitchRefused fired again");
        }
    }
}

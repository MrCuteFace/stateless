using UnityEngine;
using Stateless.Player;
using Stateless.World;

namespace Stateless.FX
{
    /// <summary>Player-side sounds that are not state shifts (those live in StateTransitionFx): landing, pick-up, drop, checkpoint.</summary>
    public class PlayerAudio : MonoBehaviour
    {
        private PlayerMotor _motor;
        private PlayerCarry _carry;
        private ChamberManager _chambers;

        private void OnEnable()
        {
            _motor = GetComponent<PlayerMotor>();
            _carry = GetComponent<PlayerCarry>();
            if (_motor != null) _motor.Landed += OnLanded;
            if (_carry != null) { _carry.PickedUp += OnPickedUp; _carry.Dropped += OnDropped; }
        }

        private void OnDisable()
        {
            if (_motor != null) _motor.Landed -= OnLanded;
            if (_carry != null) { _carry.PickedUp -= OnPickedUp; _carry.Dropped -= OnDropped; }
            if (_chambers != null) _chambers.ChamberChanged -= OnChamberChanged;
            _chambers = null;
        }

        private void Update()
        {
            // ChamberManager may be created after the player; attach lazily.
            if (_chambers == null && ChamberManager.Instance != null)
            {
                _chambers = ChamberManager.Instance;
                _chambers.ChamberChanged += OnChamberChanged;
            }
        }

        private void OnLanded(float impact)
        {
            if (impact < 3f) return;
            SfxPlayer.Play("land", transform.position, Mathf.Clamp01(impact / 12f) * 0.8f + 0.2f);
        }

        private void OnPickedUp(Carryable c) => SfxPlayer.Play("pickup", transform.position);
        private void OnDropped(Carryable c) => SfxPlayer.Play("drop", transform.position);
        private void OnChamberChanged(int index) { if (index > 0) SfxPlayer.Play("checkpoint", transform.position); }
    }
}

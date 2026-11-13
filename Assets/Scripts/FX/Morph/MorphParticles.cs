using System.Collections.Generic;
using UnityEngine;

namespace Stateless.FX
{
    /// <summary>
    /// C09: the seven pooled world-space particle systems of the morphs (CHARACTER_PLAN 5.5): Droplets, SplatDrops, Steam, Bubbles,
    /// Sparks, Rain, Dust. Systems are children named after their id, built by PlayerBuilder (max 60 particles each).
    /// <see cref="Emit"/> places and launches particles per kind (sizes, speeds and lifetimes from CHARACTER_PLAN section 3), relative to the
    /// player's feet (this transform's parent chain root).
    /// </summary>
    public class MorphParticles : MonoBehaviour
    {
        public static readonly string[] Ids = { "Droplets", "SplatDrops", "Steam", "Bubbles", "Sparks", "Rain", "Dust" };

        private readonly Dictionary<string, ParticleSystem> _systems = new Dictionary<string, ParticleSystem>();

        private void Awake() { Gather(); }

        private void Gather()
        {
            if (_systems.Count > 0) return;
            foreach (var id in Ids)
            {
                var t = transform.Find(id);
                if (t != null && t.TryGetComponent<ParticleSystem>(out var ps)) _systems[id] = ps;
            }
        }

        public ParticleSystem System(string id) { Gather(); return _systems.TryGetValue(id, out var ps) ? ps : null; }

        /// <summary>Live particles over all seven systems.</summary>
        public int AliveCount { get { Gather(); int n = 0; foreach (var ps in _systems.Values) n += ps.particleCount; return n; } }

        /// <param name="height">C14: when >= 0, Steam spawns at this height above the feet (+-0.12 m) instead of the 0.3-1.3 m default (S->G: the dissolve front; L->G: the puddle).</param>
        public void Emit(string id, int count, Color c, float height = -1f)
        {
            Gather();
            if (!_systems.TryGetValue(id, out var ps)) return;
            Vector3 feet = transform.root.position;
            // Particles are emitted in world space, so positions below are world positions.
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                Vector3 flat = new Vector3(dir.x, 0f, dir.z); if (flat.sqrMagnitude < 1e-4f) flat = Vector3.right; flat.Normalize();
                Vector3 pos, vel; float life, size; Color col = c;
                switch (id)
                {
                    case "Droplets":   // 3.1: flung outward from chest height, 2-3 m/s, 0.35 s
                        pos = feet + Vector3.up * Random.Range(0.8f, 1.1f) + flat * 0.2f;
                        vel = (flat + Vector3.up * Random.Range(0.1f, 0.5f)).normalized * Random.Range(2f, 3f);
                        size = Random.Range(0.07f, 0.13f); life = 0.35f; col = Color.Lerp(c, Color.white, 0.25f); break;
                    case "SplatDrops": // 3.1: radial along the floor
                        pos = feet + Vector3.up * 0.08f + flat * 0.25f;
                        vel = (flat + Vector3.up * Random.Range(0.15f, 0.45f)).normalized * Random.Range(2f, 3f);
                        size = Random.Range(0.07f, 0.13f); life = 0.4f; col = Color.Lerp(c, Color.white, 0.2f); break;
                    case "Steam":      // 3.2: soft violet puffs, rising 1.5-3 m/s, 0.4-0.6 s, size 0.25-0.40
                        pos = feet + Vector3.up * (height >= 0f ? Mathf.Max(0.05f, height + Random.Range(-0.12f, 0.12f)) : Random.Range(0.3f, 1.3f)) + flat * Random.Range(0.1f, 0.3f);   // C14: height override
                        vel = Vector3.up * Random.Range(1.5f, 3f) + flat * 0.3f; size = Random.Range(0.25f, 0.40f);
                        life = Random.Range(0.4f, 0.6f); col.a = 0.5f; break;
                    case "Bubbles":
                        pos = feet + Vector3.up * 0.3f + flat * Random.Range(0.1f, 0.3f);
                        vel = Vector3.up * Random.Range(0.6f, 1.0f); size = Random.Range(0.08f, 0.16f); life = 0.4f;
                        col = Color.Lerp(Color.white, c, 0.4f); break;
                    case "Rain":       // 3.6: thin streaks falling
                        pos = feet + Vector3.up * 1.2f + flat * Random.Range(0.05f, 0.3f);
                        vel = Vector3.down * Random.Range(5f, 7f); size = 0.02f; life = 0.22f; break;   // C19a R1: width 0.05 -> 0.02 (thin streaks)
                    case "Dust":
                        pos = feet + Vector3.up * 0.05f + flat * 0.2f;
                        vel = flat * Random.Range(0.8f, 1.5f) + Vector3.up * 0.15f; size = Random.Range(0.16f, 0.24f); life = 0.4f;
                        col = new Color(0.8f, 0.82f, 0.85f, 0.6f); break;
                    default:           // Sparks: 3.3 orange sparks from the chest
                        pos = feet + Vector3.up * 1.0f;
                        vel = (flat + Vector3.up * Random.Range(0.2f, 1.0f)).normalized * Random.Range(2.5f, 4.5f);
                        size = Random.Range(0.10f, 0.18f); life = Random.Range(0.35f, 0.55f); break;
                }
                ep.position = pos; ep.velocity = vel; ep.startLifetime = life; ep.startSize = size; ep.startColor = col;
                ep.rotation = Random.Range(0f, 360f);
                ps.Emit(ep, 1);
            }
        }
    }
}

using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Scatters several hazards on the ground around the kart. The hazard is another prefab, usually one with a
    /// <see cref="HazardTrap"/>.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Scatter Powerup")]
    public class ScatterPowerup : PowerupBehaviour
    {
        const float GroundProbeUp = 3f;
        const float GroundProbeDown = 7f;

        [Tooltip("Prefab spawned for every hazard.")]
        [SerializeField] GameObject hazardPrefab;
        [Tooltip("Number of hazards.")]
        [SerializeField, Min(1)] int count = 10;
        [Tooltip("Largest distance in metres from the kart to a hazard.")]
        public float radius = 3.5f;
        [Tooltip("Smallest distance in metres from the kart to a hazard.")]
        [SerializeField] float minDistance = 1.5f;
        [Tooltip("Layers that count as ground for the hazards.")]
        [SerializeField] LayerMask groundMask = ~0;
        [Tooltip("Height in metres above the ground at which the hazards are placed.")]
        [SerializeField] float groundOffset = 0.1f;

        protected override void OnLaunch()
        {
            var o = Owner.transform.position;
            var seed = OnlineItems.SeedOf(Usage);
            for (var i = 0; i < count; i++)
            {
                var angle = RaceClock.Value01(seed, 3 * i) * 2f * Mathf.PI;
                var offs = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Mathf.Sqrt(RaceClock.Value01(seed, 3 * i + 1)) * radius);
                if (offs.magnitude < minDistance) offs = offs.normalized * minDistance;
                var p = ItemSweep.Map(o, o + new Vector3(offs.x, 0f, offs.y), out var turn);
                if (GroundProbe.Down(p, GroundProbeUp, GroundProbeDown, groundMask, out var hit) && Kart.FromCollider(hit.collider) == null)
                    p = hit.point + Vector3.up * groundOffset;
                PowerupFx.SpawnAndLaunch(hazardPrefab, p, turn * Quaternion.Euler(0f, RaceClock.Value01(seed, 3 * i + 2) * 360f, 0f), Context);
            }
            Remove();
        }
    }
}

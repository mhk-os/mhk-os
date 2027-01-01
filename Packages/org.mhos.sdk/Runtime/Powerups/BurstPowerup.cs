using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Fires the same shot several times in a row. The shot is another prefab, for example one with a
    /// <see cref="StraightProjectile"/>.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Burst Powerup")]
    public class BurstPowerup : PowerupBehaviour
    {
        [Tooltip("Prefab spawned for every shot. It needs its own powerup component.")]
        public GameObject shotPrefab;
        [Tooltip("Number of shots.")]
        [SerializeField, Min(1)] int count = 3;
        [Tooltip("Seconds between two shots.")]
        [SerializeField] float interval = 0.5f;
        [Tooltip("Seconds before the first shot.")]
        [SerializeField] float firstDelay;

        /// <summary>Added up physics steps fall just short of a whole interval, so shots due within this many seconds fire now.</summary>
        const float DueTolerance = 1e-4f;

        float elapsed;
        int fired;

        protected override void OnLaunch()
        {
            if (firstDelay <= 0f) Fire();
        }

        protected override void Step(float dt)
        {
            elapsed += dt;
            while (fired < count && elapsed >= firstDelay + fired * interval - DueTolerance && isActiveAndEnabled) Fire();
        }

        void Fire()
        {
            if (Owner == null || shotPrefab == null)
            {
                Remove();
                return;
            }
            PowerupFx.SpawnAndLaunch(shotPrefab, Owner.transform.position, Owner.transform.rotation, Context.WithShot(fired));
            if (++fired >= count) Remove();
        }
    }
}

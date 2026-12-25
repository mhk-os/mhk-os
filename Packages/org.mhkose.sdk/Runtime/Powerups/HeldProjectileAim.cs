using MHK.Core;
using MHK.Karts;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Floats the held item above the driver's head and points it where the next shot will fly. Put it on the root of the
    /// held prefab of an item that fires a <see cref="StraightProjectile"/>.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Held Projectile Aim")]
    public class HeldProjectileAim : MonoBehaviour
    {
        [Tooltip("Height in metres of the item above the driver's head.")]
        [SerializeField] float headClearance = 0.6f;
        [Tooltip("Height in metres of the item above the kart when the kart has no driver.")]
        [SerializeField] float fallbackHeight = 1.8f;
        [Tooltip("How quickly the item follows the movement of the driver's head. Higher is quicker, and 0 follows it exactly.")]
        [SerializeField] float heightSharpness = 12f;

        Kart kart;
        StraightProjectile shot;
        Vector3 localPosition;
        bool placed;

        void Start()
        {
            kart = GetComponentInParent<Kart>();
            var def = kart != null && kart.Inventory != null ? kart.Inventory.Held : null;
            shot = def != null && def.usePrefab != null ? def.usePrefab.GetComponent<StraightProjectile>() : null;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (kart == null) return;
            var target = kart.Visual != null && kart.Visual.TryGetDriverTop(out var top)
                ? top + Vector3.up * headClearance
                : Vector3.up * fallbackHeight;
            localPosition = placed && heightSharpness > 0f
                ? Vector3.Lerp(localPosition, target, Smoothing.Factor(heightSharpness, Time.deltaTime))
                : target;
            placed = true;
            transform.localPosition = localPosition;

            var aim = shot != null ? shot.aim : ProjectileAim.KartForward;
            var dir = StraightProjectile.AimDirection(kart, aim, kart.CurrentInput.lookBack);
            transform.rotation = StraightProjectile.AimRotation(kart, aim, dir);
        }
    }
}

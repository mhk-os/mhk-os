using MHK.Modding;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Serialization;

namespace MHK.Powerups
{
    /// <summary>
    /// Drops the held item onto the ground with an animation. Add a <see cref="HazardTrap"/> to give it an effect once it
    /// lies there.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Held Item Drop Powerup")]
    public class HeldItemDropPowerup : PowerupBehaviour
    {
        const float GroundProbeUp = 2f;
        const float GroundProbeDown = 6f;

        [Tooltip("The item's model, a child with a Held Item Animation. The last frame of its clip is the pose on the ground.")]
        [SerializeField, FormerlySerializedAs("addOn")] HeldItemAnimation model;
        [Tooltip("Time in seconds in the animation at which the item lies on the ground and becomes active.")]
        [SerializeField] float landTime = 0.5f;
        [Tooltip("Size on the ground compared to the held item. The item grows or shrinks to it while it drops.")]
        [SerializeField, Min(0.01f)] float restScale = 1f;
        [Tooltip("Layers the item can lie on.")]
        [SerializeField] LayerMask groundMask = ~0;
        [Tooltip("Components that are turned off until the item lies on the ground, such as its Hazard Trap.")]
        [SerializeField] Behaviour[] activateOnLanding;
        [Tooltip("Played when the item lands.")]
        [SerializeField] AudioClip landSound;

        float t;
        bool landed, onGround;
        Vector3 heldScale;

        protected override void OnLaunch()
        {
            SetEnabled(activateOnLanding, false);
            heldScale = transform.localScale;
            if (model == null)
            {
                Remove();
                return;
            }
            var parent = KartMounts.Frame(Owner);
            var yaw = Quaternion.Euler(0f, parent.eulerAngles.y, 0f);
            transform.SetPositionAndRotation(parent.TransformPoint(KartMounts.Point(Owner, HeldMountOr(HeldMount.Back))), yaw);
            model.Sample(0f);
            model.transform.GetPositionAndRotation(out var modelPosition, out var modelRotation);
            var rest = RestPointOfLastFrame(modelPosition);
            model.transform.SetPositionAndRotation(modelPosition, modelRotation);
            var ground = ItemSweep.Map(Owner.transform.position, rest, out var turn);
            SnapToGround(ground, turn * yaw, ground + turn * (modelPosition - rest), turn * modelRotation);
        }

        Vector3 RestPointOfLastFrame(Vector3 fallback)
        {
            model.Sample(model.Length);
            var rest = PoseBounds(model.gameObject, out var end) ? new Vector3(end.center.x, end.min.y, end.center.z) : fallback;
            model.Sample(0f);
            return rest;
        }

        void SnapToGround(Vector3 rest, Quaternion yaw, Vector3 modelPosition, Quaternion modelRotation)
        {
            var ground = rest;
            var tilt = Quaternion.identity;
            if (ItemPhysics.TryGroundBelow(rest, GroundProbeUp, GroundProbeDown, out var hit, groundMask))
            {
                ground = hit.point;
                tilt = Quaternion.FromToRotation(Vector3.up, hit.normal);
                onGround = true;
            }
            transform.SetPositionAndRotation(ground, tilt * yaw);
            model.transform.SetPositionAndRotation(ground + tilt * (modelPosition - rest), tilt * modelRotation);
        }

        protected override void Step(float dt)
        {
            if (model == null || t > model.Length) return;
            t += dt;
            if (restScale != 1f) transform.localScale = heldScale * Mathf.Lerp(1f, restScale, landTime > 0f ? t / landTime : 1f);
            if (landed || t < landTime) return;
            landed = true;
            if (!onGround)
            {
                Remove();
                return;
            }
            SetEnabled(activateOnLanding, true);
            PlaySfx(landSound, transform.position);
        }

        void Update()
        {
            if (model == null || t > model.Length + Time.fixedDeltaTime) return;
            model.Sample(Mathf.Min(t + PoseInterpolation.StepShare * Time.fixedDeltaTime, model.Length));
        }

        static bool PoseBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            var any = false;
            Mesh baked = null;
            using (ListPool<Renderer>.Get(out var renderers))
            using (ListPool<Vector3>.Get(out var vertices))
            {
                root.GetComponentsInChildren(renderers);
                foreach (var r in renderers)
                {
                    if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                    {
                        if (baked == null) baked = new Mesh();
                        skin.BakeMesh(baked);
                        baked.GetVertices(vertices);
                        var m = skin.transform.localToWorldMatrix;
                        foreach (var v in vertices) Encapsulate(ref bounds, ref any, m.MultiplyPoint3x4(v));
                    }
                    else if (r is MeshRenderer)
                    {
                        if (!any) { bounds = r.bounds; any = true; }
                        else bounds.Encapsulate(r.bounds);
                    }
                }
            }
            if (baked != null) Destroy(baked);
            return any;
        }

        static void Encapsulate(ref Bounds bounds, ref bool any, Vector3 p)
        {
            if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
            else bounds.Encapsulate(p);
        }
    }
}

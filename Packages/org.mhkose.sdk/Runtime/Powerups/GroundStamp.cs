using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Draws a flat round mesh as a decal on the ground below it. It must run after every script that moves or scales the
    /// mesh in the same frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class GroundStamp : MonoBehaviour
    {
        const float GroundProbeUp = 2f;
        const float GroundProbeDown = 4f;
        const float MinForwardSqr = 1e-6f;

        Bounds meshBounds;
        GroundDecal decal;

        /// <summary>Hides the mesh and adds its decal. The decal can't be a child of the mesh, whose scale can pass through 0.</summary>
        public static void Attach(MeshFilter filter, MeshRenderer renderer)
        {
            var stamp = filter.gameObject.AddComponent<GroundStamp>();
            stamp.meshBounds = filter.sharedMesh.bounds;
            var go = new GameObject(filter.name + " (ground)") { layer = filter.gameObject.layer };
            go.transform.SetParent(PowerupFx.Root, false);
            stamp.decal = go.AddComponent<GroundDecal>();
            go.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            renderer.enabled = false;
            go.SetActive(stamp.isActiveAndEnabled);
            stamp.Stamp();
        }

        void OnEnable()
        {
            if (decal != null) decal.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            if (decal != null) decal.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (decal != null) Destroy(decal.gameObject);
        }

        void LateUpdate() => Stamp();

        void Stamp()
        {
            var t = transform;
            var centre = t.TransformPoint(meshBounds.center);
            var scale = t.lossyScale;
            var radius = Mathf.Max(meshBounds.extents.x * Mathf.Abs(scale.x), meshBounds.extents.z * Mathf.Abs(scale.z));
            var up = Vector3.up;
            if (ItemPhysics.TryGroundBelow(centre, GroundProbeUp, GroundProbeDown, out var hit, Physics.DefaultRaycastLayers))
            {
                centre = hit.point;
                up = hit.normal;
            }
            var forward = Vector3.ProjectOnPlane(t.forward, up);
            if (forward.sqrMagnitude < MinForwardSqr) forward = Vector3.Cross(t.right, up);
            decal.Stamp(centre, Quaternion.LookRotation(forward, up), radius);
        }
    }
}

using System;
using System.Collections.Generic;
using MHK.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Race
{
    /// <summary>What a loose prop is made of. It decides how heavy the prop is.</summary>
    public enum PropMaterial
    {
        /// <summary>Guessed from the name of the object or those of its meshes and materials. Wood if no name fits.</summary>
        Auto,
        /// <summary>Plastic and cardboard, such as cones and cartons.</summary>
        Light,
        /// <summary>Hay and straw bales.</summary>
        Straw,
        /// <summary>Wooden things such as crates and barrels.</summary>
        Wood,
        /// <summary>Hollow metal, such as bins and metal barrels.</summary>
        SheetMetal,
        /// <summary>Solid or filled metal, such as hydrants.</summary>
        Iron,
        /// <summary>Rocks and boulders.</summary>
        Stone,
        /// <summary>Keeps the mass set on the rigidbody.</summary>
        Authored,
    }

    /// <summary>
    /// Densities and mass limits of loose props. Densities are in kilograms per cubic metre of the colliders' bounding boxes
    /// and are tuned to the light karts.
    /// </summary>
    [Serializable]
    public class PropMassSettings
    {
        [Tooltip("Density of plastic and cardboard props in kilograms per cubic metre.")]
        [Min(0f)] public float light = 0.5f;
        [Tooltip("Density of hay and straw bales in kilograms per cubic metre.")]
        [Min(0f)] public float straw = 3f;
        [Tooltip("Density of wooden props in kilograms per cubic metre. Also used when the material is not recognised.")]
        [Min(0f)] public float wood = 4f;
        [Tooltip("Density of hollow metal props in kilograms per cubic metre.")]
        [Min(0f)] public float sheetMetal = 4f;
        [Tooltip("Density of solid metal props in kilograms per cubic metre.")]
        [Min(0f)] public float iron = 10f;
        [Tooltip("Density of rocks and boulders in kilograms per cubic metre.")]
        [Min(0f)] public float stone = 16f;
        [Tooltip("Smallest mass of a prop, as a share of the default kart's mass.")]
        [Min(0f)] public float minKartShare = 0.05f;
        [Tooltip("Largest mass of a prop other than a rock, as a share of the default kart's mass. Heavier props slow a kart down more when it hits them.")]
        [Min(0f)] public float maxKartShare = 0.4f;
        [Tooltip("Largest mass of a rock, as a share of the default kart's mass. If it is too high, karts can't push rocks away.")]
        [Min(0f)] public float stoneMaxKartShare = 1.5f;

        public float Density(PropMaterial material) => material switch
        {
            PropMaterial.Light => light,
            PropMaterial.Straw => straw,
            PropMaterial.SheetMetal => sheetMetal,
            PropMaterial.Iron => iron,
            PropMaterial.Stone => stone,
            _ => wood,
        };

        public float MaxKartShare(PropMaterial material) => material == PropMaterial.Stone ? stoneMaxKartShare : maxKartShare;
    }

    /// <summary>Sets the mass of loose props from their size and material when a track loads.</summary>
    public static class PropMass
    {
        static readonly (string part, PropMaterial material)[] NameParts =
        {
            ("metalkiste", PropMaterial.Iron), ("hydrant", PropMaterial.Iron),
            ("holz", PropMaterial.Wood), ("wood", PropMaterial.Wood),
            ("metal", PropMaterial.SheetMetal), ("oil", PropMaterial.SheetMetal), ("briefkasten", PropMaterial.SheetMetal),
            ("mailbox", PropMaterial.SheetMetal), ("tonne", PropMaterial.SheetMetal), ("hammer", PropMaterial.SheetMetal),
            ("fels", PropMaterial.Stone), ("stein", PropMaterial.Stone), ("stone", PropMaterial.Stone),
            ("boulder", PropMaterial.Stone), ("brocken", PropMaterial.Stone),
            ("heu", PropMaterial.Straw), ("stroh", PropMaterial.Straw), ("straw", PropMaterial.Straw), ("hay", PropMaterial.Straw),
            ("karton", PropMaterial.Light), ("carton", PropMaterial.Light), ("cardboard", PropMaterial.Light),
            ("huetchen", PropMaterial.Light), ("cone", PropMaterial.Light), ("begrenzung", PropMaterial.Light),
            ("absperrung", PropMaterial.Light), ("bollard", PropMaterial.Light), ("barrier", PropMaterial.Light),
            ("kiste", PropMaterial.Wood), ("crate", PropMaterial.Wood), ("box", PropMaterial.Wood), ("barrel", PropMaterial.Wood),
            ("fass", PropMaterial.Wood), ("brett", PropMaterial.Wood), ("plank", PropMaterial.Wood),
            ("klavier", PropMaterial.Wood), ("piano", PropMaterial.Wood),
        };

        static readonly List<Rigidbody> Bodies = new();
        static readonly List<Collider> Colliders = new();
        static readonly List<MeshFilter> Meshes = new();
        static readonly List<Renderer> Renderers = new();
        static readonly List<Material> Materials = new();

        /// <summary>Replaces the masses stored in the scene, except on props whose material is Authored.</summary>
        public static void Apply(Scene scene, GameConfig cfg)
        {
            if (!scene.IsValid() || cfg.defaultPhysics == null) return;
            var s = cfg.propMass;
            var kart = cfg.defaultPhysics.mass;
            foreach (var root in scene.GetRootGameObjects())
            {
                root.GetComponentsInChildren(true, Bodies);
                foreach (var body in Bodies)
                {
                    if (body.isKinematic || body.TryGetComponent<TrackHazard>(out _)) continue;
                    var material = MaterialOf(body);
                    if (material == PropMaterial.Authored) continue;
                    var volume = BoundingVolume(body);
                    if (volume > 0f) body.mass = Mathf.Clamp(volume * s.Density(material), s.minKartShare * kart, s.MaxKartShare(material) * kart);
                }
            }
            Bodies.Clear();
            Colliders.Clear();
            Meshes.Clear();
            Renderers.Clear();
            Materials.Clear();
        }

        static PropMaterial MaterialOf(Rigidbody body)
        {
            if (body.TryGetComponent<PhysicsProp>(out var prop) && prop.material != PropMaterial.Auto) return prop.material;
            if (FromName(body.name, out var material)) return material;
            body.GetComponentsInChildren(true, Meshes);
            foreach (var f in Meshes)
                if (f.sharedMesh != null && FromName(f.sharedMesh.name, out material)) return material;
            body.GetComponentsInChildren(true, Renderers);
            foreach (var r in Renderers)
            {
                r.GetSharedMaterials(Materials);
                foreach (var m in Materials)
                    if (m != null && FromName(m.name, out material)) return material;
            }
            return PropMaterial.Wood;
        }

        static bool FromName(string name, out PropMaterial material)
        {
            foreach (var (part, m) in NameParts)
            {
                if (name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                material = m;
                return true;
            }
            material = PropMaterial.Auto;
            return false;
        }

        static float BoundingVolume(Rigidbody body)
        {
            var volume = 0f;
            body.GetComponentsInChildren(true, Colliders);
            foreach (var c in Colliders)
                if (!c.isTrigger && c.GetComponentInParent<Rigidbody>(true) == body) volume += BoundingVolume(c);
            return volume;
        }

        static float BoundingVolume(Collider c)
        {
            Vector3 size;
            switch (c)
            {
                case BoxCollider box:
                    size = box.size;
                    break;
                case SphereCollider sphere:
                    size = Vector3.one * (2f * sphere.radius);
                    break;
                case CapsuleCollider capsule:
                    size = Vector3.one * (2f * capsule.radius);
                    size[capsule.direction] = Mathf.Max(capsule.height, size[capsule.direction]);
                    break;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    size = mesh.sharedMesh.bounds.size;
                    break;
                default:
                    return 0f;
            }
            var scale = c.transform.lossyScale;
            return Mathf.Abs(size.x * scale.x * size.y * scale.y * size.z * scale.z);
        }
    }
}

using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Validation
{
    /// <summary>Things on the track that can move a kart in ways its own physics cannot.</summary>
    [Flags]
    public enum TrackRegion
    {
        None = 0,
        /// <summary>Speed pads.</summary>
        Boost = 1,
        /// <summary>Push zones, which move karts without changing their velocity.</summary>
        Push = 2,
        /// <summary>Moving props and hazards, which are missing from the copy of the track.</summary>
        Mover = 4,
        /// <summary>Collapsing bridges.</summary>
        Bridge = 8,
    }

    /// <summary>
    /// Copy of the track's fixed colliders in a physics scene of its own, used to check runs without disturbing the race.
    /// Create one per loaded track and dispose it afterwards.
    /// </summary>
    public sealed class TrackContext : IDisposable
    {
        const float BoostMargin = 3f;
        const float PushMargin = 2f;
        const float MoverMargin = 8f;
        const int OverlapCapacity = 32;

        public TrackRuntime Track { get; }
        /// <summary>The physics scene with the copy.</summary>
        public PhysicsScene Physics { get; }
        public int ObstacleMask { get; }
        /// <summary>Strength of gravity in m/s².</summary>
        public float Gravity { get; }
        /// <summary>Number of copied colliders.</summary>
        public int ColliderCount { get; private set; }

        readonly Scene scene;
        readonly KartPhysics template;
        readonly List<Bounds> boosts = new(), movers = new();
        readonly List<(Bounds bounds, float speed)> pushes = new();
        readonly List<CollapsingBridge> bridges = new();
        readonly Collider[] overlaps = new Collider[OverlapCapacity];
        readonly List<(KartSpec spec, ResimKart kart)> karts = new();
        BoxCollider probe;
        bool disposed;

        TrackContext(TrackRuntime track, KartPhysics template)
        {
            Track = track;
            this.template = template;
            ObstacleMask = track.ObstacleMask;
            Gravity = UnityEngine.Physics.gravity.magnitude;
            scene = SceneManager.CreateScene($"Validation {track.name} {Guid.NewGuid():N}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            Physics = scene.GetPhysicsScene();
        }

        /// <summary>Copies the track and the race's overlay scenes. Simulated karts take their settings from the template.</summary>
        public static TrackContext Create(TrackRuntime track, KartPhysics template)
        {
            var ctx = new TrackContext(track, template);
            var root = new GameObject("Static copy");
            SceneManager.MoveGameObjectToScene(root, ctx.scene);
            var holders = new Dictionary<TrackSurface, Transform>();
            ctx.Collect(track.gameObject.scene, root.transform, holders);
            var race = RaceManager.Current;
            if (race != null && race.TrackRuntime == track)
                foreach (var overlay in race.OverlayScenes)
                    if (overlay.IsValid() && overlay.isLoaded) ctx.Collect(overlay, root.transform, holders);
            ctx.AddProbe(root.transform);
            return ctx;
        }

        void Collect(Scene source, Transform root, Dictionary<TrackSurface, Transform> holders)
        {
            var colliders = new List<Collider>();
            foreach (var go in source.GetRootGameObjects())
            {
                foreach (var zone in go.GetComponentsInChildren<TrackZone>()) AddZone(zone);
                bridges.AddRange(go.GetComponentsInChildren<CollapsingBridge>());
                foreach (var animator in go.GetComponentsInChildren<PropAnimator>())
                    foreach (var c in animator.GetComponentsInChildren<Collider>())
                        AddMover(c.bounds);
                go.GetComponentsInChildren(colliders);
                foreach (var c in colliders) Consider(c, root, holders);
            }
        }

        void AddProbe(Transform root)
        {
            var probeObject = new GameObject("Probe") { layer = 2 };
            probeObject.transform.SetParent(root, false);
            probe = probeObject.AddComponent<BoxCollider>();
            probe.isTrigger = true;
        }

        void AddZone(TrackZone zone)
        {
            if (!zone.isActiveAndEnabled || !zone.TryGetComponent<BoxCollider>(out var box)) return;
            var b = box.bounds;
            if (zone.kind == TrackZoneKind.Boost)
            {
                b.Expand(2f * BoostMargin);
                boosts.Add(b);
            }
            else if (zone.kind == TrackZoneKind.Push)
            {
                b.Expand(2f * PushMargin);
                pushes.Add((b, zone.pushFalloff ? TrackZone.MaxPushSpeed : Mathf.Min(Mathf.Abs(zone.value), TrackZone.MaxPushSpeed)));
            }
        }

        void AddMover(Bounds b)
        {
            b.Expand(2f * MoverMargin);
            movers.Add(b);
        }

        void Consider(Collider c, Transform root, Dictionary<TrackSurface, Transform> holders)
        {
            if (!c.enabled || !c.gameObject.activeInHierarchy || c.isTrigger) return;
            if (c.attachedRigidbody != null)
            {
                AddMover(c.bounds);
                return;
            }
            if (c.GetComponentInParent<PropAnimator>() != null) return;
            if (c is not (BoxCollider or SphereCollider or CapsuleCollider or MeshCollider)) return;
            var surface = TrackSurface.Of(c);
            var parent = surface != null ? HolderFor(surface, root, holders) : root;
            Copy(c, parent);
            ColliderCount++;
        }

        static Transform HolderFor(TrackSurface surface, Transform root, Dictionary<TrackSurface, Transform> holders)
        {
            if (holders.TryGetValue(surface, out var holder)) return holder;
            var go = new GameObject(surface.name);
            go.transform.SetParent(root, false);
            var copy = go.AddComponent<TrackSurface>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(surface), copy);
            holders[surface] = go.transform;
            return go.transform;
        }

        static void Copy(Collider c, Transform parent)
        {
            var t = c.transform;
            var go = new GameObject(c.name) { layer = c.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(t.position, t.rotation);
            go.transform.localScale = t.lossyScale;
            Collider copy;
            switch (c)
            {
                case BoxCollider b:
                    var box = go.AddComponent<BoxCollider>();
                    box.center = b.center;
                    box.size = b.size;
                    copy = box;
                    break;
                case SphereCollider s:
                    var sphere = go.AddComponent<SphereCollider>();
                    sphere.center = s.center;
                    sphere.radius = s.radius;
                    copy = sphere;
                    break;
                case CapsuleCollider k:
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.center = k.center;
                    capsule.radius = k.radius;
                    capsule.height = k.height;
                    capsule.direction = k.direction;
                    copy = capsule;
                    break;
                default:
                    var m = (MeshCollider)c;
                    var mesh = go.AddComponent<MeshCollider>();
                    mesh.cookingOptions = m.cookingOptions;
                    mesh.convex = m.convex;
                    mesh.sharedMesh = m.sharedMesh;
                    copy = mesh;
                    break;
            }
            copy.sharedMaterial = c.sharedMaterial;
            copy.contactOffset = c.contactOffset;
            copy.includeLayers = c.includeLayers;
            copy.excludeLayers = c.excludeLayers;
            copy.hasModifiableContacts = c.hasModifiableContacts;
        }

        public TrackRegion Classify(Vector3 position)
        {
            var r = TrackRegion.None;
            foreach (var b in boosts)
                if (b.Contains(position)) { r |= TrackRegion.Boost; break; }
            foreach (var p in pushes)
                if (p.bounds.Contains(position)) { r |= TrackRegion.Push; break; }
            foreach (var b in movers)
                if (b.Contains(position)) { r |= TrackRegion.Mover; break; }
            foreach (var b in bridges)
                if (b != null && b.Contains(position)) { r |= TrackRegion.Bridge; break; }
            return r;
        }

        /// <summary>Speed in m/s of the strongest push zone at a point, or 0.</summary>
        public float PushSpeedAt(Vector3 position)
        {
            var speed = 0f;
            foreach (var p in pushes)
                if (p.bounds.Contains(position)) speed = Mathf.Max(speed, p.speed);
            return speed;
        }

        /// <summary>The distance is infinite when there is no ground within the limit.</summary>
        public bool GroundBelow(Vector3 origin, float maxDistance, out float distance)
        {
            var hit = Physics.Raycast(origin, Vector3.down, out var h, maxDistance, ObstacleMask, QueryTriggerInteraction.Ignore);
            distance = hit ? h.distance : float.PositiveInfinity;
            return hit;
        }

        /// <summary>Finds the first wall on the way between two points. Faces seen from behind don't count.</summary>
        public bool WallBetween(Vector3 from, Vector3 to, float wallMaxNormalY, out RaycastHit hit)
        {
            var d = to - from;
            var length = d.magnitude;
            hit = default;
            if (length < 1e-4f || !Physics.Raycast(from, d / length, out hit, length, ObstacleMask, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(hit.normal.y) < wallMaxNormalY) return true;
            var surface = TrackSurface.Of(hit.collider);
            return surface != null && surface.kind == SurfaceKind.Wall;
        }

        /// <summary>How many metres deep the chassis is inside the track at a pose.</summary>
        public float ChassisPenetration(Vector3 position, Quaternion rotation, KartSpec spec)
        {
            var centre = position + rotation * spec.chassisCentre;
            var n = Physics.OverlapBox(centre, spec.chassisHalfExtents, overlaps, rotation, ObstacleMask, QueryTriggerInteraction.Ignore);
            if (n == 0) return 0f;
            probe.center = Vector3.zero;
            probe.size = spec.chassisHalfExtents * 2f;
            var deepest = 0f;
            for (var i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (c.attachedRigidbody != null) continue;
                var t = c.transform;
                if (UnityEngine.Physics.ComputePenetration(probe, centre, rotation, c, t.position, t.rotation, out _, out var depth))
                    deepest = Mathf.Max(deepest, depth);
            }
            return deepest;
        }

        /// <summary>Builds the simulated kart early, while the race loads.</summary>
        public void Prepare(KartSpec spec) => KartFor(spec).SetActive(false);

        /// <summary>Activates the simulated kart for these physics and deactivates all others.</summary>
        internal ResimKart KartFor(KartSpec spec)
        {
            ResimKart found = null;
            foreach (var (s, k) in karts)
            {
                if (found == null && s.SamePhysics(spec)) found = k;
                else k.SetActive(false);
            }
            if (found == null)
            {
                found = new ResimKart(scene, template, spec);
                karts.Add((spec, found));
            }
            found.SetActive(true);
            return found;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            karts.Clear();
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
        }
    }

    /// <summary>A kart with nothing but physics, used for simulations.</summary>
    internal sealed class ResimKart
    {
        public readonly KartPhysics physics;
        public readonly ResimContactProbe contacts;
        readonly GameObject gameObject;

        public ResimKart(Scene scene, KartPhysics template, KartSpec spec)
        {
            gameObject = new GameObject("Re-simulated kart") { layer = template.gameObject.layer };
            gameObject.SetActive(false);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            physics = gameObject.AddComponent<KartPhysics>();
            contacts = gameObject.AddComponent<ResimContactProbe>();
            physics.CopySettings(template);
            physics.Profile = spec.profile;
            gameObject.SetActive(true);
            physics.ClassFactor = spec.classFactor;
            physics.SpeedScale = spec.speedScale;
        }

        public void SetActive(bool active)
        {
            if (gameObject.activeSelf != active) gameObject.SetActive(active);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Race
{
    public partial class PropAnimator
    {
        // The picture races ahead, then the clock catches up without the clip jumping or running backwards.
        struct Rush
        {
            const double Duration = 1.2;
            double start, carry;
            public bool Active { get; private set; }

            public void Start(double now)
            {
                carry = Lead(now);
                start = now;
                Active = true;
            }

            public double Lead(double now)
            {
                if (!Active) return 0;
                double t = (now - start) / Duration;
                if (t < 0 || t >= 1)
                {
                    Active = false;
                    return 0;
                }
                return (carry + (2.7 * Duration - 3 * carry) * t) * (1 - t) * (1 - t);
            }
        }

        Rush cosmeticRush;
        List<Preview> previews;
        List<Collider> movingWalls;
        bool started;

        // By Start all the other animators have placed their bodies at the same clock time.
        void Start()
        {
            started = true;
            if (PhysicsDriven && current != null) RegisterMovingWalls();
        }

        // Imported stompers may have a separate, solid moving wall driven by its own copy of the motion.
        // Ordinary track surfaces, including animated ones, need an explicit TrackHazard to participate.
        void RegisterMovingWalls()
        {
            foreach (var b in bodies)
            {
                if (b == null || !b.isKinematic || b.TryGetComponent<TrackHazard>(out _) || b.TryGetComponent<TrackSurface>(out _)) continue;
                var machine = Companion(b);
                if (machine == null) continue;
                foreach (var c in b.GetComponentsInChildren<Collider>())
                {
                    if (c.attachedRigidbody != b || c.isTrigger || c.TryGetComponent<TrackSurface>(out _)) continue;
                    (movingWalls ??= new()).Add(c);
                    TrackHazard.Machines[c] = machine;
                }
            }
            if (movingWalls != null) TrackHazard.Revision++;
        }

        Rigidbody Companion(Rigidbody wall)
        {
            if (transform.parent == null) return null;
            foreach (var other in TrackHazard.Machines.Values)
            {
                if (other == null || (other.position - wall.position).sqrMagnitude > 0.25f) continue;
                var player = other.GetComponentInParent<PropAnimator>();
                if (player != null && player != this && player.transform.parent == transform.parent) return other;
            }
            return null;
        }

        internal static void Overcome(Rigidbody machine, Vector3 contact)
        {
            var owner = machine.GetComponentInParent<PropAnimator>();
            if (owner == null || !owner.isActiveAndEnabled || owner.current == null) return;
            if (machine.GetComponentInChildren<MeshRenderer>() != null)
            {
                owner.RushBody(machine);
                return;
            }

            // Some imports keep only the collision mesh on the hazard. Find its visible counterpart where it was
            // struck, not by clip or object name (several presses can share both).
            var props = owner.transform.parent;
            if (props == null) return;
            PropAnimator closest = null;
            Rigidbody visible = null;
            float best = 3f * 3f;
            using (ListPool<Renderer>.Get(out var renderers))
            {
                props.GetComponentsInChildren(renderers);
                foreach (var r in renderers)
                {
                    if (r is not (MeshRenderer or SkinnedMeshRenderer) || !r.enabled) continue;
                    var distance = r.bounds.SqrDistance(contact);
                    if (distance >= best) continue;
                    var player = r.GetComponentInParent<PropAnimator>();
                    if (player == null || !player.isActiveAndEnabled || player.current == null || player.transform.parent != props) continue;
                    var body = r.GetComponentInParent<Rigidbody>();
                    if (player.PhysicsDriven && body == null) continue;
                    best = distance;
                    closest = player;
                    visible = body;
                }
            }
            if (closest == null) return;
            if (closest.PhysicsDriven) closest.RushBody(visible);
            else closest.cosmeticRush.Start(RaceClock.RenderSeconds);
        }

        // Sample only the struck branch on a render-only hierarchy. Sampling the live group, even briefly,
        // would write into interpolated rigidbodies and the other machines in the same clip.
        sealed class Preview
        {
            public readonly Rigidbody body;
            public readonly GameObject root;
            public Rush rush;
            readonly List<MeshRenderer> originals = new();

            public Preview(Transform animator, Rigidbody machine)
            {
                body = machine;
                root = new GameObject("Machine burst");
                root.transform.SetParent(animator, false);
                var target = Path(machine.transform, animator);
                CopyMeshes(machine.transform, target);
                root.SetActive(false);
            }

            Transform Path(Transform source, Transform animator)
            {
                if (source == animator) return root.transform;
                return Node(source, Path(source.parent, animator));
            }

            static Transform Node(Transform source, Transform parent)
            {
                var t = new GameObject(source.name) { layer = source.gameObject.layer }.transform;
                t.SetParent(parent, false);
                t.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
                t.localScale = source.localScale;
                return t;
            }

            void CopyMeshes(Transform source, Transform target)
            {
                if (source.TryGetComponent<MeshRenderer>(out var r) && r.enabled && !r.forceRenderingOff && source.TryGetComponent<MeshFilter>(out var mesh))
                {
                    originals.Add(r);
                    target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                    var copy = target.gameObject.AddComponent<MeshRenderer>();
                    copy.sharedMaterials = r.sharedMaterials;
                    copy.shadowCastingMode = r.shadowCastingMode;
                    copy.receiveShadows = r.receiveShadows;
                    copy.renderingLayerMask = r.renderingLayerMask;
                }
                foreach (Transform child in source)
                    if (child.gameObject.activeSelf && !child.TryGetComponent<Rigidbody>(out _) && child != root.transform)
                        CopyMeshes(child, Node(child, target));
            }

            public void Show(bool show)
            {
                if (root.activeSelf == show) return;
                foreach (var r in originals)
                    if (r != null) r.forceRenderingOff = show;
                root.SetActive(show);
            }
        }

        void RushBody(Rigidbody machine)
        {
            previews ??= new();
            var now = RaceClock.RenderSeconds;
            foreach (var p in previews)
                if (p.body == machine)
                {
                    p.rush.Start(now);
                    return;
                }
            var preview = new Preview(transform, machine);
            preview.rush.Start(now);
            previews.Add(preview);
        }

        void DrawPreviews(double now)
        {
            foreach (var p in previews)
            {
                if (!p.rush.Active) continue;
                var lead = p.rush.Lead(now);
                p.Show(p.rush.Active && p.body != null && p.body.gameObject.activeInHierarchy);
                if (p.root.activeSelf) current.SampleAnimation(p.root, ClipTime(now + lead));
            }
        }

        void StopPreviews()
        {
            if (movingWalls != null)
            {
                foreach (var c in movingWalls) TrackHazard.Machines.Remove(c);
                TrackHazard.Revision++;
                movingWalls = null;
            }
            cosmeticRush = default;
            if (previews == null) return;
            foreach (var p in previews)
            {
                p.Show(false);
                if (Application.isPlaying) Destroy(p.root);
                else DestroyImmediate(p.root);
            }
            previews = null;
        }
    }
}

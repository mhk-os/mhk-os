using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Rendering;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Effects
{
    /// <summary>
    /// Melts the kart and driver into a pool on the road while a status effect lasts. Put it on the effect's attached
    /// effect prefab. Only renderers with the MHK/Lit shader melt.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [AddComponentMenu("MHK/Effects/Kart Melt")]
    public sealed class KartMelt : MonoBehaviour
    {
        [Tooltip("Share of the effect's duration after which the kart is fully melted. It stays melted for the rest.")]
        [SerializeField, Range(0.1f, 1f)] float meltCompletion = 0.85f;
        [Tooltip("How far the melted kart spreads sideways and lengthways. 1 doubles its width and length.")]
        [SerializeField, Range(0f, 2f)] float pooling = 0.9f;
        [Tooltip("Size of the model when fully melted. 1 keeps its normal size.")]
        [SerializeField, Range(0.1f, 1f)] float flattenedScale = 1f;
        [Tooltip("Height in metres of the melted kart above the road.")]
        [SerializeField, Min(0f)] float groundClearance = 0.02f;
        [Tooltip("Size of the boiling ripples, as a share of the height of kart and driver.")]
        [SerializeField, Range(0f, 0.1f)] float wobbleHeight = 0.025f;
        [Tooltip("Colour of the glow added while the kart melts.")]
        [SerializeField, ColorUsage(false, true)] Color warmth = new(0.24f, 0.055f, 0.008f, 1f);
        [Tooltip("Steam and bubbles shown while the kart melts. The prefab is stretched to the size of the kart, so build it one metre in size. Optional.")]
        [SerializeField] GameObject boilingVfxPrefab;
        [Tooltip("Colour of the wet sheen on the kart and driver. Alpha sets its strength.")]
        [SerializeField] Color waterOverlay = new(0.9f, 0.97f, 1f, 0.55f);

        struct MeltRenderer
        {
            public Renderer renderer;
            public Bounds originalBounds;
        }

        const float HiddenScale = 0.01f;

        readonly List<MeltRenderer> renderers = new();
        MaterialPropertyBlock block;
        Kart kart;
        Transform body;
        KartEffects.ActiveEffect effect;
        Bounds bodyBounds;
        Vector3 originalBodyPosition, originalBodyScale, appliedBodyPosition;
        Quaternion originalBodyRotation;
        float appliedScale = 1f;
        bool showing;
        GameObject boilingVfx;
        ParticleSystem boilingParticles;
        bool boilingStopped;

        void Awake() => block = new MaterialPropertyBlock();

        /// <summary>The effect gets its visual only after it is instantiated, so this cannot be done in Awake.</summary>
        void Start()
        {
            kart = GetComponentInParent<Kart>();
            if (kart == null || kart.Visual == null || kart.Effects == null) return;
            foreach (var active in kart.Effects.Active)
                if (active.Vfx == gameObject) { effect = active; break; }
            if (effect == null) return;
            body = kart.Visual.Body;
            if (body == null) return;
            originalBodyPosition = body.localPosition;
            originalBodyScale = body.localScale;
            originalBodyRotation = body.localRotation;
            appliedBodyPosition = originalBodyPosition;
            CacheRenderers();
            if (renderers.Count == 0) return;
            ExpandBounds();
            SpawnBoilingVfx();
            showing = true;
            kart.Effects.Ended += OnEnded;
            kart.Respawned += OnRespawned;
        }

        void SpawnBoilingVfx()
        {
            if (boilingVfxPrefab == null) return;
            var origin = body.TransformPoint(new Vector3(bodyBounds.center.x, bodyBounds.min.y, bodyBounds.center.z));
            boilingVfx = Instantiate(boilingVfxPrefab, origin, body.rotation, transform);
            boilingParticles = boilingVfx.GetComponent<ParticleSystem>();
            var size = Vector3.Scale(bodyBounds.size, body.lossyScale);
            var parentScale = transform.lossyScale;
            boilingVfx.transform.localScale = new Vector3(
                Mathf.Abs(size.x) / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
                Mathf.Abs(size.y) / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)),
                Mathf.Abs(size.z) / Mathf.Max(0.001f, Mathf.Abs(parentScale.z)));
        }

        void CacheRenderers()
        {
            var materials = new List<Material>();
            var bottom = float.PositiveInfinity;
            var baked = new Mesh();
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!BoundsUtil.ModelSpace(r, out var space) || r.transform.IsChildOf(transform)
                    || kart.Effects.IsEffectAttachment(r.transform) || r.GetComponentInParent<KartHeadlights>(true) != null) continue;
                materials.Clear();
                r.GetSharedMaterials(materials);
                var supported = false;
                foreach (var material in materials)
                    if (material != null && material.shader != null && material.shader.name == MHKLitIds.ShaderName)
                    { supported = true; break; }
                if (!supported) continue;
                var bounds = r.localBounds;
                var toBody = body.worldToLocalMatrix * space;
                for (var i = 0; i < 8; i++)
                {
                    var p = toBody.MultiplyPoint3x4(BoundsUtil.Corner(bounds, i));
                    if (renderers.Count == 0 && i == 0) bodyBounds = new Bounds(p, Vector3.zero);
                    else bodyBounds.Encapsulate(p);
                }
                if (r.enabled && r.gameObject.activeInHierarchy) bottom = Mathf.Min(bottom, PoseBottom(r, bounds, toBody, baked));
                renderers.Add(new MeltRenderer { renderer = r, originalBounds = bounds });
            }
            Destroy(baked);
            if (bottom < bodyBounds.max.y) bodyBounds.min = new Vector3(bodyBounds.min.x, bottom, bodyBounds.min.z);
        }

        float PoseBottom(Renderer r, Bounds bounds, Matrix4x4 toBody, Mesh baked)
        {
            if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                skin.BakeMesh(baked, true);
                var skinToBody = body.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                var bottom = float.PositiveInfinity;
                using (ListPool<Vector3>.Get(out var vertices))
                {
                    baked.GetVertices(vertices);
                    foreach (var v in vertices) bottom = Mathf.Min(bottom, skinToBody.MultiplyPoint3x4(v).y);
                }
                return bottom;
            }
            if (toBody.lossyScale.sqrMagnitude < HiddenScale * HiddenScale) return float.PositiveInfinity;
            var reach = Vector3.Scale(bounds.extents, new Vector3(toBody.m10, toBody.m11, toBody.m12)).magnitude;
            return toBody.MultiplyPoint3x4(bounds.center).y - reach;
        }

        void ExpandBounds()
        {
            var pooled = bodyBounds;
            pooled.size = Vector3.Scale(pooled.size, new Vector3(1f + pooling, 1f, 1f + pooling));
            pooled.Expand(bodyBounds.size.magnitude * 0.25f);
            foreach (var entry in renderers)
            {
                BoundsUtil.ModelSpace(entry.renderer, out var space);
                var toRenderer = space.inverse * body.localToWorldMatrix;
                var bounds = entry.originalBounds;
                for (var i = 0; i < 8; i++) bounds.Encapsulate(toRenderer.MultiplyPoint3x4(BoundsUtil.Corner(pooled, i)));
                entry.renderer.localBounds = bounds;
            }
        }

        void LateUpdate()
        {
            if (!showing) return;
            if (kart == null || !kart.isActiveAndEnabled || body == null) { ResetMelt(); return; }
            var progress = effect.Progress;
            var stopBoiling = progress >= meltCompletion;
            if (boilingStopped != stopBoiling)
            {
                if (boilingParticles != null)
                {
                    if (stopBoiling) boilingParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    else boilingParticles.Play(true);
                }
                boilingStopped = stopBoiling;
            }
            var strength = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / meltCompletion));
            var scale = Mathf.Lerp(1f, flattenedScale, strength);
            ApplyPose(scale, strength);
            var origin = body.TransformPoint(new Vector3(bodyBounds.center.x, bodyBounds.min.y, bodyBounds.center.z));
            if (boilingVfx != null) boilingVfx.transform.position = origin;
            var height = body.TransformVector(Vector3.up * bodyBounds.size.y).magnitude;
            var up = body.up;
            var right = body.right;
            var forward = body.forward;
            var meltOrigin = new Vector4(origin.x, origin.y, origin.z, strength);
            var meltUp = new Vector4(up.x, up.y, up.z, Mathf.Max(height, 0.001f));
            var meltRight = new Vector4(right.x, right.y, right.z, pooling);
            var meltForward = new Vector4(forward.x, forward.y, forward.z, height * wobbleHeight);
            var meltHeat = new Vector4(warmth.r, warmth.g, warmth.b, effect.Elapsed);
            var meltWater = new Vector4(waterOverlay.r, waterOverlay.g, waterOverlay.b, waterOverlay.a);
            foreach (var entry in renderers)
            {
                var r = entry.renderer;
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetVector(MHKLitIds.MeltOrigin, meltOrigin);
                block.SetVector(MHKLitIds.MeltUp, meltUp);
                block.SetVector(MHKLitIds.MeltRight, meltRight);
                block.SetVector(MHKLitIds.MeltForward, meltForward);
                block.SetVector(MHKLitIds.MeltHeat, meltHeat);
                block.SetVector(MHKLitIds.MeltWater, meltWater);
                r.SetPropertyBlock(block);
            }
        }

        void ApplyPose(float scale, float strength)
        {
            if (scale != appliedScale)
            {
                body.localScale = originalBodyScale * scale;
                appliedScale = scale;
            }
            if (originalBodyRotation != Quaternion.identity)
                body.localRotation = Quaternion.Slerp(originalBodyRotation, Quaternion.identity, strength);
            var anchor = new Vector3(bodyBounds.center.x, bodyBounds.min.y, bodyBounds.center.z);
            var position = originalBodyPosition
                + originalBodyRotation * Vector3.Scale(anchor, originalBodyScale)
                - body.localRotation * Vector3.Scale(anchor, originalBodyScale * scale);
            var origin = body.parent.TransformPoint(position) + body.TransformVector(anchor);
            position += body.parent.InverseTransformVector(GroundShift(origin, strength));
            if (position.Equals(appliedBodyPosition)) return;
            body.localPosition = position;
            appliedBodyPosition = position;
        }

        Vector3 GroundShift(Vector3 origin, float strength)
        {
            var physics = kart.Physics;
            if (strength <= 0f || physics == null) return Vector3.zero;
            var normal = Vector3.zero;
            for (var i = 0; i < 4; i++)
                if (physics.WheelOnGround(i)) normal += physics.WheelContactNormal(i);
            var airborne = normal.sqrMagnitude < 0.001f;
            normal = airborne ? kart.transform.up : normal.normalized;
            if (Vector3.Dot(normal, body.up) <= 0f) return Vector3.zero;
            var roadHeight = airborne
                ? Vector3.Dot(kart.transform.position - origin, normal) - physics.RestHeight
                : float.NegativeInfinity;
            for (var i = 0; i < 4; i++)
                if (physics.WheelOnGround(i))
                    roadHeight = Mathf.Max(roadHeight, Vector3.Dot(physics.WheelContactPoint(i) - origin, normal));
            var height = body.TransformVector(Vector3.up * bodyBounds.size.y).magnitude;
            var spread = 1f + strength * pooling;
            var sway = height * wobbleHeight * strength * (1f - 0.6f * strength);
            var halfWidth = body.TransformVector(Vector3.right * bodyBounds.extents.x).magnitude * spread + sway;
            var halfLength = body.TransformVector(Vector3.forward * bodyBounds.extents.z).magnitude * spread;
            var edgeDepth = Mathf.Abs(Vector3.Dot(normal, body.right)) * halfWidth
                + Mathf.Abs(Vector3.Dot(normal, body.forward)) * halfLength;
            return normal * ((roadHeight + edgeDepth + groundClearance) * strength);
        }

        void OnEnded(StatusEffectDefinition definition)
        {
            if (effect != null && effect.Definition == definition) ResetMelt();
        }

        void OnRespawned(Kart _) => ResetMelt();
        void OnDisable() => ResetMelt();
        void OnDestroy() => ResetMelt();

        void ResetMelt()
        {
            if (!showing) return;
            showing = false;
            if (body != null)
            {
                body.SetLocalPositionAndRotation(originalBodyPosition, originalBodyRotation);
                body.localScale = originalBodyScale;
            }
            if (boilingVfx != null) Destroy(boilingVfx);
            boilingVfx = null;
            boilingParticles = null;
            boilingStopped = false;
            if (kart != null)
            {
                kart.Effects.Ended -= OnEnded;
                kart.Respawned -= OnRespawned;
            }
            foreach (var entry in renderers)
            {
                var r = entry.renderer;
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetVector(MHKLitIds.MeltOrigin, Vector4.zero);
                block.SetVector(MHKLitIds.MeltUp, Vector4.zero);
                block.SetVector(MHKLitIds.MeltRight, Vector4.zero);
                block.SetVector(MHKLitIds.MeltForward, Vector4.zero);
                block.SetVector(MHKLitIds.MeltHeat, Vector4.zero);
                block.SetVector(MHKLitIds.MeltWater, Vector4.zero);
                r.SetPropertyBlock(block);
                r.localBounds = entry.originalBounds;
            }
        }
    }
}

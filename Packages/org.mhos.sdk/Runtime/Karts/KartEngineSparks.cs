using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Karts
{
    /// <summary>Electric sparks on the engine of the fastest engine classes.</summary>
    public class KartEngineSparks : MonoBehaviour
    {
        const float SlowMinInterval = 0.35f, SlowMaxInterval = 0.6f, FastMinInterval = 0.2f, FastMaxInterval = 0.35f;
        const int MinBurst = 5, MaxBurst = 10, MinTierBurst = 3;
        const float MediumTierShare = 0.7f, LowTierShare = 0.45f;
        const float MinEcho = 0.04f, MaxEcho = 0.09f;
        const int MaxParticles = 40;
        const float MinLife = 0.08f, MaxLife = 0.18f;
        const float MinSize = 0.1f, MaxSize = 0.17f, EndSize = 0.5f;
        const float MinSpeed = 1.5f, MaxSpeed = 4f;
        const float HalfAlpha = 0.8f;
        const float ShellScale = 1.1f, Scatter = 0.7f;
        const float StretchLength = 2.2f, StretchVelocity = 0.06f;
        const int MaxArcs = 2, ArcPoints = 7;
        const float MinArcLife = 0.1f, MaxArcLife = 0.18f, OutChance = 0.4f, MinOutReach = 0.3f, MaxOutReach = 0.6f;
        const float Jitter = 0.08f, BodyWidth = 0.07f, CoreWidth = 0.025f;
        const float SparkDistance = 45f, LowSparkDistance = 20f;
        const float MinOpacity = 0.05f;
        static readonly Color BlueSpark = new(0.55f, 0.75f, 1f, 1f), WhiteSpark = new(0.92f, 0.96f, 1f, 1f);
        static readonly Color ArcBody = new(0.25f, 0.5f, 1f, 1f), ArcCore = new(0.85f, 0.95f, 1f, 1f);

        KartEngine engine;
        IKartView view;
        ParticleSystem system;
        Bounds bounds;
        float size, nextCrackle, echoAt;
        int echoCount;
        readonly LineRenderer[] arcBodies = new LineRenderer[MaxArcs], arcCores = new LineRenderer[MaxArcs];
        readonly Vector3[] arcFrom = new Vector3[MaxArcs], arcTo = new Vector3[MaxArcs];
        readonly float[] arcUntil = new float[MaxArcs], arcLife = new float[MaxArcs];
        readonly Vector3[] arcPoints = new Vector3[ArcPoints];
        Material arcMaterial;

        /// <summary>The view is null on the menu turntable, where the sparks always show.</summary>
        public void Setup(KartEngine engine, IKartView view)
        {
            this.engine = engine;
            this.view = view;
            var config = GameRoot.Instance != null ? GameRoot.Instance.Config : null;
            var material = config != null ? config.engineSparkMaterial : null;
            if (material == null || !TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
            {
                Destroy(this);
                return;
            }
            bounds = filter.sharedMesh.bounds;
            size = bounds.size.magnitude;
            system = CreateSystem(material);
            arcMaterial = config.engineArcMaterial != null ? config.engineArcMaterial : material;
            nextCrackle = Time.time + Random.Range(0f, SlowMaxInterval);
        }

        void LateUpdate()
        {
            if (system == null) return;
            if (engine == null)
            {
                Destroy(this);
                return;
            }
            var now = Time.time;
            UpdateArcs(now);
            if (echoCount > 0 && now >= echoAt)
            {
                Burst(echoCount);
                echoCount = 0;
            }
            if (now < nextCrackle) return;
            var revs = Mathf.Clamp01(engine.Revs);
            nextCrackle = now + Random.Range(Mathf.Lerp(SlowMinInterval, FastMinInterval, revs), Mathf.Lerp(SlowMaxInterval, FastMaxInterval, revs));
            if (!Seen()) return;
            var count = Mathf.Max(MinTierBurst, Mathf.RoundToInt(Random.Range(MinBurst, MaxBurst + 1) * TierShare));
            Burst(count);
            var arcs = GraphicsQuality.Tier == GraphicsPreset.Low ? 0 : Random.Range(1, MaxArcs + 1);
            for (var i = 0; i < arcs; i++) StartArc(now);
            echoCount = count / 2;
            echoAt = now + Random.Range(MinEcho, MaxEcho);
        }

        Vector3 ShellPoint(out Vector3 dir)
        {
            dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y);
            return bounds.center + Vector3.Scale(bounds.extents * ShellScale, dir);
        }

        void StartArc(float now)
        {
            var slot = -1;
            for (var i = 0; i < MaxArcs; i++)
                if (arcUntil[i] <= now)
                {
                    slot = i;
                    break;
                }
            if (slot < 0) return;
            if (arcBodies[slot] == null)
            {
                arcBodies[slot] = CreateArc("EngineArc", arcMaterial, 0);
                arcCores[slot] = CreateArc("EngineArcCore", arcMaterial, 1);
            }
            arcFrom[slot] = ShellPoint(out var dir);
            arcTo[slot] = Random.value < OutChance
                ? arcFrom[slot] + (dir + Random.insideUnitSphere * Scatter).normalized * (Random.Range(MinOutReach, MaxOutReach) * size)
                : ShellPoint(out _);
            arcLife[slot] = Random.Range(MinArcLife, MaxArcLife);
            arcUntil[slot] = now + arcLife[slot];
            arcBodies[slot].enabled = arcCores[slot].enabled = true;
        }

        void UpdateArcs(float now)
        {
            var opacity = view != null ? Mathf.Clamp01(view.Opacity) : 1f;
            for (var i = 0; i < MaxArcs; i++)
            {
                if (arcBodies[i] == null || !arcBodies[i].enabled) continue;
                if (now >= arcUntil[i])
                {
                    arcBodies[i].enabled = arcCores[i].enabled = false;
                    continue;
                }
                var from = arcFrom[i];
                var to = arcTo[i];
                var along = to - from;
                var side = Vector3.Cross(along, Vector3.up);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                side.Normalize();
                var up = Vector3.Cross(side, along).normalized;
                for (var p = 0; p < ArcPoints; p++)
                {
                    var t = p / (float)(ArcPoints - 1);
                    var bend = p == 0 || p == ArcPoints - 1 ? Vector2.zero : Random.insideUnitCircle * (Jitter * size);
                    arcPoints[p] = from + along * t + side * bend.x + up * (bend.y + Mathf.Sin(t * Mathf.PI) * Jitter * size);
                }
                var alpha = opacity * Mathf.Clamp01((arcUntil[i] - now) / arcLife[i] * 3f) * Random.Range(0.75f, 1f);
                SetArc(arcBodies[i], ArcBody, alpha);
                SetArc(arcCores[i], ArcCore, alpha);
            }
        }

        void SetArc(LineRenderer line, Color color, float alpha)
        {
            line.SetPositions(arcPoints);
            color.a = alpha;
            line.startColor = line.endColor = color;
        }

        LineRenderer CreateArc(string name, Material material, int order)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = ArcPoints;
            line.sharedMaterial = material;
            var scale = transform.lossyScale;
            var width = size * (Mathf.Abs(scale.x) + Mathf.Abs(scale.y) + Mathf.Abs(scale.z)) / 3f * (order == 0 ? BodyWidth : CoreWidth);
            line.widthMultiplier = width;
            line.numCapVertices = 2;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sortingOrder = order;
            line.enabled = false;
            return line;
        }

        static float TierShare => GraphicsQuality.Tier switch
        {
            GraphicsPreset.High => 1f,
            GraphicsPreset.Medium => MediumTierShare,
            _ => LowTierShare,
        };

        bool Seen()
        {
            if (view == null) return true;
            if (view.Hidden || view.Opacity < MinOpacity) return false;
            var cam = Camera.main;
            if (cam == null) return true;
            var reach = GraphicsQuality.Tier == GraphicsPreset.Low ? LowSparkDistance : SparkDistance;
            return (cam.transform.position - transform.position).sqrMagnitude <= reach * reach;
        }

        void Burst(int count)
        {
            var opacity = view != null ? Mathf.Clamp01(view.Opacity) : 1f;
            for (var i = 0; i < count; i++)
            {
                var dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y);
                var color = Color.Lerp(BlueSpark, WhiteSpark, Random.value);
                color.a *= opacity;
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = bounds.center + Vector3.Scale(bounds.extents * ShellScale, dir),
                    velocity = (dir + Random.insideUnitSphere * Scatter).normalized * (Random.Range(MinSpeed, MaxSpeed) * size),
                    startSize = Random.Range(MinSize, MaxSize) * size,
                    startLifetime = Random.Range(MinLife, MaxLife),
                    startColor = color,
                }, 1);
            }
        }

        ParticleSystem CreateSystem(Material material)
        {
            var go = new GameObject("EngineSparks") { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = MaxParticles;
            main.startLifetime = MaxLife;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, EndSize));
            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(HalfAlpha, 0.5f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = StretchLength;
            r.velocityScale = StretchVelocity;
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.None;
            ps.Play();
            return ps;
        }

        void OnDestroy()
        {
            if (system != null) Destroy(system.gameObject);
            for (var i = 0; i < MaxArcs; i++)
            {
                if (arcBodies[i] != null) Destroy(arcBodies[i].gameObject);
                if (arcCores[i] != null) Destroy(arcCores[i].gameObject);
            }
        }
    }
}

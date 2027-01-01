using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace MHK.Effects
{
    /// <summary>Blurs the edges of the screen and draws speed streaks on the race camera.</summary>
    [RequireComponent(typeof(Camera))]
    public class SpeedLines : MonoBehaviour
    {
        [Tooltip("The Hidden/MHK/SpeedLines shader. It has to be set here so that builds include it.")]
        [SerializeField] Shader shader;

        [Header("Edge mask")]
        [Tooltip("Distance from the screen centre where the effect starts. 1 is the left or right edge.")]
        [SerializeField, Range(0f, 1.5f)] float innerRadius = 0.55f;
        [Tooltip("Distance from the screen centre where the effect reaches full strength. Above 1 only the corners get all of it.")]
        [SerializeField, Range(0f, 2f)] float outerRadius = 1.15f;
        [Tooltip("Strength at the top and bottom edges. 1 matches the sides and 0 leaves only the sides.")]
        [SerializeField, Range(0f, 1f)] float verticalWeight = 0.55f;

        [Header("Edge blur")]
        [Tooltip("Length of the blur, as a share of a pixel's distance from the screen centre.")]
        [SerializeField, Range(0f, 0.5f)] float blurLength = 0.07f;
        [Tooltip("Blur samples on the High graphics preset. More samples look smoother and cost more.")]
        [SerializeField, Range(1, 16)] int blurSamples = 8;
        [Tooltip("Blur samples on the Medium graphics preset.")]
        [SerializeField, Range(1, 16)] int blurSamplesMedium = 4;

        [Header("Streaks")]
        [Tooltip("Number of streak lanes around the screen centre. Use a whole number.")]
        [SerializeField, Min(4)] int streakLanes = 90;
        [Tooltip("Share of the streaks drawn in each lane at normal strength. Boosts add more.")]
        [SerializeField, Range(0f, 1f)] float streakDensity = 0.3f;
        [Tooltip("Half the width of a streak, as a share of its lane.")]
        [SerializeField, Range(0f, 0.5f)] float streakWidth = 0.12f;
        [Tooltip("Length of a streak, as a share of the distance to the next one.")]
        [SerializeField, Range(0.05f, 1f)] float streakLength = 0.5f;
        [Tooltip("Streaks along one lane per screen height.")]
        [SerializeField, Min(0.1f)] float streakFrequency = 1.5f;
        [Tooltip("How many streaks pass per second at the kart's top speed.")]
        [SerializeField, Min(0f)] float streakSpeed = 5f;
        [Tooltip("Colour of the streaks. Alpha sets their opacity at full strength.")]
        [SerializeField] Color streakColor = new(1f, 1f, 1f, 0.45f);

        static readonly int IntensityId = Shader.PropertyToID("_SpeedIntensity");
        static readonly int MaskId = Shader.PropertyToID("_SpeedMask");
        static readonly int BlurId = Shader.PropertyToID("_SpeedBlur");
        static readonly int StreaksId = Shader.PropertyToID("_SpeedStreaks");
        static readonly int StreakMotionId = Shader.PropertyToID("_SpeedStreakMotion");
        static readonly int StreakColorId = Shader.PropertyToID("_SpeedStreakColor");

        const float PhasePeriod = 256f;
        const float MinIntensity = 0.001f;

        Camera cam;
        UniversalAdditionalCameraData cameraData;
        Material material;
        Pass pass;
        float intensity;
        float phase;

        void Awake()
        {
            cam = GetComponent<Camera>();
            cameraData = cam.GetUniversalAdditionalCameraData();
        }

        void OnEnable()
        {
            if (shader == null || !shader.isSupported) return;
            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new Pass(material);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }

        /// <summary>
        /// Call it every frame. Strength 1 is the full effect and boosts can go above it. Speed is a share of the top
        /// speed.
        /// </summary>
        public void Set(float strength, float speed, float dt)
        {
            intensity = Mathf.Max(0f, strength);
            phase = Mathf.Repeat(phase + streakSpeed * Mathf.Max(0f, speed) * dt, PhasePeriod);
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering != cam || intensity <= MinIntensity || cameraData == null) return;
            var level = GraphicsQuality.SpeedEffect;
            if (level == SpeedEffectLevel.Off) return;
            UploadParameters(level);
            cameraData.scriptableRenderer.EnqueuePass(pass);
        }

        void UploadParameters(SpeedEffectLevel level)
        {
            material.SetFloat(IntensityId, intensity);
            material.SetVector(MaskId, new Vector4(innerRadius, Mathf.Max(innerRadius + 0.01f, outerRadius), verticalWeight, cam.aspect));
            material.SetVector(BlurId, new Vector4(blurLength, level == SpeedEffectLevel.High ? blurSamples : blurSamplesMedium, 0f, 0f));
            material.SetVector(StreaksId, new Vector4(streakLanes, streakDensity, streakWidth, streakLength));
            material.SetVector(StreakMotionId, new Vector4(streakFrequency, phase, PhasePeriod, 0f));
            material.SetColor(StreakColorId, streakColor);
        }

        sealed class Pass : ScriptableRenderPass
        {
            readonly Material material;

            public Pass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var source = resources.cameraColor;
                var desc = renderGraph.GetTextureDesc(source);
                desc.name = "_SpeedLinesColor";
                desc.clearBuffer = false;
                var destination = renderGraph.CreateTexture(desc);
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, destination, material, 0), "Speed Lines");
                resources.cameraColor = destination;
            }
        }
    }
}

using System.Collections.Generic;
using System.Threading;
using MHK.Core;
using MHK.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MHK.UI
{
    /// <summary>
    /// The 3D stage of the main menu with its background, the background race and the turntable for the driver and kart.
    /// </summary>
    public class MenuStage : MonoBehaviour
    {
        [SerializeField, Tooltip("Menu camera. Draws the driver on the kart over the neutral background or the race.")]
        Camera targetCamera;
        [SerializeField, Tooltip("Background colour while no race or picture shows.")]
        Color neutralColor = new(0.118f, 0.329f, 0.478f);
        [SerializeField, Tooltip("Background colour when no loaded mod can show a race. The menu light is off then.")]
        Color emptyColor = new(0.1f, 0.28f, 0.434f);
        [SerializeField, Tooltip("Unlit transparent material of the quad that fades the background. Its colour and texture are set while playing.")]
        Material fadeMaterial;
        [SerializeField, Tooltip("Distance in metres from the menu camera to the fade quad. Must be behind the turntable and within the far clip plane.")]
        float fadeDistance = 60f;
        [SerializeField, Tooltip("Light of the driver and kart in the menu. It lights only the menu layer and is off on the empty background.")]
        Light menuLight;
        [SerializeField, Tooltip("Ambient light of the driver and kart in the menu.")]
        Color showcaseAmbient = new(0.86f, 0.74f, 0.66f);
        [SerializeField, Tooltip("How strongly the neutral colour covers the race while the driver and kart show, so they stand out.")]
        [Range(0f, 1f)] float showcaseVeil = 0.24f;
        [Tooltip("Object that spins around its up axis. Holds the top of the podium with the driver on the kart.")]
        public Transform turntable;
        [Tooltip("Spin of the turntable in degrees per second.")]
        public float spinDegreesPerSecond = 14f;
        [SerializeField, Tooltip("Degrees the turntable turns per point of a drag.")]
        float dragDegreesPerPoint = 0.45f;
        [SerializeField, Tooltip("How quickly a released turntable returns to its normal spin. Higher values are faster.")]
        float throwEase = 2.5f;
        [SerializeField, Tooltip("Fastest speed of a released turntable in degrees per second.")]
        float maxThrowSpeed = 720f;
        [SerializeField, Tooltip("Front bottom edge of the podium relative to the turntable in metres. The page places this point at the bottom centre of the turntable's area.")]
        Vector3 turntableBase = new(0f, -0.55f, -1.15f);
        [SerializeField, Tooltip("Width and height in metres that the podium with driver and kart needs. In a smaller area the turntable moves away from the camera.")]
        Vector2 turntableExtent = new(3.2f, 2.4f);

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        const float VeilRate = 2f;

        UniversalAdditionalCameraData menuData;
        Camera raceCamera;
        Transform quad;
        Renderer quadRenderer;
        MaterialPropertyBlock block;
        Texture picture;
        float shown, goal, fadeSpeed, veil;
        float fitAspect = -1f, fitFov = -1f;
        Vector3 turntableHome;
        float homeDepth;
        Rect? frame;
        readonly Vector4[] showcaseCube = new Vector4[6];
        readonly List<Vector4> sceneCube = new(6);
        Vector4 sceneBakedIndirect;
        float sceneProbeAmbient;
        bool sceneFog, showcaseLit;
        bool Fading => !Mathf.Approximately(shown, goal);
        bool dragging;
        float dragged, turnSpeed;

        void Awake()
        {
            menuData = targetCamera.GetUniversalAdditionalCameraData();
            targetCamera.clearFlags = CameraClearFlags.SolidColor;
            targetCamera.backgroundColor = neutralColor;
            targetCamera.cullingMask = GameLayers.MenuMask;
            if (menuLight != null) menuLight.cullingMask = GameLayers.MenuMask;
            var ambient = (Vector4)showcaseAmbient.linear;
            for (var i = 0; i < showcaseCube.Length; i++) showcaseCube[i] = ambient;
            block = new MaterialPropertyBlock();
            CreateQuad();
            if (turntable != null)
            {
                turntableHome = turntable.position;
                homeDepth = Vector3.Dot(turntableHome - targetCamera.transform.position, targetCamera.transform.forward);
            }
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeRender;
            RenderPipelineManager.endCameraRendering += AfterRender;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeRender;
            RenderPipelineManager.endCameraRendering -= AfterRender;
            RestoreSceneLighting();
        }

        void OnDestroy()
        {
            Unstack();
            if (quad != null) Destroy(quad.gameObject);
        }

        /// <summary>
        /// Loads the race behind the neutral background so it can warm up unseen until <see cref="ShowRace"/>. Its lights
        /// stop lighting the menu layer.
        /// </summary>
        public void CoverRace(Camera race)
        {
            ShowNeutral();
            Unstack();
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (light != menuLight) light.cullingMask &= ~GameLayers.MenuMask;
            raceCamera = race;
            var stack = race.GetUniversalAdditionalCameraData().cameraStack;
            if (!stack.Contains(targetCamera)) stack.Add(targetCamera);
            menuData.renderType = CameraRenderType.Overlay;
            picture = null;
            shown = 0f;
            FadeTo(0f, 0f);
        }

        /// <summary>Fades from the neutral background to the race.</summary>
        public void ShowRace(Camera race, float seconds)
        {
            if (raceCamera != race) CoverRace(race);
            FadeTo(1f, seconds);
        }

        /// <summary>Fades from the neutral background to a picture of the race.</summary>
        public void ShowPicture(Texture still, float seconds)
        {
            ShowNeutral();
            Unstack();
            picture = still;
            shown = 0f;
            FadeTo(1f, seconds);
        }

        /// <summary>Shows a dark background without the menu light. Used when no content can show a race.</summary>
        public void ShowEmpty()
        {
            targetCamera.backgroundColor = emptyColor;
            if (menuLight != null) menuLight.enabled = false;
        }

        void ShowNeutral()
        {
            targetCamera.backgroundColor = neutralColor;
            if (menuLight != null) menuLight.enabled = true;
        }

        /// <summary>
        /// Fits the turntable into an area given in viewport units with y pointing up. Null puts it back to its place in the
        /// scene.
        /// </summary>
        public void FrameTurntable(Rect? viewportArea) => frame = viewportArea;

        /// <summary>
        /// Pass true to start a drag and false to end it. The turntable keeps the speed of the drag and slows down to its
        /// normal spin.
        /// </summary>
        public void DragTurntable(bool held)
        {
            dragging = held;
            dragged = 0f;
        }

        /// <summary>Positive <paramref name="points"/> mean a drag to the right.</summary>
        public void DragTurntableBy(float points)
        {
            if (dragging) dragged -= points * dragDegreesPerPoint;
        }

        /// <summary>Fades back to the neutral background and then takes the menu camera off the race camera.</summary>
        public async Awaitable HideAsync(float seconds, CancellationToken ct)
        {
            FadeTo(0f, seconds);
            while (Fading) await Awaitable.NextFrameAsync(ct);
            Unstack();
            picture = null;
        }

        void FadeTo(float value, float seconds)
        {
            goal = value;
            fadeSpeed = seconds > 0f ? 1f / seconds : float.PositiveInfinity;
        }

        void Unstack()
        {
            if (raceCamera != null) raceCamera.GetUniversalAdditionalCameraData().cameraStack.Remove(targetCamera);
            raceCamera = null;
            if (menuData != null) menuData.renderType = CameraRenderType.Base;
        }

        void CreateQuad()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Fade";
            go.layer = GameLayers.Menu;
            Destroy(go.GetComponent<Collider>());
            quadRenderer = go.GetComponent<MeshRenderer>();
            quadRenderer.sharedMaterial = fadeMaterial;
            quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
            quad = go.transform;
            quad.SetParent(targetCamera.transform, false);
            quad.localPosition = new Vector3(0f, 0f, fadeDistance);
        }

        void LateUpdate()
        {
            var dt = Time.unscaledDeltaTime;
            shown = Mathf.MoveTowards(shown, goal, fadeSpeed * dt);
            Turn(dt);
            var racing = raceCamera != null;
            var showcase = turntable != null && turntable.gameObject.activeInHierarchy;
            veil = Mathf.MoveTowards(veil, showcase ? showcaseVeil : 0f, VeilRate * dt);
            var alpha = racing ? Mathf.Max(1f - shown, veil) : picture != null ? shown : 0f;
            quadRenderer.enabled = alpha > 0f && fadeMaterial != null;
            block.SetColor(BaseColorId, racing ? WithAlpha(neutralColor, alpha) : new Color(1f, 1f, 1f, alpha));
            block.SetTexture(BaseMapId, !racing && picture != null ? picture : Texture2D.whiteTexture);
            quadRenderer.SetPropertyBlock(block);
            targetCamera.enabled = !racing || showcase || quadRenderer.enabled;
        }

        static Color WithAlpha(Color c, float a) => new(c.r, c.g, c.b, a);

        void Turn(float dt)
        {
            if (turntable == null || dt <= 0f) return;
            if (dragging)
            {
                turntable.Rotate(0f, dragged, 0f, Space.Self);
                turnSpeed = Mathf.Clamp(Mathf.Lerp(turnSpeed, dragged / dt, 0.5f), -maxThrowSpeed, maxThrowSpeed);
                dragged = 0f;
                return;
            }
            turnSpeed = Mathf.Lerp(turnSpeed, spinDegreesPerSecond, 1f - Mathf.Exp(-throwEase * dt));
            turntable.Rotate(0f, turnSpeed * dt, 0f, Space.Self);
        }

        void BeforeRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam != targetCamera || quad == null) return;
            UseShowcaseLighting();
            if (turntable != null) turntable.position = frame.HasValue ? FramedPosition(frame.Value) : turntableHome;
            if (Mathf.Approximately(fitAspect, cam.aspect) && Mathf.Approximately(fitFov, cam.fieldOfView)) return;
            fitAspect = cam.aspect;
            fitFov = cam.fieldOfView;
            var viewH = 2f * fadeDistance * Mathf.Tan(fitFov * 0.5f * Mathf.Deg2Rad);
            quad.localScale = new Vector3(viewH * fitAspect, viewH, 1f);
        }

        void AfterRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam == targetCamera) RestoreSceneLighting();
        }

        /// <summary>Changes the ambient light only for what the menu camera draws. The race keeps its own.</summary>
        void UseShowcaseLighting()
        {
            sceneBakedIndirect = Shader.GetGlobalVector(MHKLitIds.BakedIndirect);
            sceneProbeAmbient = Shader.GetGlobalFloat(MHKLitIds.ProbeAmbient);
            Shader.GetGlobalVectorArray(MHKLitIds.AmbientCube, sceneCube);
            sceneFog = RenderSettings.fog;
            Shader.SetGlobalVector(MHKLitIds.BakedIndirect, Vector4.zero);
            Shader.SetGlobalFloat(MHKLitIds.ProbeAmbient, 1f);
            Shader.SetGlobalVectorArray(MHKLitIds.AmbientCube, showcaseCube);
            RenderSettings.fog = false;
            showcaseLit = true;
        }

        void RestoreSceneLighting()
        {
            if (!showcaseLit) return;
            showcaseLit = false;
            Shader.SetGlobalVector(MHKLitIds.BakedIndirect, sceneBakedIndirect);
            Shader.SetGlobalFloat(MHKLitIds.ProbeAmbient, sceneProbeAmbient);
            if (sceneCube.Count > 0) Shader.SetGlobalVectorArray(MHKLitIds.AmbientCube, sceneCube);
            RenderSettings.fog = sceneFog;
        }

        Vector3 FramedPosition(Rect area)
        {
            var cam = targetCamera.transform;
            var viewHeight = 2f * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var fitWidth = turntableExtent.x / (area.width * viewHeight * targetCamera.aspect);
            var fitHeight = turntableExtent.y / (area.height * viewHeight);
            var depth = Mathf.Max(homeDepth, Mathf.Max(fitWidth, fitHeight));
            var offset = Quaternion.Euler(0f, cam.eulerAngles.y, 0f) * turntableBase;
            var edgeDepth = depth + Vector3.Dot(offset, cam.forward);
            var pivot = targetCamera.ViewportToWorldPoint(new Vector3(area.center.x, area.yMin, edgeDepth)) - offset;
            var pivotHeight = targetCamera.WorldToViewportPoint(pivot).y;
            return targetCamera.ViewportToWorldPoint(new Vector3(area.center.x, pivotHeight, depth));
        }
    }
}

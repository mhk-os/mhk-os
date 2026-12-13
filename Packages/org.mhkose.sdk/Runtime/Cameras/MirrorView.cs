using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace MHK.Cameras
{
    // Flip each driving viewport once, after portals, sky and effects but before the HUD.
    sealed class MirrorView : ScriptableRenderPass
    {
        readonly Camera primary;
        readonly UniversalAdditionalCameraData primaryData;

        public MirrorView(Camera camera)
        {
            primary = camera;
            primaryData = camera.GetUniversalAdditionalCameraData();
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        public void Release() => RenderPipelineManager.beginCameraRendering -= Enqueue;

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != primary && !camera.TryGetComponent<ChaseCamera>(out _)) return;
            var data = camera == primary ? primaryData : camera.GetUniversalAdditionalCameraData();
            if (data.renderType == CameraRenderType.Base) data.scriptableRenderer.EnqueuePass(this);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var source = resources.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "_MirroredView";
            desc.clearBuffer = false;
            desc.msaaSamples = MSAASamples.None;
            desc.bindTextureMS = false;
            desc.depthBufferBits = DepthBits.None;
            var mirrored = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(source, mirrored, new Vector2(-1f, 1f), Vector2.right,
                filterMode: RenderGraphUtils.BlitFilterMode.ClampNearest, passName: "Mirror race view");

            // Overlay cameras in a stack continue from the base camera's persistent colour attachment.
            if (frameData.Get<UniversalCameraData>().resolveFinalTarget) resources.cameraColor = mirrored;
            else renderGraph.AddBlitPass(mirrored, source, Vector2.one, Vector2.zero, passName: "Mirror camera stack");
        }
    }
}

using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Lighting
{
    /// <summary>
    /// Gives the MHK/Lit shader the scene's ambient light as six colours, one per direction. It also updates the light probes
    /// when a track scene is loaded on top.
    /// </summary>
    public static partial class AmbientCube
    {
        static readonly Vector3[] Directions = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Color[] colors = new Color[6];
        static readonly Vector4[] cube = new Vector4[6];
        [AutoStaticsCleanup] static int uploadedProbeCount = -1;
        [AutoStaticsCleanup] static SphericalHarmonicsL2 uploadedAmbient;
        [AutoStaticsCleanup] static bool ambientUploaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void SubscribeProbeEvents()
        {
            LightProbes.needsRetetrahedralization -= Retetrahedralize;
            LightProbes.needsRetetrahedralization += Retetrahedralize;
        }

        static void Retetrahedralize() => LightProbes.TetrahedralizeAsync();

        /// <summary>
        /// Called every frame, and does nothing when the light hasn't changed. URP gives lightmapped renderers no ambient light,
        /// so the shader needs these values.
        /// </summary>
        public static void Update()
        {
            UploadProbeFlag();
            var sh = RenderSettings.ambientProbe;
            if (ambientUploaded && sh == uploadedAmbient) return;
            sh.Evaluate(Directions, colors);
            for (var i = 0; i < cube.Length; i++) cube[i] = colors[i];
            Shader.SetGlobalVectorArray(MHKLitIds.AmbientCube, cube);
            uploadedAmbient = sh;
            ambientUploaded = true;
        }

        static void UploadProbeFlag()
        {
            var probes = LightmapSettings.lightProbes;
            var probeCount = probes != null ? probes.count : 0;
            if (probeCount == uploadedProbeCount) return;
            Shader.SetGlobalFloat(MHKLitIds.ProbeAmbient, probeCount > 0 ? 1f : 0f);
            uploadedProbeCount = probeCount;
        }
    }
}

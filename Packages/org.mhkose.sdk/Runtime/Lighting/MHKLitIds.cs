using UnityEngine;

namespace MHK.Rendering
{
    /// <summary>Names and property ids of the MHK/Lit shader.</summary>
    public static class MHKLitIds
    {
        public const string ShaderName = "MHK/Lit";

        public const string GlowKeyword = "_GLOW";
        public const string FlipbookKeyword = "_FLIPBOOK";
        public const string VertexTintKeyword = "_VERTEX_TINT";
        public const string AlphaTestKeyword = "_ALPHATEST_ON";

        public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int Tint = Shader.PropertyToID("_Tint");
        public static readonly int MeltOrigin = Shader.PropertyToID("_MeltOrigin");
        public static readonly int MeltUp = Shader.PropertyToID("_MeltUp");
        public static readonly int MeltRight = Shader.PropertyToID("_MeltRight");
        public static readonly int MeltForward = Shader.PropertyToID("_MeltForward");
        public static readonly int MeltHeat = Shader.PropertyToID("_MeltHeat");
        public static readonly int MeltWater = Shader.PropertyToID("_MeltWater");
        public static readonly int Glitch = Shader.PropertyToID("_Glitch");
        public static readonly int GlitchOrigin = Shader.PropertyToID("_GlitchOrigin");
        public static readonly int Emission = Shader.PropertyToID("_Emission");
        public static readonly int GlowOn = Shader.PropertyToID("_GlowOn");
        public static readonly int GlowMap = Shader.PropertyToID("_GlowMap");
        public static readonly int GlowColor = Shader.PropertyToID("_GlowColor");
        public static readonly int GlowBake = Shader.PropertyToID("_GlowBake");
        public static readonly int UVScroll = Shader.PropertyToID("_UVScroll");
        public static readonly int FlipbookOn = Shader.PropertyToID("_FlipbookOn");
        public static readonly int FlipbookArray = Shader.PropertyToID("_FlipbookArray");
        public static readonly int Flipbook = Shader.PropertyToID("_Flipbook");
        public static readonly int VertexTint = Shader.PropertyToID("_VertexTint");
        public static readonly int AlphaClip = Shader.PropertyToID("_AlphaClip");
        public static readonly int Cutoff = Shader.PropertyToID("_Cutoff");
        public static readonly int Fog = Shader.PropertyToID("_Fog");
        public static readonly int WetMask = Shader.PropertyToID("_WetMask");
        internal static readonly int WetShineScale = Shader.PropertyToID("_WetShineScale");
        public static readonly int SrcBlend = Shader.PropertyToID("_SrcBlend");
        public static readonly int DstBlend = Shader.PropertyToID("_DstBlend");
        public static readonly int ZWrite = Shader.PropertyToID("_ZWrite");
        public static readonly int ZTest = Shader.PropertyToID("_ZTest");
        public static readonly int Cull = Shader.PropertyToID("_Cull");
        public static readonly int MainTex = Shader.PropertyToID("_MainTex");
        public static readonly int Color = Shader.PropertyToID("_Color");

        public static readonly int BakedIndirect = Shader.PropertyToID("_MHKBakedIndirect");
        public static readonly int AmbientCube = Shader.PropertyToID("_MHKAmbientCube");
        public static readonly int ProbeAmbient = Shader.PropertyToID("_MHKProbeAmbient");
        public static readonly int Wet = Shader.PropertyToID("_MHKWet");
        public static readonly int WetCover = Shader.PropertyToID("_MHKWetCover");
        public static readonly int WetCoverRect = Shader.PropertyToID("_MHKWetCoverRect");
        public static readonly int WetCoverTexels = Shader.PropertyToID("_MHKWetCoverTexels");
        public static readonly int WetCoverHeight = Shader.PropertyToID("_MHKWetCoverHeight");
        /// <summary>Colour of a lightning flash, added to the light on every surface and weather particle.</summary>
        public static readonly int Flash = Shader.PropertyToID("_MHKFlash");
        /// <summary>X is where the fog fade starts in metres. Y is 1 divided by the length of the fade, or 0 for no fade.</summary>
        public static readonly int ViewFog = Shader.PropertyToID("_MHKViewFog");
        public static readonly int ViewFogColor = Shader.PropertyToID("_MHKViewFogColor");
        /// <summary>How much detail the shaders leave out. 0 is High graphics, 1 is Medium and 2 is Low.</summary>
        public static readonly int DetailCut = Shader.PropertyToID("_MHKDetailCut");
    }
}

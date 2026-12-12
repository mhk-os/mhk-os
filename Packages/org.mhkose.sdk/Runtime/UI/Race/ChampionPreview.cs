using System;
using MHK.Core;
using MHK.Cosmetics;
using MHK.Modding;
using MHK.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace MHK.UI
{
    sealed class ChampionPreview : IDisposable
    {
        readonly GameObject stage;
        readonly VisualElement picture;
        readonly Camera camera;
        readonly RenderTexture target;
        readonly ChampionDance dance;
        readonly double start = Time.unscaledTimeAsDouble;
        readonly int framesPerSecond;
        int lastFrame = -1;

        public static ChampionPreview Open(VisualElement page, RacerSetup winner)
        {
            var character = GameRoot.Instance.Content.Get<CharacterDefinition>(winner.characterId);
            if (character == null || character.driverPrefab == null) return null;
            var cup = Resources.Load<GameObject>("ChampionCup");
            var gold = Resources.Load<Material>("ChampionGold");
            if (cup == null || gold == null) return null;
            var stage = new GameObject("Champion stage");
            var frame = new GameObject("Dance").transform;
            frame.SetParent(stage.transform, false);
            var content = GameRoot.Instance.Content;
            var bare = character.RacesBareOn(content.Get<KartDefinition>(winner.kartId));
            var scale = bare ? character.noKartScale : character.modelScale;
            // Show the entire driver, including a vehicle character's own wheels, without a separate kart or its rig.
            var driver = Object.Instantiate(character.driverPrefab, frame).transform;
            driver.localScale *= scale;
            foreach (var legacy in driver.GetComponentsInChildren<Animation>()) legacy.enabled = false;
            foreach (var animator in driver.GetComponentsInChildren<Animator>()) animator.enabled = false;
            if (winner.cosmetics is { Count: > 0 } || CosmeticDresser.HasOwn(character))
                CosmeticDresser.Dress(CosmeticAnchors.Measure(frame, driver), winner.cosmetics, character, content);

            var grip = new GameObject("Cup grip").transform;
            grip.SetParent(stage.transform, false);
            var trophy = Object.Instantiate(cup, grip).GetComponentInChildren<MeshRenderer>();
            trophy.sharedMaterial = gold;
            trophy.shadowCastingMode = ShadowCastingMode.Off;
            var dance = new ChampionDance(frame, driver, character.Id, scale, grip);
            var bounds = PrepareDriver(driver);
            if (bounds.size.y <= 0f)
            {
                Object.Destroy(stage);
                return null;
            }
            var diameter = dance.Frame(bounds);
            foreach (var child in stage.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = GameLayers.Menu;
            stage.transform.position = Vector3.up * 1000f;

            return new ChampionPreview(page.Q("standings-champion-pic"), stage, dance, diameter);
        }

        ChampionPreview(VisualElement picture, GameObject stage, ChampionDance dance, float diameter)
        {
            this.picture = picture;
            this.stage = stage;
            this.dance = dance;
            var lite = UiGlass.Lite;
            var size = lite ? 256 : 512;
            framesPerSecond = lite ? 24 : 30;
            target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { name = "Champion" };
            target.Create();
            camera = new GameObject("Champion camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.transform.SetLocalPositionAndRotation(new Vector3(-.01f, .236f, 1f) * diameter, Quaternion.Euler(9f, 180f, 0f));
            camera.orthographic = true;
            camera.orthographicSize = diameter * .5f;
            camera.nearClipPlane = diameter * .05f;
            camera.farClipPlane = diameter * 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = GameLayers.MenuMask;
            camera.allowHDR = camera.allowMSAA = camera.useOcclusionCulling = false;
            camera.targetTexture = target;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderShadows = data.requiresColorTexture = data.requiresDepthTexture = data.renderPostProcessing = false;
            picture.Q("celebration").style.backgroundImage = Background.FromRenderTexture(target);
            picture.AddToClassList("dancing");
            Tick();
        }

        // The seated skinned bounds include animation extremes. Measure the standing pose once instead.
        static Bounds PrepareDriver(Transform driver)
        {
            var block = new MaterialPropertyBlock();
            Mesh baked = null;
            var bounds = new Bounds();
            var first = true;
            foreach (var renderer in driver.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Bounds part;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    if (baked == null) baked = new Mesh();
                    skin.BakeMesh(baked);
                    var transform = skin.transform;
                    var box = baked.bounds;
                    part = new Bounds(transform.TransformPoint(box.center), Vector3.zero);
                    for (var i = 0; i < 8; i++) part.Encapsulate(transform.TransformPoint(BoundsUtil.Corner(box, i)));
                }
                else if (renderer is MeshRenderer) part = renderer.bounds;
                else continue;
                if (part.size == Vector3.zero) continue;
                if (first) bounds = part;
                else bounds.Encapsulate(part);
                first = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.GetPropertyBlock(block);
                block.SetFloat(MHKLitIds.Emission, .76f);
                block.SetFloat(MHKLitIds.Fog, 0f);
                block.SetFloat(MHKLitIds.WetMask, 0f);
                renderer.SetPropertyBlock(block);
            }
            if (baked != null) Object.Destroy(baked);
            return bounds;
        }

        public void Tick()
        {
            if (camera == null) return;
            var seconds = Time.unscaledTimeAsDouble - start;
            var frame = (int)(seconds * framesPerSecond);
            camera.enabled = frame != lastFrame;
            if (!camera.enabled) return;
            lastFrame = frame;
            dance.Play((float)seconds);
        }

        public void Dispose()
        {
            if (stage != null)
            {
                stage.SetActive(false);
                Object.Destroy(stage);
            }
            if (target == null) return;
            picture.RemoveFromClassList("dancing");
            picture.Q("celebration").style.backgroundImage = StyleKeyword.Null;
            if (camera != null) camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
        }
    }
}

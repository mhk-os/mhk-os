using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Core;
using MHK.Editor.Modding;
using MHK.Modding;
using MHK.Race;
using MHK.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MHK.Editor.Tracks
{
    /// <summary>Creates a small oval that can be raced right away, as the starting point of a new track.</summary>
    public static class NewTrack
    {
        const int Nodes = 32, GridSlots = 8;
        const float Radius = 45f, Straight = 80f, RoadWidth = 12f, GroundSize = 300f, RoadHeight = 0.05f;
        const float GridSpacing = 5f, GridOffset = 2.5f, SlotHeight = 0.5f;

        /// <summary>Asks for a name and creates the track in the mod's Tracks folder.</summary>
        [MenuItem("MHK/Tracks/New Track...", priority = 0)]
        static void Ask()
        {
            var pack = ProjectModPacks.All().FirstOrDefault();
            var folder = (pack != null ? AssetPaths.DirectoryOf(pack) : "Assets") + "/Tracks";
            AssetPaths.EnsureFolder(folder);
            var file = EditorUtility.SaveFilePanel("New track", Path.GetFullPath(folder), "my_track", "");
            if (string.IsNullOrEmpty(file) || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var target = FileUtil.GetProjectRelativePath(file.Replace('\\', '/'));
            if (string.IsNullOrEmpty(target)) EditorUtility.DisplayDialog("New track", "Choose a folder inside this project.", "OK");
            else Selection.activeObject = Create(target);
        }

        /// <summary>
        /// Creates the folder <paramref name="folder"/> with a track scene, its road and materials and the track definition,
        /// all named after the folder. The scene stays open.
        /// </summary>
        public static TrackDefinition Create(string folder)
        {
            var name = Path.GetFileName(folder);
            AssetPaths.EnsureFolder(folder);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var track = new GameObject(TrackSceneLayout.TrackName).AddComponent<TrackRuntime>();
            track.groundMask = GameLayers.TrackMask;
            track.killHeight = -10f;

            var line = Child(track.transform, "RacingLine").AddComponent<TrackPath>();
            line.SetNodes(Oval());
            TrackPathTools.PlaceKeyCheckpoints(track);
            AddGrid(track, line);
            Child(track.transform, "ItemBoxes");
            AddGround(Child(track.transform, "Ground"), $"{folder}/{name}_ground.mat");
            AddRoad(Child(track.transform, RoadMesh.RoadName), line, $"{folder}/{name}_road");
            AddSun();
            TrackSceneLayout.Migrate(scene);
            var scenePath = $"{folder}/{name}.unity";
            EditorSceneManager.SaveScene(scene, scenePath);

            var definition = ScriptableObject.CreateInstance<TrackDefinition>();
            AssetDatabase.CreateAsset(definition, $"{folder}/{name}.asset");
            var fields = new SerializedObject(definition);
            fields.FindProperty("scene.asset").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            fields.ApplyModifiedPropertiesWithoutUndo();
            definition.scene.Sync();
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssets();
            return definition;
        }

        static IEnumerable<TrackPath.Node> Oval()
        {
            for (var i = 0; i < Nodes; i++)
            {
                var angle = 2f * Mathf.PI * (i + 0.5f) / Nodes;
                var z = Mathf.Sin(angle) * Radius;
                var x = Mathf.Cos(angle) * Radius;
                yield return new TrackPath.Node
                {
                    position = new Vector3(x, 0f, -z - Mathf.Sign(z) * Straight * 0.5f),
                    width = RoadWidth,
                    flags = i == 0 ? TrackNodeFlags.Finish : TrackNodeFlags.None,
                };
            }
        }

        static void AddGrid(TrackRuntime track, TrackPath line)
        {
            var grid = Child(track.transform, "Grid").transform;
            var start = line.Nodes[0].position;
            var forward = (line.Nodes[1].position - line.Nodes[line.Count - 1].position).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            for (var i = 0; i < GridSlots; i++)
            {
                var slot = Child(grid, $"Slot{i + 1}").transform;
                var side = i % 2 == 0 ? -GridOffset : GridOffset;
                slot.SetPositionAndRotation(start - forward * (GridSpacing * (i + 1) * 0.5f + GridSpacing * 0.5f) + right * side + Vector3.up * SlotHeight,
                    Quaternion.LookRotation(forward));
                track.startGrid.Add(slot);
            }
        }

        static void AddGround(GameObject ground, string materialPath)
        {
            ground.layer = GameLayers.Track;
            ground.transform.localScale = new Vector3(GroundSize, 1f, GroundSize);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            ground.AddComponent<MeshRenderer>().sharedMaterial = NewMaterial(materialPath, new Color(0.36f, 0.6f, 0.26f));
            ground.AddComponent<BoxCollider>().sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(SdkPaths.TrackGroundMaterial);
            var surface = ground.AddComponent<TrackSurface>();
            surface.kind = SurfaceKind.Grass;
            surface.offroad = true;
        }

        static void AddRoad(GameObject road, TrackPath line, string path)
        {
            road.layer = GameLayers.Track;
            road.transform.localPosition = Vector3.up * RoadHeight;
            var mesh = new Mesh();
            RoadMesh.Fill(mesh, line);
            AssetDatabase.CreateAsset(mesh, path + ".asset");
            road.AddComponent<MeshFilter>().sharedMesh = mesh;
            road.AddComponent<MeshRenderer>().sharedMaterial = NewMaterial(path + ".mat", new Color(0.32f, 0.33f, 0.36f));
            var collider = road.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(SdkPaths.TrackGroundMaterial);
            road.AddComponent<TrackSurface>();
        }

        static void AddSun()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = sun;
        }

        static Material NewMaterial(string path, Color color)
        {
            var material = new Material(Shader.Find(MHKLitIds.ShaderName)) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static GameObject Child(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }
    }
}

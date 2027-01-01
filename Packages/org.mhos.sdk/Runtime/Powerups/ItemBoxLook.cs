using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>The model of an item box and how it is placed and animated.</summary>
    [Serializable]
    public class ItemBoxAppearance
    {
        [Tooltip("Prefab with the box model and its glow or light.")]
        public GameObject model;
        [Tooltip("How fast the box spins, in degrees per second. 0 means it stands still.")]
        public float spinSpeed;
        [Tooltip("Height in metres above the ground at which item boxes are placed on this game's tracks.")]
        public float trackHeight;
        [Tooltip("Size of the model. 1 is its normal size. The gap between the box and the ground scales with it.")]
        [Min(0.01f)] public float scale = 1f;
    }

    /// <summary>
    /// Shows the model of an item box to match the game the track comes from. Use it as the Visual of an
    /// <see cref="ItemBox"/>, or on a fake item box.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("MHK/Powerups/Item Box Look")]
    public partial class ItemBoxLook : MonoBehaviour
    {
        /// <summary>A look for the tracks of certain packs.</summary>
        [Serializable]
        public class Variant : ItemBoxAppearance
        {
            [Tooltip("Ids of the packs whose tracks use this look. A look set in the pack itself comes first if Use Pack Look is on.")]
            public string[] games = Array.Empty<string>();
        }

        [Tooltip("Uses the item box look of the track's content pack if it has one. When off, only the Variants are used.")]
        [SerializeField] bool usePackLook = true;
        [Tooltip("Looks of this box. The one that lists the track's game is used, or the first one if none does.")]
        [SerializeField] Variant[] variants = Array.Empty<Variant>();
        [Tooltip("Colour multiplied with the colours of the model. White leaves it unchanged.")]
        [SerializeField] Color tint = Color.white;
        [Tooltip("Height in metres of this object above the ground. Set it on fake item boxes so that they float as high as " +
                 "real ones. A negative value leaves the model where it is.")]
        [SerializeField] float heightAboveGround = -1f;

        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        /// <summary>Tinted copies shared by all boxes. Property blocks would break SRP batching.</summary>
        [NoAutoStaticsCleanup] static readonly Dictionary<(Material, Color), Material> tinted = new();

        GameObject instance;
        ItemBoxAppearance current;

        void OnEnable()
        {
            if (instance == null) Build();
        }

        void OnDisable()
        {
            if (!Application.isPlaying) Clear();
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null || !isActiveAndEnabled) return;
                Clear();
                Build();
            };
        }
#endif

        void Update()
        {
            if (instance != null && current.spinSpeed != 0f && Application.isPlaying)
                instance.transform.Rotate(0f, current.spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        void Build()
        {
            current = Resolve();
            if (current == null || current.model == null) return;
            instance = Instantiate(current.model, transform, false);
            instance.name = current.model.name;
            Place(instance.transform);
            var preview = !Application.isPlaying;
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = gameObject.layer;
                if (preview) t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
            }
            ApplyTint();
        }

        void Clear()
        {
            if (instance == null) return;
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
            instance = null;
        }

        void Place(Transform model)
        {
            var lift = heightAboveGround >= 0f ? current.trackHeight - heightAboveGround : 0f;
            model.localPosition += Vector3.up * lift;
            if (current.scale == 1f) return;
            var ground = Vector3.up * (lift - current.trackHeight);
            model.localPosition = ground + (model.localPosition - ground) * current.scale;
            model.localScale *= current.scale;
        }

        void ApplyTint()
        {
            if (tint == Color.white) return;
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    if (mats[i] != null) mats[i] = Tinted(mats[i], tint);
                r.sharedMaterials = mats;
            }
        }

        static Material Tinted(Material m, Color tint)
        {
            if (tinted.TryGetValue((m, tint), out var copy) && copy != null) return copy;
            var id = m.HasProperty(TintId) ? TintId : m.HasProperty(BaseColorId) ? BaseColorId : -1;
            if (id < 0) return m;
            copy = new Material(m) { name = m.name + " (tinted)", hideFlags = HideFlags.DontSave };
            copy.SetColor(id, m.GetColor(id) * tint);
            tinted[(m, tint)] = copy;
            return copy;
        }

        /// <summary>Destroys the shared tinted materials. Only call it when no box is left, as on a content reload.</summary>
        public static void ReleaseTints()
        {
            foreach (var copy in tinted.Values)
                if (copy != null) Destroy(copy);
            tinted.Clear();
        }

        /// <summary>The look for the current track. Null when neither the pack nor the box has one.</summary>
        public ItemBoxAppearance Resolve()
        {
            var game = TrackGame();
            if (usePackLook && !string.IsNullOrEmpty(game))
            {
                var pack = PackOf(game);
                if (pack != null && pack.itemBoxLook != null && pack.itemBoxLook.model != null) return pack.itemBoxLook;
            }
            if (variants == null || variants.Length == 0) return null;
            foreach (var v in variants)
                if (v != null && game != null && Array.IndexOf(v.games, game) >= 0) return v;
            return variants[0];
        }

        static ContentPack PackOf(string packId)
        {
            if (Application.isPlaying)
            {
                foreach (var p in GameRoot.Instance.Content.Packs)
                    if (p != null && string.Equals(p.packId, packId, StringComparison.OrdinalIgnoreCase)) return p;
                return null;
            }
#if UNITY_EDITOR
            return EditorPacks().TryGetValue(packId, out var pack) ? pack : null;
#else
            return null;
#endif
        }

        string TrackGame()
        {
            var race = Race.RaceManager.Current;
            if (race != null && race.Track != null) return race.Track.SourceGame;
            var path = gameObject.scene.path;
            if (string.IsNullOrEmpty(path)) return null;
            if (Application.isPlaying)
            {
                foreach (var t in GameRoot.Instance.Content.All<TrackDefinition>())
                    if (t.scene.Path == path) return t.SourceGame;
                return null;
            }
#if UNITY_EDITOR
            return EditorTrackGames().TryGetValue(path, out var game) ? game : null;
#else
            return null;
#endif
        }

#if UNITY_EDITOR
        [AutoStaticsCleanup] static Dictionary<string, string> editorTrackGames;
        [AutoStaticsCleanup] static Dictionary<string, ContentPack> editorPacks;

        [UnityEditor.InitializeOnLoadMethod]
        static void ForgetCachesOnProjectChange() => UnityEditor.EditorApplication.projectChanged += () =>
        {
            editorTrackGames = null;
            editorPacks = null;
        };

        static Dictionary<string, string> EditorTrackGames()
        {
            if (editorTrackGames != null) return editorTrackGames;
            editorTrackGames = new Dictionary<string, string>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssetGUIDs("t:" + nameof(TrackDefinition)))
            {
                var t = UnityEditor.AssetDatabase.LoadAssetByGUID<TrackDefinition>(guid);
                if (t != null && t.scene.IsSet) editorTrackGames[t.scene.Path] = t.SourceGame;
            }
            return editorTrackGames;
        }

        static Dictionary<string, ContentPack> EditorPacks()
        {
            if (editorPacks != null) return editorPacks;
            editorPacks = new Dictionary<string, ContentPack>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in UnityEditor.AssetDatabase.FindAssetGUIDs("t:" + nameof(ContentPack)))
            {
                var p = UnityEditor.AssetDatabase.LoadAssetByGUID<ContentPack>(guid);
                if (p != null && !string.IsNullOrEmpty(p.packId)) editorPacks.TryAdd(p.packId, p);
            }
            return editorPacks;
        }
#endif
    }
}

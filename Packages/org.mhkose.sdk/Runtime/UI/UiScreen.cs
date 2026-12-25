using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Base class of every UI screen. It starts from a fresh copy of its UXML each time it opens.</summary>
    [RequireComponent(typeof(PanelRenderer))]
    public abstract class UiScreen : MonoBehaviour
    {
        PanelRenderer panel;
        VisualElement loadedRoot;
        int loadedVersion = -1;
        UiTooltips tooltips;
        MenuMotion motion;

        public PanelRenderer Panel => panel != null ? panel : panel = GetComponent<PanelRenderer>();

        /// <summary>Null while the screen is not bound.</summary>
        public VisualElement Root { get; private set; }

        public bool IsBound => Root != null;

        /// <summary>
        /// False until the owner has opened this screen. Enabling the GameObject by hand then only shows the raw UXML.
        /// </summary>
        protected virtual bool ReadyToBind => true;

        protected virtual bool InsetBySafeArea => false;

        protected virtual void Awake() => Panel.RegisterUIReloadCallback(OnUIReload);

        protected virtual void OnDestroy()
        {
            if (panel != null) panel.UnregisterUIReloadCallback(OnUIReload);
        }

        /// <summary>The renderer keeps the last tree while disabled, so a reopened screen has to clone its UXML again.</summary>
        protected virtual void OnEnable()
        {
            if (loadedRoot == null) return;
            Reclone();
            TryBind();
        }

        protected virtual void OnDisable() => Release();

        /// <summary>
        /// Binds on the next panel tick. Unity calls this while it loops over its panel renderers, and binding may open
        /// other screens.
        /// </summary>
        void OnUIReload(PanelRenderer renderer, VisualElement root, int version)
        {
            var same = root == loadedRoot && version == loadedVersion;
            loadedRoot = root;
            loadedVersion = version;
            if (!isActiveAndEnabled || (same && IsBound)) return;
            root.schedule.Execute(() =>
            {
                if (root != loadedRoot || version != loadedVersion || !isActiveAndEnabled) return;
                Release();
                TryBind();
            });
        }

        /// <summary>Finds the elements and registers callbacks. Runs again for every fresh copy of the UXML.</summary>
        protected abstract void Bind();

        /// <summary>Runs after <see cref="Bind"/>, once the entry animations have started.</summary>
        protected virtual void AfterBind() { }

        /// <summary>Runs before the bound tree goes away. Unsubscribe from outside events here.</summary>
        protected virtual void Unbind() { }

        /// <summary>Starts the open screen again from a fresh copy of its UXML and replays the entry animations.</summary>
        public void Rebuild()
        {
            if (!isActiveAndEnabled || loadedRoot == null) return;
            Release();
            Reclone();
            TryBind();
        }

        /// <summary>A missing element is logged and replaced by a detached stand-in.</summary>
        protected internal T Q<T>(string name) where T : VisualElement, new() => UiTree.Require<T>(Root, name, this);

        protected void RefreshMotion() => motion.SetAnimated(Core.GameRoot.Instance.Settings.graphics.animateUi);

        void TryBind()
        {
            if (Root != null || loadedRoot == null || !ReadyToBind) return;
            Root = loadedRoot;
            if (this is MenuScreen || this is LoadingScreen)
            {
                var page = Root[0];
                motion = new MenuMotion(page, this is LoadingScreen ? page.Q(className: "loading-tint") : page);
                RefreshMotion();
            }
            if (tooltips == null || tooltips.Root != Root) tooltips = new UiTooltips(Root);
            Bind();
            UiTree.PlayEntry(Root);
            if (this is RaceHud) UiGlass.Apply(Root);
            if (InsetBySafeArea && Root.childCount > 0) SafeArea.Track(Root[0]);
            AfterBind();
        }

        void Reclone()
        {
            loadedRoot.Clear();
            var layout = Panel.visualTreeAsset;
            if (layout != null) layout.CloneTree(loadedRoot);
        }

        void Release()
        {
            if (Root == null) return;
            tooltips?.Hide();
            Unbind();
            motion = null;
            Root = null;
        }
    }
}

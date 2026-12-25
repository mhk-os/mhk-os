using System;
using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Asks for the variant of a track over a dimmed screen.</summary>
    public sealed class TrackVariantPrompt
    {
        const string OverlayClass = "confirm-overlay";
        const string PanelClass = "confirm-panel";
        const string MessageClass = "confirm-message";
        const string ButtonsClass = "confirm-buttons";
        const string ShownClass = "shown";

        readonly VisualElement from, host, overlay;
        readonly TrackVariantRows rows;
        readonly List<Button> items = new();
        readonly List<Button> buttons = new();
        readonly Action onCancel;
        readonly Action<string> onConfirm;
        bool closed;

        /// <summary>
        /// Returns null when <paramref name="from"/> is not on screen. <paramref name="onConfirm"/> gets the key of the
        /// variant.
        /// </summary>
        public static TrackVariantPrompt Show(VisualElement from, TrackDefinition track, VisualTreeAsset rowTemplate, string confirmLabel,
            Action<string> onConfirm, Action onCancel = null)
        {
            var host = ScreenOf(from);
            return host == null || track == null ? null : new TrackVariantPrompt(from, host, track, rowTemplate, confirmLabel, onConfirm, onCancel);
        }

        TrackVariantPrompt(VisualElement from, VisualElement host, TrackDefinition track, VisualTreeAsset rowTemplate, string confirmLabel,
            Action<string> onConfirm, Action onCancel)
        {
            this.from = from;
            this.host = host;
            this.onConfirm = onConfirm;
            this.onCancel = onCancel;
            overlay = new VisualElement();
            overlay.AddToClassList(OverlayClass);
            var panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList(PanelClass);
            var text = new Label(track.DisplayName);
            text.AddToClassList(MessageClass);
            panel.Add(text);
            var list = new VisualElement();
            panel.Add(list);
            var row = new VisualElement();
            row.AddToClassList(ButtonsClass);
            panel.Add(row);
            overlay.Add(panel);
            rows = new TrackVariantRows(list, host, rowTemplate, Click);
            rows.Show(track, "");
            list.Query<Button>().ForEach(items.Add);
            AddButton(row, ConfirmPrompt.CancelText, "secondary", Cancel);
            AddButton(row, confirmLabel, "go", Confirm);
            Register();
            host.Add(overlay);
            var first = items[0];
            first.Focus();
            overlay.schedule.Execute(() =>
            {
                overlay.AddToClassList(ShownClass);
                if (!closed) first.Focus();
            });
        }

        static VisualElement ScreenOf(VisualElement from)
        {
            var top = from?.panel?.visualTree;
            if (top == null) return null;
            var e = from;
            while (e.parent != null && e.parent != top) e = e.parent;
            return e;
        }

        static void Click() => UnityEngine.Object.FindAnyObjectByType<MenuFlow>()?.Click();

        void AddButton(VisualElement row, string label, string kind, Action action)
        {
            var b = new Button();
            b.AddToClassList("mhk-button");
            b.AddToClassList(kind);
            b.Add(new Label(label) { pickingMode = PickingMode.Ignore });
            b[0].AddToClassList("button-label");
            b.clicked += action;
            row.Add(b);
            buttons.Add(b);
            items.Add(b);
        }

        void Register()
        {
            overlay.RegisterCallback<PointerDownEvent>(OnOverlayPointerDown);
            overlay.RegisterCallback<DetachFromPanelEvent>(OnDetach);
            host.RegisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            host.RegisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            host.RegisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
        }

        void OnDetach(DetachFromPanelEvent e)
        {
            closed = true;
            host.UnregisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            host.UnregisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            host.UnregisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
        }

        void Confirm()
        {
            var key = rows.Variant?.Key ?? "";
            Close(() => onConfirm?.Invoke(key));
        }

        void Cancel() => Close(onCancel);

        void Close(Action action)
        {
            if (closed) return;
            closed = true;
            Click();
            overlay.RemoveFromHierarchy();
            if (from.panel != null) from.Focus();
            action?.Invoke();
        }

        bool Outside(EventBase e) => e.target is not VisualElement v || !overlay.Contains(v);

        void OnOverlayPointerDown(PointerDownEvent e)
        {
            if (e.target != overlay) return;
            e.StopPropagation();
            Cancel();
        }

        void OnCancel(NavigationCancelEvent e)
        {
            if (Outside(e)) return;
            e.StopPropagation();
            Cancel();
        }

        void OnSubmit(NavigationSubmitEvent e)
        {
            if (Outside(e) || e.target is Button b && items.Contains(b)) return;
            e.StopPropagation();
        }

        void OnNavigate(NavigationMoveEvent e)
        {
            if (Outside(e)) return;
            var at = e.target is Button b ? items.IndexOf(b) : -1;
            var firstButton = items.Count - buttons.Count;
            var onButtons = at >= firstButton;
            if (at >= 0 && !onButtons && e.direction is NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Right) return;
            var next = e.direction switch
            {
                NavigationMoveEvent.Direction.Up => onButtons ? firstButton - 1 : at - 1,
                NavigationMoveEvent.Direction.Down => onButtons ? at : at + 1,
                NavigationMoveEvent.Direction.Left => Mathf.Max(firstButton, at - 1),
                NavigationMoveEvent.Direction.Previous => at - 1,
                NavigationMoveEvent.Direction.Right or NavigationMoveEvent.Direction.Next => at + 1,
                _ => at,
            };
            items[at < 0 ? 0 : Mathf.Clamp(next, 0, items.Count - 1)].Focus();
            e.StopPropagation();
            (e.target as Focusable)?.focusController?.IgnoreEvent(e);
        }
    }
}

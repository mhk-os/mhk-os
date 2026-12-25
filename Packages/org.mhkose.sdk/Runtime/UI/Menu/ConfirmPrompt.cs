using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Asks the player to confirm something over a dimmed screen.</summary>
    public sealed class ConfirmPrompt
    {
        const string OverlayClass = "confirm-overlay";
        const string PanelClass = "confirm-panel";
        const string MessageClass = "confirm-message";
        const string ButtonsClass = "confirm-buttons";
        const string ShownClass = "shown";

        public static string CancelText { get; set; } = "Cancel";

        readonly VisualElement from, host, overlay, panel;
        readonly List<Button> buttons = new();
        readonly Action onCancel;
        bool closed;

        public Button ConfirmButton { get; }

        /// <summary>
        /// Returns null when <paramref name="from"/> is not on screen. Back or a tap outside also run
        /// <paramref name="onCancel"/>.
        /// </summary>
        public static ConfirmPrompt Show(VisualElement from, string message, string confirmLabel, Action onConfirm, Action onCancel = null,
            string[] metadata = null)
        {
            var host = ScreenOf(from);
            return host == null ? null : new ConfirmPrompt(from, host, message, confirmLabel, onConfirm, onCancel, metadata);
        }

        ConfirmPrompt(VisualElement from, VisualElement host, string message, string confirmLabel, Action onConfirm, Action onCancel, string[] metadata)
        {
            this.from = from;
            this.host = host;
            this.onCancel = onCancel;
            overlay = new VisualElement();
            overlay.AddToClassList(OverlayClass);
            panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList(PanelClass);
            var text = new Label(message);
            text.AddToClassList(MessageClass);
            panel.Add(text);
            if (metadata != null)
            {
                var chips = new VisualElement();
                InfoChips.Set(chips, metadata);
                panel.Add(chips);
            }
            var row = new VisualElement();
            row.AddToClassList(ButtonsClass);
            panel.Add(row);
            overlay.Add(panel);
            var cancel = AddButton(row, CancelText, "secondary", onCancel);
            ConfirmButton = AddButton(row, confirmLabel, "danger", onConfirm);
            Register();
            host.Add(overlay);
            cancel.Focus();
            overlay.schedule.Execute(() =>
            {
                overlay.AddToClassList(ShownClass);
                if (!closed) cancel.Focus();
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

        Button AddButton(VisualElement row, string label, string kind, Action action)
        {
            var b = new Button();
            b.AddToClassList("mhk-button");
            b.AddToClassList(kind);
            b.Add(new Label(label) { pickingMode = PickingMode.Ignore });
            b[0].AddToClassList("button-label");
            b.clicked += () => Close(action, true);
            row.Add(b);
            buttons.Add(b);
            return b;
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

        void Close(Action action, bool click)
        {
            if (closed) return;
            closed = true;
            if (click) UnityEngine.Object.FindAnyObjectByType<MenuFlow>()?.Click();
            overlay.RemoveFromHierarchy();
            if (from.panel != null) from.Focus();
            action?.Invoke();
        }

        void OnOverlayPointerDown(PointerDownEvent e)
        {
            if (e.target != overlay) return;
            e.StopPropagation();
            Close(onCancel, true);
        }

        void OnCancel(NavigationCancelEvent e)
        {
            e.StopPropagation();
            Close(onCancel, true);
        }

        void OnSubmit(NavigationSubmitEvent e)
        {
            if (e.target is Button b && buttons.Contains(b)) return;
            e.StopPropagation();
        }

        void OnNavigate(NavigationMoveEvent e)
        {
            var at = e.target is Button b ? buttons.IndexOf(b) : -1;
            var next = e.direction switch
            {
                NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Previous => at - 1,
                NavigationMoveEvent.Direction.Right or NavigationMoveEvent.Direction.Next => at + 1,
                _ => at,
            };
            buttons[at < 0 ? 0 : Mathf.Clamp(next, 0, buttons.Count - 1)].Focus();
            e.StopPropagation();
            (e.target as Focusable)?.focusController?.IgnoreEvent(e);
        }
    }
}

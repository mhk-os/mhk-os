using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Asks the player for a text over a dimmed screen.</summary>
    public sealed class TextPrompt
    {
        const string OverlayClass = "confirm-overlay";
        const string PanelClass = "confirm-panel";
        const string MessageClass = "confirm-message";
        const string ButtonsClass = "confirm-buttons";
        const string FieldClass = "acc-input";
        const string PromptFieldClass = "prompt-input";
        const string ShownClass = "shown";

        readonly VisualElement from, host, overlay;
        readonly TextField field;
        readonly List<Button> buttons = new();
        readonly Action onCancel;
        readonly Action<string> onConfirm;
        readonly bool allowEmpty;
        bool closed;

        /// <summary>
        /// Returns null when <paramref name="from"/> is not on screen. The text is trimmed, and an empty one is refused
        /// unless <paramref name="allowEmpty"/> is set.
        /// </summary>
        public static TextPrompt Show(VisualElement from, string message, string confirmLabel, Action<string> onConfirm,
            int maxLength = 256, string text = "", bool danger = true, bool allowEmpty = false, Action onCancel = null, string hint = "",
            string[] metadata = null)
        {
            var host = ScreenOf(from);
            return host == null ? null : new TextPrompt(from, host, message, confirmLabel, onConfirm, maxLength, text, danger, allowEmpty, onCancel, hint, metadata);
        }

        TextPrompt(VisualElement from, VisualElement host, string message, string confirmLabel, Action<string> onConfirm,
            int maxLength, string text, bool danger, bool allowEmpty, Action onCancel, string hint, string[] metadata)
        {
            this.from = from;
            this.host = host;
            this.onConfirm = onConfirm;
            this.onCancel = onCancel;
            this.allowEmpty = allowEmpty;
            overlay = new VisualElement();
            overlay.AddToClassList(OverlayClass);
            var panel = new VisualElement();
            panel.AddToClassList("panel");
            panel.AddToClassList(PanelClass);
            var label = new Label(message);
            label.AddToClassList(MessageClass);
            panel.Add(label);
            if (metadata != null)
            {
                var chips = new VisualElement();
                InfoChips.Set(chips, metadata);
                panel.Add(chips);
            }
            field = new TextField { maxLength = maxLength };
            field.AddToClassList(FieldClass);
            field.AddToClassList(PromptFieldClass);
            field.SetValueWithoutNotify(text ?? "");
            field.textEdition.placeholder = hint ?? "";
            panel.Add(field);
            var row = new VisualElement();
            row.AddToClassList(ButtonsClass);
            panel.Add(row);
            overlay.Add(panel);
            AddButton(row, ConfirmPrompt.CancelText, "secondary", Cancel);
            AddButton(row, confirmLabel, danger ? "danger" : "go", Confirm);
            Register();
            host.Add(overlay);
            field.Focus();
            overlay.schedule.Execute(() =>
            {
                overlay.AddToClassList(ShownClass);
                if (!closed) field.Focus();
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
        }

        void Register()
        {
            overlay.RegisterCallback<PointerDownEvent>(OnOverlayPointerDown);
            overlay.RegisterCallback<DetachFromPanelEvent>(OnDetach);
            field.RegisterCallback<KeyDownEvent>(OnFieldKey, TrickleDown.TrickleDown);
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
            var text = field.value.Trim();
            if (text.Length == 0 && !allowEmpty)
            {
                field.Focus();
                return;
            }
            Close(() => onConfirm?.Invoke(text));
        }

        void Cancel() => Close(onCancel);

        void Close(Action action)
        {
            if (closed) return;
            closed = true;
            UnityEngine.Object.FindAnyObjectByType<MenuFlow>()?.Click();
            overlay.RemoveFromHierarchy();
            if (from.panel != null) from.Focus();
            action?.Invoke();
        }

        void OnFieldKey(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
            e.StopPropagation();
            Confirm();
        }

        void OnOverlayPointerDown(PointerDownEvent e)
        {
            if (e.target != overlay) return;
            e.StopPropagation();
            Cancel();
        }

        void OnCancel(NavigationCancelEvent e)
        {
            e.StopPropagation();
            Cancel();
        }

        void OnSubmit(NavigationSubmitEvent e)
        {
            if (e.target is Button b && buttons.Contains(b)) return;
            e.StopPropagation();
        }

        void OnNavigate(NavigationMoveEvent e)
        {
            var at = e.target is Button b ? buttons.IndexOf(b) : -1;
            Focusable next;
            if (at < 0)
            {
                if (e.direction is NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Right) return;
                next = e.direction is NavigationMoveEvent.Direction.Down or NavigationMoveEvent.Direction.Next ? buttons[0] : field;
            }
            else
                next = e.direction switch
                {
                    NavigationMoveEvent.Direction.Up => field,
                    NavigationMoveEvent.Direction.Previous => at == 0 ? field : buttons[at - 1],
                    NavigationMoveEvent.Direction.Left => buttons[Mathf.Max(0, at - 1)],
                    NavigationMoveEvent.Direction.Right or NavigationMoveEvent.Direction.Next => buttons[Mathf.Min(buttons.Count - 1, at + 1)],
                    _ => buttons[at],
                };
            next.Focus();
            e.StopPropagation();
            (e.target as Focusable)?.focusController?.IgnoreEvent(e);
        }
    }
}

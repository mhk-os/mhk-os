using System;
using System.Collections.Generic;
using MHK.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Page to change the keyboard keys. A key that is already used swaps places with the old one.</summary>
    public class ControlsScreen : MenuScreen
    {
        /// <summary>One action in the list with its keyboard keys.</summary>
        [Serializable]
        public class ActionRow
        {
            [Tooltip("Name shown in the row.")]
            public string label;
            [Tooltip("Action in the Kart map of the controls asset.")]
            public string action;
            [Tooltip("Side of the steering axis, negative or positive. Leave empty for normal actions.")]
            public string part;

            public ActionRow(string label, string action, string part = "")
            {
                this.label = label;
                this.action = action;
                this.part = part;
            }
        }

        const string KeyboardGroup = "Keyboard";
        const string ActionMap = "Kart";
        const int SlotsPerRow = 2;

        [SerializeField, Tooltip("Input asset with the gameplay actions. Each listed action needs two keyboard bindings, and one with an empty path is a free slot.")]
        InputActionAsset controls;
        [SerializeField, Tooltip("Row of one action (Templates/ControlRow.uxml).")]
        VisualTreeAsset rowTemplate;
        [SerializeField, Tooltip("Listed actions from top to bottom.")]
        ActionRow[] rows =
        {
            new("Steer left", "Steer", "negative"),
            new("Steer right", "Steer", "positive"),
            new("Throttle", "Throttle"),
            new("Brake", "Brake"),
            new("Fire", "Fire"),
            new("Look back", "LookBack"),
            new("Horn", "Horn"),
            new("Respawn", "Respawn"),
            new("Pause", "Pause"),
            new("Camera", "Camera"),
            new("Headlights", "Headlights"),
        };
        [SerializeField, Tooltip("Text of a key slot while it waits for a key.")]
        string listeningText = "Press a key…";
        [SerializeField, Tooltip("Text of a key slot without a key.")]
        string emptyText = "—";
        [SerializeField, Tooltip("Added before the names of numpad keys that the keyboard layout names like the main keys.")]
        string numpadPrefix = "Num ";
        [SerializeField, Tooltip("Seconds after a key was set in which menu keys are ignored.")]
        float menuKeyCooldown = 0.3f;
        [SerializeField, Tooltip("Question when resetting the keys and the text of its button.")]
        string resetQuestion = "Reset every key to its default?", resetText = "Reset";

        sealed class Slot
        {
            public ActionRow row;
            public InputAction action;
            public int binding;
            public Button button;
        }

        readonly List<Slot> slots = new();
        InputActionAsset actions;
        InputActionRebindingExtensions.RebindingOperation rebind;
        float rebindEnd = float.NegativeInfinity;

        void Reset() => showcaseVisible = false;

        bool CapturingKeys => rebind != null || Time.unscaledTime < rebindEnd + menuKeyCooldown;

        protected override void Bind()
        {
            slots.Clear();
            actions = Instantiate(controls);
            actions.LoadBindingOverridesFromJson(Settings.keyBindings);
            FillRows(actions.FindActionMap(ActionMap, true));
            RefreshSlots();
            OnClick("reset", () => ConfirmPrompt.Show(Q<Button>("reset"), resetQuestion, resetText, ResetToDefaults));
            RegisterCaptureGuards();
        }

        protected override void Unbind()
        {
            base.Unbind();
            StopRebind();
            slots.Clear();
            if (actions != null) Destroy(actions);
            actions = null;
        }

        void FillRows(InputActionMap map)
        {
            var list = Q<VisualElement>("ctl-list");
            list.Clear();
            var index = 0;
            foreach (var r in rows)
            {
                var action = map.FindAction(r.action);
                if (action == null)
                {
                    Debug.LogWarning($"[Controls] No action '{r.action}' in {controls.name}.", this);
                    continue;
                }
                if (!AddRow(list, r, action, index++ % 2 == 1)) break;
            }
        }

        bool AddRow(VisualElement list, ActionRow r, InputAction action, bool alt)
        {
            var row = UiTree.Spawn<VisualElement>(rowTemplate, list);
            if (row == null) return false;
            row.EnableInClassList("alt", alt);
            row.SetText("ctl-action", r.label);
            var bindings = KeyboardBindings(action, r.part);
            for (var k = 0; k < SlotsPerRow; k++)
            {
                var button = row.Q<Button>($"ctl-key-{k}");
                if (button == null) continue;
                if (k >= bindings.Count)
                {
                    button.SetVisible(false);
                    continue;
                }
                var slot = new Slot { row = r, action = action, binding = bindings[k], button = button };
                slots.Add(slot);
                button.clicked += () => StartRebind(slot);
            }
            return true;
        }

        void RegisterCaptureGuards()
        {
            Root.RegisterCallback<KeyDownEvent>(SwallowWhileCapturing, TrickleDown.TrickleDown);
            Root.RegisterCallback<NavigationCancelEvent>(SwallowWhileCapturing, TrickleDown.TrickleDown);
            Root.RegisterCallback<NavigationSubmitEvent>(SwallowWhileCapturing, TrickleDown.TrickleDown);
            Root.RegisterCallback<NavigationMoveEvent>(SwallowWhileCapturing, TrickleDown.TrickleDown);
        }

        /// <summary>Has to run on the way down at the root, before the menu screen handles cancel.</summary>
        void SwallowWhileCapturing(EventBase e)
        {
            if (CapturingKeys) e.StopImmediatePropagation();
        }

        static List<int> KeyboardBindings(InputAction action, string part)
        {
            var result = new List<int>();
            var bindings = action.bindings;
            for (var i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || b.groups == null || !b.groups.Contains(KeyboardGroup)) continue;
                var wanted = string.IsNullOrEmpty(part)
                    ? !b.isPartOfComposite
                    : b.isPartOfComposite && string.Equals(b.name, part, StringComparison.OrdinalIgnoreCase);
                if (wanted) result.Add(i);
            }
            return result;
        }

        void StartRebind(Slot slot)
        {
            if (CapturingKeys && rebind == null) return;
            Click();
            StopRebind();
            var oldPath = slot.action.bindings[slot.binding].effectivePath;
            slot.button.text = listeningText;
            slot.button.AddToClassList("listening");
            rebind = slot.action.PerformInteractiveRebinding(slot.binding)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnComplete(op =>
                {
                    if (op != rebind) return;
                    FinishRebind(op);
                    ResolveConflicts(slot, oldPath);
                    Save();
                })
                .OnCancel(FinishRebind)
                .Start();
        }

        void FinishRebind(InputActionRebindingExtensions.RebindingOperation op)
        {
            if (op != rebind) return;
            op.Dispose();
            rebind = null;
            rebindEnd = Time.unscaledTime;
            RefreshSlots();
        }

        void StopRebind()
        {
            if (rebind == null) return;
            var op = rebind;
            rebind = null;
            op.Cancel();
            op.Dispose();
            RefreshSlots();
        }

        void ResolveConflicts(Slot slot, string oldPath)
        {
            var newPath = slot.action.bindings[slot.binding].effectivePath;
            SetPath(slot, newPath);
            foreach (var other in slots)
            {
                if (other == slot) continue;
                var path = other.action.bindings[other.binding].effectivePath;
                if (SameKey(path, newPath)) SetPath(other, SameKey(oldPath, newPath) ? "" : oldPath ?? "");
            }
            RefreshSlots();
        }

        static void SetPath(Slot slot, string path)
        {
            var binding = slot.action.bindings[slot.binding];
            if (string.Equals(binding.path ?? "", path ?? "", StringComparison.OrdinalIgnoreCase)) slot.action.RemoveBindingOverride(slot.binding);
            else slot.action.ApplyBindingOverride(slot.binding, path ?? "");
        }

        static bool SameKey(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            var ka = InputSystem.FindControl(a);
            var kb = InputSystem.FindControl(b);
            if (ka == null || kb == null) return false;
            return ka == kb || EitherSide(ka, kb) || EitherSide(kb, ka);
        }

        static bool EitherSide(InputControl modifier, InputControl key)
        {
            if (modifier.device is not Keyboard k) return false;
            return modifier == k.shiftKey && (key == k.leftShiftKey || key == k.rightShiftKey)
                || modifier == k.ctrlKey && (key == k.leftCtrlKey || key == k.rightCtrlKey)
                || modifier == k.altKey && (key == k.leftAltKey || key == k.rightAltKey);
        }

        void ResetToDefaults()
        {
            StopRebind();
            actions.RemoveAllBindingOverrides();
            Save();
            RefreshSlots();
        }

        void Save()
        {
            Settings.keyBindings = actions.SaveBindingOverridesAsJson();
            GameRoot.Instance.SaveSettings();
        }

        void RefreshSlots()
        {
            foreach (var s in slots)
            {
                var text = s.action.GetBindingDisplayString(s.binding);
                var empty = string.IsNullOrEmpty(text);
                if (!empty && IsNumpad(s) && !text.StartsWith(numpadPrefix.Trim(), StringComparison.OrdinalIgnoreCase))
                    text = numpadPrefix + text;
                s.button.text = empty ? emptyText : text;
                s.button.EnableInClassList("empty", empty);
                s.button.RemoveFromClassList("listening");
            }
        }

        static bool IsNumpad(Slot s) => s.action.bindings[s.binding].effectivePath.Contains("/numpad", StringComparison.OrdinalIgnoreCase);
    }
}

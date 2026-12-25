using System.Collections.Generic;
using MHK.Core;
using MHK.Input;
using MHK.Karts;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// On-screen touch controls built from the player's layout. Sliding from the look back button onto the item button uses
    /// the item to the rear.
    /// </summary>
    public class TouchControls : RaceLayer
    {
        sealed class Control
        {
            public TouchControlElement element;
            public readonly HashSet<int> pointers = new();
            public Vector2 stick;
            public float wheelDegrees, fingerDegrees;
            public bool fingerAngleKnown;
            public bool Pressed => pointers.Count > 0;
            public TouchControlType Type => element.Setup.type;
            public bool Analog => Type is TouchControlType.Joystick or TouchControlType.Wheel;
        }

        [SerializeField, Tooltip("Local player that the controls drive.")]
        int playerIndex;
        [SerializeField, Tooltip("Degrees the steering wheel turns either way to reach full lock.")]
        float wheelLockDegrees = 90f;
        [SerializeField, Tooltip("How far the joystick knob moves from the centre, as a share of the joystick's size.")]
        float stickTravel = 0.3f;
        [SerializeField, Tooltip("Distance from the wheel's centre, as a share of its size, within which the finger does not turn it.")]
        float wheelHubShare = 0.12f;
        [SerializeField, Tooltip("Seconds after a touch in which mouse and pen presses are ignored. Some platforms also send every touch as a mouse press.")]
        float touchEchoSeconds = 0.5f;

        readonly List<Control> controls = new();
        float lastTouchTime = float.NegativeInfinity;
        Kart own;
        bool respawnShown;

        protected override bool InsetBySafeArea => true;

        protected override void Bind()
        {
            controls.Clear();
            own = null;
            respawnShown = true;
            var root = Q<VisualElement>("touch");
            root.Clear();
            var replay = Race.Session != null && Race.Session.IsReplay;
            var layout = Settings.uiLayout.Controls;
            for (var i = 0; i < layout.Count; i++)
            {
                if (layout[i] == null || (replay && !InReplay(layout[i].type))) continue;
                var c = new Control { element = new TouchControlElement(layout[i]) };
                root.Add(c.element);
                Wire(c);
                controls.Add(c);
            }
            VirtualKartInput.Clear(playerIndex);
        }

        protected override void Unbind() => Release();

        static bool InReplay(TouchControlType type) => type is TouchControlType.Pause or TouchControlType.Camera;

        void Update()
        {
            if (!IsBound || Race == null) return;
            if (own == null) own = OwnKart();
            var available = own != null && own.RespawnAvailable;
            if (available == respawnShown) return;
            respawnShown = available;
            for (var i = 0; i < controls.Count; i++)
                if (controls[i].Type == TouchControlType.Respawn)
                    controls[i].element.EnableInClassList(TouchControlElement.UnavailableClass, !available);
        }

        Kart OwnKart()
        {
            var karts = Race.Karts;
            for (var i = 0; i < karts.Count; i++)
            {
                var setup = karts[i].Setup;
                if (setup != null && setup.isHuman && !karts[i].IsRemote && Mathf.Max(0, setup.playerIndex) == playerIndex) return karts[i];
            }
            return null;
        }

        void Wire(Control c)
        {
            var e = c.element;
            e.RegisterCallback<PointerDownEvent>(ev => OnDown(c, ev.pointerId, ev.localPosition));
            e.RegisterCallback<PointerMoveEvent>(ev =>
            {
                if (!c.pointers.Contains(ev.pointerId)) return;
                if (c.Type == TouchControlType.LookBack) SlideOverItems(ev.pointerId, ev.position);
                else if (c.Analog)
                {
                    Track(c, ev.localPosition);
                    Apply();
                }
            });
            e.RegisterCallback<PointerUpEvent>(ev => OnRelease(c, ev.pointerId));
            e.RegisterCallback<PointerCancelEvent>(ev => OnRelease(c, ev.pointerId));
            e.RegisterCallback<PointerCaptureOutEvent>(ev => OnRelease(c, ev.pointerId));
        }

        void OnDown(Control c, int pointerId, Vector2 local)
        {
            if (IsEcho(pointerId)) return;
            if (c.Analog && c.Pressed) return;
            var first = !c.Pressed;
            c.pointers.Add(pointerId);
            c.element.CapturePointer(pointerId);
            c.element.AddToClassList(TouchControlElement.PressedClass);
            if (first && c.Type == TouchControlType.Pause) Race.SetPaused(!Race.Paused);
            else if (first && c.Type == TouchControlType.Camera) VirtualKartInput.PressCamera(playerIndex);
            else if (first && c.Type == TouchControlType.Headlights) VirtualKartInput.PressHeadlights(playerIndex);
            if (c.Analog)
            {
                c.fingerAngleKnown = false;
                Track(c, local);
            }
            Apply();
        }

        void SlideOverItems(int pointerId, Vector2 panelPosition)
        {
            for (var i = 0; i < controls.Count; i++)
            {
                var item = controls[i];
                if (item.Type != TouchControlType.Item) continue;
                var over = item.element.ContainsPoint(item.element.WorldToLocal(panelPosition));
                if (over == item.pointers.Contains(pointerId)) continue;
                if (!over) OnRelease(item, pointerId);
                else
                {
                    item.pointers.Add(pointerId);
                    item.element.AddToClassList(TouchControlElement.PressedClass);
                    Apply();
                }
            }
        }

        /// <summary>
        /// True for a mouse or pen press that copies a touch. Some platforms send both, which would press a control twice.
        /// </summary>
        bool IsEcho(int pointerId)
        {
            var now = Time.unscaledTime;
            if (IsTouch(pointerId))
            {
                lastTouchTime = now;
                return false;
            }
            if (now - lastTouchTime < touchEchoSeconds) return true;
            for (var i = 0; i < controls.Count; i++)
                foreach (var id in controls[i].pointers)
                    if (IsTouch(id)) return true;
            return false;
        }

        static bool IsTouch(int pointerId) =>
            pointerId >= PointerId.touchPointerIdBase && pointerId < PointerId.touchPointerIdBase + PointerId.touchPointerCount;

        void OnRelease(Control c, int pointerId)
        {
            if (!c.pointers.Remove(pointerId)) return;
            if (c.Type == TouchControlType.LookBack)
                for (var i = 0; i < controls.Count; i++)
                    if (controls[i].Type == TouchControlType.Item) OnRelease(controls[i], pointerId);
            if (IsTouch(pointerId)) lastTouchTime = Time.unscaledTime;
            if (c.element.HasPointerCapture(pointerId)) c.element.ReleasePointer(pointerId);
            if (!c.Pressed) Reset(c);
            Apply();
        }

        static void Reset(Control c)
        {
            c.pointers.Clear();
            c.element.RemoveFromClassList(TouchControlElement.PressedClass);
            c.stick = Vector2.zero;
            c.wheelDegrees = 0f;
            c.element.ShowStick(Vector2.zero);
            c.element.ShowWheel(0f);
        }

        void Track(Control c, Vector2 local)
        {
            var size = c.element.layout.width;
            if (float.IsNaN(size) || size <= 0f) size = c.element.Size;
            var fromCentre = local - new Vector2(size * 0.5f, size * 0.5f);
            if (c.Type == TouchControlType.Joystick) TrackStick(c, fromCentre, size * stickTravel);
            else TrackWheel(c, fromCentre, size * wheelHubShare);
        }

        void TrackStick(Control c, Vector2 fromCentre, float travel)
        {
            var knob = Vector2.ClampMagnitude(fromCentre, travel);
            c.element.ShowStick(knob);
            var deadZone = c.element.Setup.deadZone;
            c.stick = new Vector2(DeadZone(knob.x / travel, deadZone), DeadZone(-knob.y / travel, deadZone));
        }

        void TrackWheel(Control c, Vector2 fromCentre, float hub)
        {
            if (fromCentre.sqrMagnitude < hub * hub) return;
            var degrees = Mathf.Atan2(fromCentre.y, fromCentre.x) * Mathf.Rad2Deg;
            if (c.fingerAngleKnown)
                c.wheelDegrees = Mathf.Clamp(c.wheelDegrees + Mathf.DeltaAngle(c.fingerDegrees, degrees), -wheelLockDegrees, wheelLockDegrees);
            c.fingerDegrees = degrees;
            c.fingerAngleKnown = true;
            c.element.ShowWheel(c.wheelDegrees);
        }

        static float DeadZone(float value, float deadZone)
        {
            var size = Mathf.Abs(value);
            if (size <= deadZone) return 0f;
            return Mathf.Sign(value) * Mathf.Min(1f, (size - deadZone) / Mathf.Max(0.01f, 1f - deadZone));
        }

        void Apply()
        {
            ref var v = ref VirtualKartInput.ForPlayer(playerIndex);
            v = default;
            var analog = false;
            var wish = 0f;
            for (var i = 0; i < controls.Count; i++)
            {
                var c = controls[i];
                if (!c.Pressed) continue;
                switch (c.Type)
                {
                    case TouchControlType.SteerLeft: v.steer -= 1f; break;
                    case TouchControlType.SteerRight: v.steer += 1f; break;
                    case TouchControlType.Throttle: v.throttle = 1f; break;
                    case TouchControlType.Brake: v.brake = 1f; break;
                    case TouchControlType.Item: v.fire = true; break;
                    case TouchControlType.LookBack: v.lookBack = true; break;
                    case TouchControlType.Horn: v.horn = true; break;
                    case TouchControlType.Respawn: v.respawn = true; break;
                    case TouchControlType.Joystick:
                        analog = true;
                        wish += c.stick.x;
                        if (c.stick.y > 0f) v.throttle = 1f;
                        else if (c.stick.y < 0f) v.brake = 1f;
                        break;
                    case TouchControlType.Wheel:
                        analog = true;
                        wish += DeadZone(c.wheelDegrees / wheelLockDegrees, c.element.Setup.deadZone);
                        break;
                }
            }
            v.steer = Mathf.Clamp(v.steer, -1f, 1f);
            VirtualKartInput.SetSteerWish(playerIndex, analog ? wish : null);
        }

        void Release()
        {
            for (var i = 0; i < controls.Count; i++) Reset(controls[i]);
            VirtualKartInput.Clear(playerIndex);
        }
    }
}

using System;
using MHK.Core;
using MHK.Karts;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace MHK.Input
{
    /// <summary>Turns the keys, gamepad and touch controls of one player into kart input.</summary>
    public sealed class PlayerKartDriver : IKartDriver, IDisposable
    {
        readonly InputActionAsset actions;
        readonly InputAction steer, throttle, brake, fire, lookBack, horn, respawn, headlights;
        readonly int playerIndex;
        readonly float steeringSign;
        bool fireHeldSinceCountdown;

        public InputAction Pause { get; }
        public InputAction Camera { get; }

        /// <summary>
        /// Works on its own copy of the actions. The rebinds have to be loaded again, because the copy does not
        /// include them.
        /// </summary>
        public PlayerKartDriver(InputActionAsset template, int playerIndex, bool mirror)
        {
            this.playerIndex = playerIndex;
            steeringSign = mirror ? -1f : 1f;
            actions = Object.Instantiate(template);
            actions.LoadBindingOverridesFromJson(GameRoot.Instance.Settings.keyBindings);
            var map = actions.FindActionMap(ProjectActions.KartMap, true);
            steer = map.FindAction("Steer", true);
            throttle = map.FindAction("Throttle", true);
            brake = map.FindAction("Brake", true);
            fire = map.FindAction("Fire", true);
            lookBack = map.FindAction("LookBack", true);
            horn = map.FindAction("Horn", true);
            respawn = map.FindAction("Respawn", true);
            Pause = map.FindAction("Pause", true);
            Camera = map.FindAction("Camera", true);
            headlights = map.FindAction("Headlights", true);
            map.Enable();
            ProjectActions.DisableTextComposition();
        }

        public void Dispose()
        {
            actions.Disable();
            Object.Destroy(actions);
        }

        /// <summary>Clears the old rebinds first, because keys reset to their default are missing from the saved ones.</summary>
        public void ReloadBindings()
        {
            actions.RemoveAllBindingOverrides();
            actions.LoadBindingOverridesFromJson(GameRoot.Instance.Settings.keyBindings);
        }

        /// <summary>Clears the touch press.</summary>
        public bool CameraPressed() => VirtualKartInput.TakeCameraPress(playerIndex) | Camera.WasPressedThisFrame();

        /// <summary>
        /// Clears the touch press. Call it once per frame and keep it out of UpdateInput, which also runs as a probe.
        /// </summary>
        public bool HeadlightsPressed() => VirtualKartInput.TakeHeadlightsPress(playerIndex) | headlights.WasPressedThisFrame();

        /// <summary>The kart is null when watching a replay.</summary>
        public void UpdateInput(Kart kart, ref KartInput input)
        {
            var v = VirtualKartInput.ForPlayer(playerIndex);
            var steering = (steer.ReadValue<float>() + v.steer) * steeringSign;
            if (VirtualKartInput.TryGetSteerWish(playerIndex, out var wish))
            {
                wish *= steeringSign;
                steering += kart != null ? AnalogSteerKey(kart, wish) : wish;
            }
            input.steer = Mathf.Clamp(steering, -1f, 1f);
            input.brake = Mathf.Clamp01(brake.ReadValue<float>() + v.brake);
            var autoAccelerate = GameRoot.Instance.Settings.AutoAccelerateActive;
            var beforeGo = kart != null && !kart.ControlsEnabled;
            var fireHeld = fire.IsPressed() || v.fire;
            var fireAsThrottle = autoAccelerate && beforeGo && fireHeld;
            input.throttle = kart != null && kart.ControlsEnabled && input.brake <= 0f && autoAccelerate
                ? 1f
                : Mathf.Clamp01(throttle.ReadValue<float>() + v.throttle + (fireAsThrottle ? 1f : 0f));
            if (!fireHeld) fireHeldSinceCountdown = false;
            else if (fireAsThrottle) fireHeldSinceCountdown = true;
            input.fire = fireHeld && !fireHeldSinceCountdown;
            input.lookBack = lookBack.IsPressed() || v.lookBack;
            input.horn = horn.IsPressed() || v.horn;
            input.respawn = respawn.IsPressed() || v.respawn;
        }

        /// <summary>Karts steer with keys, so this picks the key that brings the wheel closest to the touch steering.</summary>
        static float AnalogSteerKey(Kart kart, float wish)
        {
            var physics = kart.Physics;
            var p = physics.Profile;
            if (p == null || p.maxSteeringAngle <= 0f) return 0f;
            var wheel = kart.Effects.SteeringInverted ? -physics.SteerCommand01 : physics.SteerCommand01;
            var dt = Time.fixedDeltaTime;
            var press = dt * p.steeringSpeed / p.maxSteeringAngle;
            var release = Mathf.Abs(Mathf.MoveTowards(wheel, 0f, dt * p.steeringRestSpeed / p.maxSteeringAngle) - wish);
            var right = Mathf.Abs(Mathf.Min(1f, wheel + press) - wish);
            var left = Mathf.Abs(Mathf.Max(-1f, wheel - press) - wish);
            if (release <= right && release <= left) return 0f;
            return right < left ? 1f : -1f;
        }
    }
}

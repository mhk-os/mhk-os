using System;
using MHK.Core;
using MHK.Karts;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace MHK.Input
{
    /// <summary>
    /// Human driver: reads the Kart map of a per-player copy of the controls (with the saved rebinds,
    /// <see cref="UserSettings.keyBindings"/>) and merges the on-screen touch controls. Analog touch steering
    /// (joystick, wheel) is turned into steering key presses that hold the wished share of full lock. With
    /// <see cref="UserSettings.AutoAccelerateActive"/> the throttle is held while the brake is released, and before GO
    /// the item button is the power start press (the touch layout may have no throttle button).
    /// </summary>
    public sealed class PlayerKartDriver : IKartDriver, IDisposable
    {
        readonly InputActionAsset actions;
        readonly InputAction steer, throttle, brake, fire, lookBack, horn, respawn, headlights;
        readonly int playerIndex;
        readonly float steeringSign;
        // Fire pressed before GO as the auto-accelerate power start press: no item use until it is released.
        bool fireHeldSinceCountdown;

        public InputAction Pause { get; }
        /// <summary>Cycles the race camera view (<see cref="Cameras.ChaseCamera.CycleView"/>).</summary>
        public InputAction Camera { get; }

        /// <summary>Copies <paramref name="template"/> (the project-wide MHKControls) for player <paramref name="playerIndex"/> and enables its Kart map.</summary>
        public PlayerKartDriver(InputActionAsset template, int playerIndex, bool mirror)
        {
            this.playerIndex = playerIndex;
            steeringSign = mirror ? -1f : 1f;
            actions = Object.Instantiate(template);
            // Binding overrides are not serialized, so the copy gets the rebinds itself.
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

        /// <summary>Reloads the saved rebinds (<see cref="UserSettings.keyBindings"/>) after the pause menu's options changed them.</summary>
        public void ReloadBindings()
        {
            // Cleared first: keys reset to their defaults have no override left in the JSON.
            actions.RemoveAllBindingOverrides();
            actions.LoadBindingOverridesFromJson(GameRoot.Instance.Settings.keyBindings);
        }

        /// <summary>The Camera key or the touch camera button was pressed (consumes the touch press).</summary>
        public bool CameraPressed() => VirtualKartInput.TakeCameraPress(playerIndex) | Camera.WasPressedThisFrame();

        /// <summary>
        /// The Headlights key or the touch headlights button was pressed (consumes the touch press). Polled once per frame
        /// by the kart (<see cref="Kart.SetHeadlights"/>), not in <see cref="UpdateInput"/>, which also runs as a probe.
        /// </summary>
        public bool HeadlightsPressed() => VirtualKartInput.TakeHeadlightsPress(playerIndex) | headlights.WasPressedThisFrame();

        /// <summary>Reads this player's keys and touch controls. <paramref name="kart"/> is null for a viewer without a kart (replays).</summary>
        public void UpdateInput(Kart kart, ref KartInput input)
        {
            var v = VirtualKartInput.ForPlayer(playerIndex);
            var steering = (steer.ReadValue<float>() + v.steer) * steeringSign;
            if (VirtualKartInput.TryGetSteerWish(playerIndex, out var wish))
            {
                // Mirror the target before comparing it with the kart's physical wheel angle.
                wish *= steeringSign;
                steering += kart != null ? AnalogSteerKey(kart, wish) : wish;
            }
            input.steer = Mathf.Clamp(steering, -1f, 1f);
            input.brake = Mathf.Clamp01(brake.ReadValue<float>() + v.brake);
            // Throttle wins over brake in the pedal model, so auto-accelerate lets go while braking (and reversing).
            // Not before GO: countdown presses stay the player's own power start attempt, and fire counts as one (items
            // cannot be used then; Kart.FilterInput). Read live: the pause menu's options can change it mid-race.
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

        // MHK2 steers with keys, so analog touch steering picks each tick the key (right, left or none) that leaves the
        // commanded wheel closest to the wish. Compared in input space: inverted steering mirrors the wheel.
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

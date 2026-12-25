using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>What a touch control does. Saved as numbers, so only add new values at the end.</summary>
    public enum TouchControlType { Throttle, Brake, SteerLeft, SteerRight, Item, LookBack, Camera, Respawn, Pause, Horn, Joystick, Wheel, Headlights }

    /// <summary>Parts of the race HUD. Saved as numbers, so only add new values at the end.</summary>
    public enum HudElementType
    {
        Position, Item, Lap, Time, BestLap, Split, Health, Speedometer, Minimap, Replay, Countdown, FinalLap, WrongWay, Messages,
        HitsDealt, HitsTaken,
    }

    /// <summary>Position and look of one touch control.</summary>
    [Serializable]
    public class TouchControlSetup
    {
        public TouchControlType type;
        [Tooltip("Screen corner the control stays near. X is 0 for left and 1 for right, Y is 0 for top and 1 for bottom.")]
        public Vector2 anchor;
        [Tooltip("Distance from the corner to the centre of the control, in pixels of a 1920x1080 layout. Y points down.")]
        public Vector2 offset;
        [Tooltip("Size compared to the default.")]
        public float scale = 1f;
        [Tooltip("0 is invisible and 1 is fully visible. An invisible control still works.")]
        public float opacity = 1f;
        [Tooltip("Draws the control. A hidden control still works.")]
        public bool visible = true;
        [Tooltip("Part of the joystick or wheel travel around the centre that is ignored.")]
        public float deadZone = UiLayoutSettings.DefaultDeadZone;

        /// <summary>Opacity in races.</summary>
        public float ShownOpacity => visible ? Mathf.Clamp01(opacity) : 0f;

        public TouchControlSetup Clone() => (TouchControlSetup)MemberwiseClone();
    }

    /// <summary>Position and look of one part of the race HUD.</summary>
    [Serializable]
    public class HudElementSetup
    {
        public HudElementType type;
        [Tooltip("Puts the element on the race screen.")]
        public bool shown = true;
        [Tooltip("Draws the element in races. A hidden element keeps its place in the layout editor.")]
        public bool visible = true;
        [Tooltip("Uses Anchor and Offset. When off the element stays at its default place.")]
        public bool placed;
        [Tooltip("Point of the screen, and of the element, that the offset is measured between. X runs from 0 at the " +
                 "left to 1 at the right, Y from 0 at the top to 1 at the bottom.")]
        public Vector2 anchor;
        [Tooltip("Distance between the two anchor points in pixels of a 1920x1080 layout. Y points down.")]
        public Vector2 offset;
        [Tooltip("Size compared to the default.")]
        public Vector2 scale = Vector2.one;
        [Tooltip("0 is invisible and 1 is fully visible.")]
        public float opacity = 1f;

        /// <summary>Whether races show it.</summary>
        public bool Drawn => shown && visible && opacity > 0f;

        public HudElementSetup Clone() => (HudElementSetup)MemberwiseClone();
    }

    /// <summary>The player's layout of the race screen. The default layout applies until the player saves one.</summary>
    [Serializable]
    public class UiLayoutSettings
    {
        public const float MinScale = 0.5f, MaxScale = 2f;
        public const float DefaultDeadZone = 0.15f, MaxDeadZone = 0.6f;
        const int CurrentVersion = 1;
        const float LegacyMinimapOff = 0.05f;
        const float DesktopSpeedometerScale = 0.75f;

        [Tooltip("Format of the saved layout. 0 is the old touch layout.")]
        public int version;
        [Tooltip("On once the player has saved a layout.")]
        public bool custom;
        [Tooltip("Saved HUD elements. Missing ones use the default layout.")]
        public List<HudElementSetup> hud = new();
        [Tooltip("Saved touch controls.")]
        public List<TouchControlSetup> controls = new();

        /// <summary>Old settings that <see cref="Upgrade"/> reads.</summary>
        [Serializable]
        public class Legacy
        {
            [Serializable]
            public class TouchLayout
            {
                public bool custom;
                public List<TouchControlSetup> controls = new();
            }

            public TouchLayout touchLayout = new();
            public float minimapScale = 1f;
        }

        public IReadOnlyList<TouchControlSetup> Controls => custom ? controls : DefaultControls;

        public bool NeedsUpgrade => version < CurrentVersion;

        /// <summary>Never null. Falls back to the default layout.</summary>
        public HudElementSetup Hud(HudElementType type, bool touch)
        {
            if (custom)
                for (var i = 0; i < hud.Count; i++)
                    if (hud[i] != null && hud[i].type == type) return hud[i];
            return (touch ? DefaultTouchHud : DefaultHud)[(int)type];
        }

        /// <summary>Copies the layout in use, one entry per element type.</summary>
        public List<HudElementSetup> CopyHud(bool touch)
        {
            var copy = new List<HudElementSetup>(HudTypes.Length);
            for (var i = 0; i < HudTypes.Length; i++) copy.Add(Hud(HudTypes[i], touch).Clone());
            return copy;
        }

        /// <summary>Stores copies of both layouts.</summary>
        public void Save(IReadOnlyList<HudElementSetup> hudLayout, IReadOnlyList<TouchControlSetup> touchLayout)
        {
            hud = new List<HudElementSetup>(hudLayout.Count);
            for (var i = 0; i < hudLayout.Count; i++)
                if (hudLayout[i] != null) hud.Add(hudLayout[i].Clone());
            controls = Copy(touchLayout);
            custom = true;
        }

        public void Reset()
        {
            hud = new List<HudElementSetup>();
            controls = new List<TouchControlSetup>();
            custom = false;
        }

        /// <summary>Takes over the touch layout and minimap size from older settings.</summary>
        public void Upgrade(Legacy old)
        {
            if (!NeedsUpgrade) return;
            version = CurrentVersion;
            if (custom || old == null) return;
            var minimap = old.minimapScale;
            var touch = old.touchLayout != null && old.touchLayout.custom;
            if (!touch && Mathf.Approximately(minimap, 1f)) return;
            var hudLayout = StylesheetHud();
            var map = hudLayout[(int)HudElementType.Minimap];
            if (minimap < LegacyMinimapOff) map.visible = false;
            else map.scale = Vector2.one * Mathf.Clamp(minimap, MinScale, MaxScale);
            Save(hudLayout, touch ? old.touchLayout.controls : DefaultControls);
        }

        /// <summary>Deep copy.</summary>
        public static List<TouchControlSetup> Copy(IReadOnlyList<TouchControlSetup> layout)
        {
            var copy = new List<TouchControlSetup>(layout.Count);
            for (var i = 0; i < layout.Count; i++)
                if (layout[i] != null) copy.Add(layout[i].Clone());
            return copy;
        }

        public static readonly HudElementType[] HudTypes = (HudElementType[])Enum.GetValues(typeof(HudElementType));

        /// <summary>Layout without touch controls, indexed by <see cref="HudElementType"/>.</summary>
        public static readonly IReadOnlyList<HudElementSetup> DefaultHud = DesktopHud();

        /// <summary>Layout with touch controls, indexed by <see cref="HudElementType"/>.</summary>
        public static readonly IReadOnlyList<HudElementSetup> DefaultTouchHud = TouchHud();

        /// <summary>The throttle is hidden because touch players accelerate automatically.</summary>
        public static readonly IReadOnlyList<TouchControlSetup> DefaultControls = new[]
        {
            Control(TouchControlType.SteerLeft, 0f, 1f, 159.50693f, -409.4519f, 2f),
            Control(TouchControlType.SteerRight, 1f, 1f, -160f, -409.4519f, 2f),
            Control(TouchControlType.Throttle, 1f, 1f, -404.70178f, -354.1537f, 1.2626904f, false),
            Control(TouchControlType.Brake, 1f, 1f, -138.21033f, -122.14563f, 2f),
            Control(TouchControlType.Item, 1f, 1f, -402.6156f, -122.14563f, 1.5737858f),
            Control(TouchControlType.LookBack, 1f, 1f, -671.8275f, -122.14563f, 2f),
            Control(TouchControlType.Pause, 1f, 0f, -298.87646f, 69.12358f, 1.2528087f),
            Control(TouchControlType.Camera, 1f, 0f, -464.98877f, 69.6608f, 1.2650182f),
            Control(TouchControlType.Respawn, 1f, 0f, -591.9989f, 69.998825f, 1.2727005f),
        };

        static HudElementSetup[] StylesheetHud() => Array.ConvertAll(HudTypes, t => new HudElementSetup { type = t });

        static HudElementSetup[] DesktopHud()
        {
            var layout = StylesheetHud();
            layout[(int)HudElementType.Speedometer].scale = Vector2.one * DesktopSpeedometerScale;
            return layout;
        }

        static HudElementSetup[] TouchHud()
        {
            var layout = StylesheetHud();
            Place(layout, HudElementType.Position, 0f, 0f, 195.85988f, 22.971222f);
            Place(layout, HudElementType.BestLap, 1f, 0f, -28.210327f, 140.24536f);
            Place(layout, HudElementType.Split, 1f, 0f, -28.210327f, 176.51572f);
            Place(layout, HudElementType.Health, 0.5f, 0f, 0.40301514f, 14.508148f, 1.6883382f);
            Place(layout, HudElementType.Speedometer, 0f, 0f, 21.762222f, 212.78607f);
            Place(layout, HudElementType.Minimap, 0f, 1f, 9.672092f, 0f);
            Place(layout, HudElementType.Replay, 0f, 0f, 21.762222f, 16.523167f);
            return layout;
        }

        static void Place(HudElementSetup[] layout, HudElementType type, float anchorX, float anchorY, float x, float y, float scale = 1f)
        {
            var s = layout[(int)type];
            s.placed = true;
            s.anchor = new Vector2(anchorX, anchorY);
            s.offset = new Vector2(x, y);
            s.scale = Vector2.one * scale;
        }

        static TouchControlSetup Control(TouchControlType type, float anchorX, float anchorY, float x, float y, float scale, bool visible = true) =>
            new() { type = type, anchor = new Vector2(anchorX, anchorY), offset = new Vector2(x, y), scale = scale, visible = visible };
    }
}

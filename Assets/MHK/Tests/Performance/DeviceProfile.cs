using MHK.Attract;
using MHK.Core;

namespace MHK.Tests.Performance
{
    /// <summary>
    /// Limits for the work per frame on a device. They are the same on every machine, so a run on a desktop shows when
    /// a change is too much for a phone.
    /// </summary>
    public readonly struct RenderBudget
    {
        /// <summary>Changes of shader or render state per frame, with shadows included.</summary>
        public readonly int setPassCalls;
        /// <summary>Triangles per frame, with shadows included.</summary>
        public readonly int triangles;
        /// <summary>Largest number of particles alive at once.</summary>
        public readonly int particles;
        /// <summary>Average number of realtime lights that light a pixel during a race.</summary>
        public readonly float lightsPerPixel;
        /// <summary>Longest frame in milliseconds while the title screen shows its background race.</summary>
        public readonly float menuHitchMs;

        public RenderBudget(int setPassCalls, int triangles, int particles, float lightsPerPixel, float menuHitchMs)
        {
            this.setPassCalls = setPassCalls;
            this.triangles = triangles;
            this.particles = particles;
            this.lightsPerPixel = lightsPerPixel;
            this.menuHitchMs = menuHitchMs;
        }
    }

    /// <summary>A type of device the game has to run well on, with the graphics settings it uses.</summary>
    public sealed class DeviceProfile
    {
        public readonly string name;
        /// <summary>Uses the Mobile quality levels.</summary>
        public readonly bool mobile;
        public readonly GraphicsPreset preset;
        /// <summary>Frame rate that the device has to hold.</summary>
        public readonly int fps;
        public readonly RenderResolution resolution;
        public readonly AttractMode attract;
        /// <summary>Karts in the race, including the player.</summary>
        public readonly int karts;
        public readonly RenderBudget budget;

        public DeviceProfile(string name, bool mobile, GraphicsPreset preset, int fps, RenderResolution resolution, AttractMode attract,
            int karts, RenderBudget budget)
        {
            this.name = name;
            this.mobile = mobile;
            this.preset = preset;
            this.fps = fps;
            this.resolution = resolution;
            this.attract = attract;
            this.karts = karts;
            this.budget = budget;
        }

        public float FrameMs => 1000f / fps;

        public GraphicsOptions Graphics()
        {
            var o = new GraphicsOptions { version = GraphicsOptions.CurrentVersion };
            o.SetPreset(preset);
            o.maxFps = fps;
            o.resolution = resolution;
            return o;
        }

        public override string ToString() => name;

        /// <summary>
        /// The limits are about 30 % above the highest values measured on a desktop. Only raise one after measuring on
        /// such a device that it still holds its frame rate.
        /// </summary>
        public static readonly DeviceProfile[] All =
        {
            new("LowEndPhone", true, GraphicsPreset.Low, 30, RenderResolution.P720, AttractMode.Still, 1 + GameSession.DefaultOpponents,
                new RenderBudget(setPassCalls: 110, triangles: 500_000, particles: 500, lightsPerPixel: 2.5f, menuHitchMs: 100f)),
            new("LowEndPc", false, GraphicsPreset.Low, 30, RenderResolution.Auto, AttractMode.Live, 1 + GameSession.DefaultOpponents,
                new RenderBudget(setPassCalls: 110, triangles: 500_000, particles: 500, lightsPerPixel: 2.5f, menuHitchMs: 100f)),
        };
    }
}

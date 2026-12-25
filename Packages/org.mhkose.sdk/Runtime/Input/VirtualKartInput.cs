using MHK.Karts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Input
{
    /// <summary>Input from the on-screen touch controls of each local player.</summary>
    public static partial class VirtualKartInput
    {
        public const int MaxLocalPlayers = 4;

        [AutoStaticsCleanup] static KartInput[] players = new KartInput[MaxLocalPlayers];
        [AutoStaticsCleanup] static float[] steerWishes = new float[MaxLocalPlayers];
        [AutoStaticsCleanup] static bool[] steerWishHeld = new bool[MaxLocalPlayers];
        [AutoStaticsCleanup] static bool[] cameraPresses = new bool[MaxLocalPlayers];
        [AutoStaticsCleanup] static bool[] headlightPresses = new bool[MaxLocalPlayers];

        public static ref KartInput ForPlayer(int index) => ref players[Slot(index)];

        /// <summary>Steering of a held joystick or wheel, from -1 for full left to 1 for full right. Null releases it.</summary>
        public static void SetSteerWish(int index, float? wish)
        {
            var i = Slot(index);
            steerWishHeld[i] = wish.HasValue;
            steerWishes[i] = wish.HasValue ? Mathf.Clamp(wish.Value, -1f, 1f) : 0f;
        }

        /// <summary>Returns false when no joystick or wheel is held.</summary>
        public static bool TryGetSteerWish(int index, out float wish)
        {
            var i = Slot(index);
            wish = steerWishes[i];
            return steerWishHeld[i];
        }

        public static void PressCamera(int index) => cameraPresses[Slot(index)] = true;

        /// <summary>True when the button was pressed since the last call.</summary>
        public static bool TakeCameraPress(int index)
        {
            var i = Slot(index);
            var pressed = cameraPresses[i];
            cameraPresses[i] = false;
            return pressed;
        }

        public static void PressHeadlights(int index) => headlightPresses[Slot(index)] = true;

        /// <summary>True when the button was pressed since the last call.</summary>
        public static bool TakeHeadlightsPress(int index)
        {
            var i = Slot(index);
            var pressed = headlightPresses[i];
            headlightPresses[i] = false;
            return pressed;
        }

        public static void Clear(int index)
        {
            var i = Slot(index);
            players[i] = default;
            steerWishHeld[i] = false;
            steerWishes[i] = 0f;
            cameraPresses[i] = false;
            headlightPresses[i] = false;
        }

        static int Slot(int index) => Mathf.Clamp(index, 0, MaxLocalPlayers - 1);
    }
}

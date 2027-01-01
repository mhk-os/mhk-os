using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Achievements
{
    /// <summary>Counts how long the player has had the game in the foreground.</summary>
    [AddComponentMenu("")]
    public sealed partial class PlaytimeTracker : MonoBehaviour
    {
        const double RecordSeconds = 300;

        [AutoStaticsCleanup] static double unrecorded;

        double last, nextRecord;
        bool counting;

        /// <summary>Includes seconds that aren't recorded yet. It is the account's total once the account is synced.</summary>
        public static long Seconds => Achievements.Counter(AchievementStats.PlaytimeSeconds) + (long)unrecorded;

        static double Now => Time.realtimeSinceStartupAsDouble;

        void OnEnable()
        {
            last = Now;
            nextRecord = last + RecordSeconds;
            counting = Application.isFocused;
        }

        void Update()
        {
            Count();
            if (last >= nextRecord) Record();
        }

        void OnApplicationFocus(bool focused)
        {
            SetCounting(focused);
            if (!focused && !Application.runInBackground) Achievements.SaveIfDirty();
        }

        /// <summary>Saves right away, because a mobile system may close the paused app without a quit event.</summary>
        void OnApplicationPause(bool paused)
        {
            SetCounting(!paused && Application.isFocused);
            if (paused) Achievements.SaveIfDirty();
        }

        void OnApplicationQuit()
        {
            SetCounting(false);
            Achievements.SaveIfDirty();
        }

        void OnDisable() => SetCounting(false);

        void SetCounting(bool on)
        {
            Count();
            if (counting && !on) Record();
            counting = on;
        }

        void Count()
        {
            var now = Now;
            if (counting) unrecorded += now - last;
            last = now;
        }

        void Record()
        {
            nextRecord = last + RecordSeconds;
            var whole = (long)unrecorded;
            if (whole <= 0) return;
            unrecorded -= whole;
            AchievementStats.Add(AchievementStats.PlaytimeSeconds, whole);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MHK.Race
{
    /// <summary>Plays a clip on a track prop in step with the race clock, so it is in the same pose at the same race time in every run and replay.</summary>
    [RequireComponent(typeof(Animator))]
    [AddComponentMenu("MHK/Track/Prop Animator")]
    public partial class PropAnimator : MonoBehaviour
    {
        [Tooltip("Clip to play.")]
        public AnimationClip clip;
        [Tooltip("Track event that starts the clip. Put this component on an object the event switches on. If empty, the clip starts with the race.")]
        public TrackEvent startEvent;
        [Tooltip("Plays the clip once and holds the last pose. Use a clip that does not loop and turn off Randomize Start.")]
        public bool playOnce;
        [Tooltip("Other clips for variety. About half of the props play one of these. Ignored when Bodies is set.")]
        public AnimationClip[] alternates = Array.Empty<AnimationClip>();
        [Tooltip("Playback speed, where 1 is normal.")]
        public float speed = 1f;
        [Tooltip("Plays the clip forwards and then backwards. Use it when the last frame differs from the first.")]
        public bool pingPong;
        [Tooltip("Starts each prop at a different point of the clip, so that copies don't move in sync. Ignored when Bodies is set.")]
        public bool randomizeStart = true;
        [Tooltip("Kinematic rigidbodies that the clip moves. Add every body that karts can touch. Leave empty for a prop that is only for show.")]
        public Rigidbody[] bodies = Array.Empty<Rigidbody>();

        const int AlternateRoll = 0, AlternatePick = 1, StartRoll = 2;

        PlayableGraph graph;
        AnimationClipPlayable playable;
        AnimationClip current;
        uint seed;
        double offset;
        int lastTick;

        bool PhysicsDriven => bodies != null && bodies.Length > 0;

        float ClipTime(double raceSeconds)
        {
            if (startEvent != null) raceSeconds = Math.Max(0, raceSeconds - startEvent.StartSeconds);
            var t = raceSeconds * speed + offset;
            return playOnce ? Mathf.Clamp((float)t, 0, current.length) : RaceClock.Cycle(t, current.length, pingPong);
        }

        void OnEnable()
        {
            seed = RaceClock.Seed(this);
            current = PickClip();
            if (current == null) return;
            var animator = GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            graph = PlayableGraph.Create(name + ".Prop");
            playable = AnimationClipPlayable.Create(graph, current);
            AnimationPlayableOutput.Create(graph, "Prop", animator).SetSourcePlayable(playable);
            if (PhysicsDriven)
            {
                StartPhysicsDriven(animator);
                if (started) RegisterMovingWalls();
            }
            else StartCosmetic();
        }

        AnimationClip PickClip()
        {
            if (PhysicsDriven || alternates.Length == 0 || RaceClock.Value01(seed, AlternateRoll) >= 0.5f) return clip;
            return alternates[Mathf.Min((int)(RaceClock.Value01(seed, AlternatePick) * alternates.Length), alternates.Length - 1)];
        }

        void StartPhysicsDriven(Animator animator)
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            offset = 0.0;
            lastTick = int.MinValue;
            Evaluate(RaceClock.Seconds);
            PlaceBodies();
        }

        void StartCosmetic()
        {
            playable.SetSpeed(0f);
            offset = randomizeStart ? RaceClock.Value01(seed, StartRoll) * current.length * (pingPong ? 2.0 : 1.0) : 0.0;
            playable.SetTime(ClipTime(RaceClock.RenderSeconds));
            graph.Play();
        }

        void Evaluate(double raceSeconds)
        {
            playable.SetTime(ClipTime(raceSeconds));
            graph.Evaluate();
        }

        void FixedUpdate()
        {
            if (!PhysicsDriven || !graph.IsValid() || current == null) return;
            var running = RaceClock.Running;
            var ticks = RaceClock.Ticks;
            if (running && ticks != lastTick + 1)
            {
                Evaluate(RaceClock.SecondsAt(ticks - 1));
                PlaceBodies();
            }
            Evaluate(RaceClock.Seconds);
            FollowBodies();
            lastTick = running ? ticks : int.MinValue;
        }

        void PlaceBodies()
        {
            foreach (var b in bodies)
            {
                if (b == null) continue;
                b.position = b.transform.position;
                b.rotation = b.transform.rotation;
            }
        }

        void FollowBodies()
        {
            foreach (var b in bodies)
            {
                if (b == null) continue;
                var tr = b.transform;
                tr.GetPositionAndRotation(out var targetPos, out var targetRot);
                tr.SetPositionAndRotation(b.position, b.rotation);
                b.MovePosition(targetPos);
                b.MoveRotation(targetRot);
            }
        }

        void Update()
        {
            if (!graph.IsValid() || current == null) return;
            if (PhysicsDriven)
            {
                if (previews != null) DrawPreviews(RaceClock.RenderSeconds);
                return;
            }
            var now = RaceClock.RenderSeconds;
            playable.SetTime(ClipTime(now + cosmeticRush.Lead(now)));
        }

        void OnDisable()
        {
            StopPreviews();
            if (graph.IsValid()) graph.Destroy();
        }
    }
}

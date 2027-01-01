using System;
using MHK.Core;
using MHK.Effects;
using MHK.Input;
using MHK.Karts;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Cameras
{
    /// <summary>The race camera, with its driving views, look-back, intro orbit and finish view.</summary>
    [RequireComponent(typeof(Camera))]
    public class ChaseCamera : MonoBehaviour
    {
        /// <summary>Settings of one driving view.</summary>
        [Serializable]
        public class ViewPreset
        {
            [Tooltip("Camera position in metres relative to Focus Point, to the right, up and forward.")]
            public Vector3 offset;
            [Tooltip("Point the camera follows, in metres from the kart.")]
            public Vector3 focusPoint;
            [Tooltip("Downward tilt in degrees.")]
            public float pitch;
            [Tooltip("Most the camera moves back at speed, in metres. 0 turns it off.")]
            public float speedPullBack;
            [Tooltip("Shows the kart in this view.")]
            public bool showKart = true;
            [Tooltip("Fixes the camera to the kart, so it copies every movement. Otherwise it follows smoothly.")]
            public bool attachedToKart;
            [Tooltip("How much the view tilts with slopes. 0 keeps it level.")]
            [Range(0, 1)] public float pitchFollow = 0.75f;
            [Tooltip("Seconds the view takes to follow a slope.")]
            [Min(0.01f)] public float pitchSmoothTime = 0.6f;
            [Tooltip("Degrees the view widens at the normal top speed.")]
            [Min(0)] public float speedFov;
            [Tooltip("Strength of the speed lines at the normal top speed. 0 turns them off.")]
            [Min(0)] public float speedLines = 1f;
        }

        /// <summary>Chase shows the driving view, Orbit circles the kart before the race and Finished shows it after.</summary>
        public enum Mode { Chase, Finished, Orbit }

        const float SmoothingFps = 60f;
        const float BoomUnset = -1f;
        const float TravelMinSpeed = 3f, TravelMaxSpeed = 150f, TravelMaxSlip = 90f;
        static readonly int ViewCount = Enum.GetValues(typeof(CameraMode)).Length;
        [NoAutoStaticsCleanup] static readonly RaycastHit[] obstacleHits = new RaycastHit[16];

        [Tooltip("Default view, close behind the kart.")]
        [SerializeField] private ViewPreset close = new() { offset = new Vector3(0f, 0.75f, -4.2f), focusPoint = new Vector3(0f, 0.6f, 0f), pitch = 7f, speedFov = 5f, speedLines = 0.6f };
        [Tooltip("View from further back and higher up.")]
        [SerializeField] private ViewPreset far = new() { offset = new Vector3(0f, 2.2f, -8f), focusPoint = new Vector3(0f, 1f, 0f), pitch = 10f, speedPullBack = 4f, pitchFollow = 0.6f, pitchSmoothTime = 0.8f, speedFov = 10f, speedLines = 1f };
        [Tooltip("First-person view.")]
        [SerializeField] private ViewPreset pov = new() { offset = new Vector3(0f, 0.1f, 1f), focusPoint = new Vector3(0f, 0.7f, 0f), pitch = 3f, showKart = false, attachedToKart = true, pitchFollow = 1f, speedFov = 4f, speedLines = 0.5f };
        [Tooltip("How smoothly the camera turns with the kart. Higher values lag more.")]
        [Range(0, 1)] [SerializeField] private float orientationSmoothing = 0.8f;
        [Tooltip("How much the camera turns towards the direction of travel when the kart slides. 0 follows only where the kart points.")]
        [Range(0, 1)] [SerializeField] private float travelFollow;
        [Tooltip("How quickly the camera reacts to a slide. Higher values are faster.")]
        [Min(0.1f)] [SerializeField] private float travelFollowRate = 6f;
        [Tooltip("Wheels that have to be on the ground before the view follows a slope.")]
        [Range(1, 4)] [SerializeField] private int groundPitchMinWheels = 3;
        [Tooltip("Layers that push the camera closer to the kart when they block the view.")]
        [SerializeField] private LayerMask obstacleMask = ~0;
        [Tooltip("Shows the kart from the front when looking back. Otherwise the view is from the kart itself.")]
        [SerializeField] private bool rearViewShowsKart = true;
        [Tooltip("Camera height in metres above the kart when looking back with Rear View Shows Kart off.")]
        [SerializeField] private float rearEyeHeight = 0.75f;

        [Header("Orbit")]
        [Tooltip("Speed of the intro orbit in degrees per second.")]
        [SerializeField] private float orbitSpeed = 25f;
        [Tooltip("Camera height in metres above the kart during the orbit.")]
        [SerializeField] private float orbitHeight = 1.6f;
        [Tooltip("Distance in metres from the kart during the orbit.")]
        [SerializeField] private float orbitRadius = 5f;
        [Tooltip("Height in metres above the kart the orbit looks at.")]
        [SerializeField] private float orbitLookHeight = 0.6f;

        [Header("Finish view")]
        [Tooltip("Height in metres above the kart from which Finish Offset is measured.")]
        [SerializeField] private float finishHeight = 1f;
        [Tooltip("Camera position of the finish view in metres, to the right, up and in front of the kart.")]
        [SerializeField] private Vector3 finishOffset = new(0f, 0.2f, 1.8f);
        [Tooltip("Height in metres above the kart the finish view looks at.")]
        [SerializeField] private float finishLookHeight = 0.6f;

        [Header("Boom")]
        [Tooltip("Gap in metres between the camera and a wall.")]
        [SerializeField] private float wallSkin = 0.1f;
        [Tooltip("Largest distance in metres from the focus point after the camera hits a wall.")]
        [SerializeField] private float wallPullIn = 0.5f;
        [Tooltip("Seconds the camera stays close after it hits a wall.")]
        [SerializeField] private float wallHoldTime = 0.2f;
        [Tooltip("Speed in metres per second at which the camera moves back out.")]
        [SerializeField] private float boomRegrowSpeed = 4f;
        [Tooltip("Speed needed for each metre of pull-back. Higher values pull back later.")]
        [SerializeField] private float speedPullBackDivisor = 6f;

        [Header("Speed feel")]
        [SerializeField] private CameraSpeedFeel speedFeel = new();

        IKartView target;
        Camera viewCamera;
        int obstacleRayMask;
        float yaw;
        float pitch, pitchVelocity, pitchGoal;
        float curDist, maxDist;
        float holdTimer;
        bool initialised;
        float orbitAngle;
        bool kartHidden;
        Vector3 lastKartPos;
        float travelSlip;
        bool travelTracked;

        public IKartView Target
        {
            get => target;
            set
            {
                if (kartHidden && HasTarget && target.Visual != null) target.Visual.SetRenderersVisible(true);
                kartHidden = false;
                target = value;
            }
        }

        /// <summary>Input for watching a replay, where the viewer has no kart.</summary>
        public PlayerKartDriver Viewer { get; set; }

        public Mode CurrentMode { get; set; } = Mode.Chase;

        public CameraMode View { get; private set; } = CameraMode.Close;

        ViewPreset Preset => View switch
        {
            CameraMode.Far => far,
            CameraMode.Pov => pov,
            _ => close,
        };

        bool HasTarget => target is UnityEngine.Object o ? o != null : target != null;

        internal bool HidesKart(Kart kart) => isActiveAndEnabled && kartHidden && ReferenceEquals(target, kart);

        bool PitchGrounded => target.GroundContacts >= groundPitchMinWheels;

        void Awake()
        {
            viewCamera = GetComponent<Camera>();
            speedFeel.Bind(viewCamera, GetComponent<SpeedLines>());
            obstacleRayMask = obstacleMask.value & ~GameLayers.KartMask;
            View = GameRoot.Instance.Settings.cameraMode;
        }

        /// <summary>Moves the camera to its place at once, without smoothing.</summary>
        public void SnapToTarget()
        {
            initialised = false;
            speedFeel.ResetState();
            UpdatePose(Time.deltaTime);
        }

        /// <summary>Switches to the next driving view and saves the choice.</summary>
        public void CycleView()
        {
            SetView((CameraMode)(((int)View + 1) % ViewCount));
            var root = GameRoot.Instance;
            root.Settings.cameraMode = View;
            root.SaveSettings();
        }

        /// <summary>Does not save the choice.</summary>
        public void SetView(CameraMode view)
        {
            View = view;
            maxDist = BoomUnset;
        }

        void LateUpdate()
        {
            if (HasTarget) PollViewInput();
            UpdatePose(Time.deltaTime);
            var race = RaceManager.Current;
            if (HasTarget && race != null && race.Session?.slipstream == true && race.TryGetComponent<SlipstreamField>(out var field))
                field.DrawWind(viewCamera, this);
        }

        void PollViewInput()
        {
            var input = target is Kart k ? k.Driver as PlayerKartDriver : Viewer;
            if (input != null && input.CameraPressed() && CurrentMode == Mode.Chase) CycleView();
        }

        void UpdatePose(float dt)
        {
            if (!HasTarget)
            {
                speedFeel.Hide();
                return;
            }
            var kt = target.transform;
            var preset = Preset;
            var driving = CurrentMode == Mode.Chase;
            var lookBack = driving && target.CurrentInput.lookBack && target.ControlsEnabled;
            SetKartHidden(driving && (lookBack ? !rearViewShowsKart || !preset.showKart : !preset.showKart));
            TickSpeedFeel(preset, driving, lookBack, dt);
            if (CurrentMode == Mode.Orbit)
            {
                PlaceOrbitView(kt, preset, dt);
                return;
            }
            var targetYaw = KartYaw(kt);
            var travelYaw = TravelYawOffset(kt, targetYaw, dt);
            UpdateHeading(kt, preset, driving ? targetYaw + travelYaw : targetYaw, dt);
            var attached = preset.attachedToKart && driving;
            var q = attached ? kt.rotation : Quaternion.Euler(-pitch, yaw, 0f);
            var focus = kt.position + (attached ? kt.rotation * preset.focusPoint : preset.focusPoint) + target.QuakeOffset;
            if (lookBack) PlaceRearView(kt, preset, focus, attached, targetYaw);
            else if (CurrentMode == Mode.Finished) PlaceFinishView(kt, q);
            else PlaceChaseView(preset, focus, q, dt);
        }

        void TickSpeedFeel(ViewPreset preset, bool driving, bool lookBack, float dt)
        {
            var boostGoal = driving ? target.CameraFovBoost : 0f;
            var speed01 = driving ? Mathf.Clamp01(target.SpeedFraction) : 0f;
            speedFeel.Tick(boostGoal, speed01, driving && !lookBack, preset.speedFov, preset.speedLines, dt);
        }

        void PlaceOrbitView(Transform kt, ViewPreset preset, float dt)
        {
            orbitAngle += orbitSpeed * dt;
            var up = Vector3.Slerp(Vector3.up, kt.up, preset.pitchFollow);
            var ahead = Vector3.ProjectOnPlane(kt.forward, up).normalized;
            var around = Quaternion.AngleAxis(orbitAngle, up) * ahead;
            transform.position = kt.position + up * orbitHeight - around * orbitRadius;
            transform.LookAt(kt.position + up * orbitLookHeight);
            initialised = false;
        }

        internal void ThroughPortal(TrackZone gate)
        {
            lastKartPos = gate.ThroughPortal(lastKartPos);
            var forward = gate.PortalRotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        void UpdateHeading(Transform kt, ViewPreset preset, float targetYaw, float dt)
        {
            if (!initialised) ResetFollowState(kt, preset, targetYaw);
            var s = 1f - Mathf.Pow(orientationSmoothing, dt * SmoothingFps);
            yaw += Mathf.DeltaAngle(yaw, targetYaw) * s;
            if (PitchGrounded) pitchGoal = KartPitch(kt) * preset.pitchFollow;
            pitch = Mathf.SmoothDamp(pitch, pitchGoal, ref pitchVelocity, preset.pitchSmoothTime, Mathf.Infinity, dt);
        }

        void ResetFollowState(Transform kt, ViewPreset preset, float targetYaw)
        {
            yaw = targetYaw;
            pitchGoal = PitchGrounded ? KartPitch(kt) * preset.pitchFollow : 0f;
            pitch = pitchGoal;
            pitchVelocity = 0f;
            maxDist = BoomUnset;
            holdTimer = 0f;
            travelSlip = 0f;
            travelTracked = false;
            initialised = true;
        }

        void PlaceRearView(Transform kt, ViewPreset preset, Vector3 focus, bool attached, float targetYaw)
        {
            var back = attached ? kt.rotation * Quaternion.Euler(0f, 180f, 0f) : Quaternion.Euler(pitch, targetYaw + 180f, 0f);
            if (!rearViewShowsKart)
            {
                transform.SetPositionAndRotation(kt.position + (attached ? kt.up : Vector3.up) * rearEyeHeight, back);
                return;
            }
            var rear = focus + back * preset.offset;
            ResolveObstacle(focus, ref rear);
            transform.SetPositionAndRotation(rear, back * Quaternion.Euler(preset.pitch, 0f, 0f));
        }

        void PlaceFinishView(Transform kt, Quaternion q)
        {
            transform.position = kt.position + Vector3.up * finishHeight + q * finishOffset;
            transform.LookAt(kt.position + Vector3.up * finishLookHeight);
        }

        void PlaceChaseView(ViewPreset preset, Vector3 focus, Quaternion q, float dt)
        {
            var desired = focus + q * UpdateBoomLength(preset, dt);
            if (preset.speedPullBack > 0f)
            {
                var la = Mathf.Min(preset.speedPullBack, Mathf.Max(0f, target.ForwardSpeedOriginal) / speedPullBackDivisor);
                desired -= q * Vector3.forward * la;
            }
            if (ResolveObstacle(focus, ref desired))
            {
                curDist = Mathf.Min((desired - focus).magnitude, wallPullIn);
                holdTimer = wallHoldTime;
            }
            transform.SetPositionAndRotation(desired, q * Quaternion.Euler(preset.pitch, 0f, 0f));
        }

        Vector3 UpdateBoomLength(ViewPreset preset, float dt)
        {
            var offset = preset.offset;
            var full = offset.magnitude;
            if (maxDist != full)
            {
                curDist = maxDist < 0f ? full : Mathf.Min(curDist, full);
                maxDist = full;
            }
            if (holdTimer > 0f) holdTimer -= dt;
            else if (curDist < maxDist) curDist = Mathf.Min(maxDist, curDist + boomRegrowSpeed * dt);
            return curDist < maxDist ? offset.normalized * curDist : offset;
        }

        bool ResolveObstacle(Vector3 focus, ref Vector3 point)
        {
            var toPoint = point - focus;
            var count = Physics.RaycastNonAlloc(focus, toPoint.normalized, obstacleHits, toPoint.magnitude, obstacleRayMask, QueryTriggerInteraction.Ignore);
            var found = false;
            var nearest = default(RaycastHit);
            for (var i = 0; i < count; i++)
            {
                var hit = obstacleHits[i];
                if ((found && hit.distance >= nearest.distance) || CameraPassesThrough(hit.collider)) continue;
                nearest = hit;
                found = true;
            }
            if (!found) return false;
            point = nearest.point + nearest.normal * wallSkin;
            return true;
        }

        static bool CameraPassesThrough(Collider c)
        {
            var surface = TrackSurface.Of(c);
            return surface != null && surface.kind is SurfaceKind.Drop or SurfaceKind.Deadly;
        }

        void SetKartHidden(bool hidden)
        {
            if (hidden == kartHidden || target.Visual == null) return;
            kartHidden = hidden;
            target.Visual.SetRenderersVisible(!hidden);
        }

        static float KartYaw(Transform t)
        {
            var f = t.forward;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        float TravelYawOffset(Transform kt, float headingYaw, float dt)
        {
            var step = Vector3.ProjectOnPlane(kt.position - lastKartPos, Vector3.up);
            lastKartPos = kt.position;
            var tracked = travelTracked;
            travelTracked = true;
            var goal = 0f;
            if (tracked && dt > 0f)
            {
                var speed = step.magnitude / dt;
                var slip = Mathf.DeltaAngle(headingYaw, Mathf.Atan2(step.x, step.z) * Mathf.Rad2Deg);
                if (speed > TravelMinSpeed && speed < TravelMaxSpeed && Mathf.Abs(slip) < TravelMaxSlip) goal = slip;
            }
            travelSlip = Mathf.Lerp(travelSlip, goal, Smoothing.Factor(travelFollowRate, dt));
            return travelFollow * travelSlip;
        }

        static float KartPitch(Transform t) => Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
    }
}

using MHK.Core;
using MHK.Race;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Simulates how a kart drives, with a rigidbody chassis and four wheels that probe the ground.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public partial class KartPhysics : MonoBehaviour
    {
        const float MaxAngularVelocity = 30f;
        const int WheelCount = 4;

        public KartPhysicsProfile Profile
        {
            get => profile;
            set { profile = value; ApplyProfile(); }
        }

        [SerializeField] KartPhysicsProfile profile;
        [Tooltip("Layers the wheels can drive on.")]
        [SerializeField] LayerMask groundMask = ~0;
        [Tooltip("Physics material of the chassis box.")]
        [SerializeField] PhysicsMaterial chassisMaterial;
        [Tooltip("How often the wheel forces are solved per physics step. More is more accurate and slower.")]
        [SerializeField] int solverIterations = 8;

        [Header("Handling")]
        [Tooltip("Distance in metres at which a wheel already counts as close to the ground. It keeps grip steady over bumps.")]
        [SerializeField] float contactMargin = 0.05f;
        [Tooltip("Height at which sideways grip acts, from 0 at the ground to 1 at the centre of mass. Low values make karts tip over in fast corners.")]
        [Range(0f, 1f)] [SerializeField] float lateralForceHeight = 1f;
        [Tooltip("Surfaces steeper than this count as walls, and the chassis slides along them without friction. 1 is flat ground and 0 is vertical. 0 turns it off.")]
        [Range(0f, 1f)] [SerializeField] float wallMaxNormalY = 0.6f;

        [Header("Ghosts and flattened karts")]
        [Tooltip("Layers a ghost kart passes through.")]
        [SerializeField] LayerMask ghostExcludeLayers = GameLayers.KartAndItemMask;
        [Tooltip("Layers that pass through a kart that can be driven over.")]
        [SerializeField] LayerMask runOverExcludeLayers = GameLayers.KartMask;
        [Tooltip("Longest time in seconds a kart stays passable after such an effect while it still overlaps something.")]
        [SerializeField] float ghostExitTimeout = 3f;

        public LayerMask GroundMask => groundMask;

        public Rigidbody Body { get; private set; }
        public BoxCollider Chassis => chassis;
        public bool IsGrounded { get; private set; }
        public bool JustLanded { get; private set; }
        public float ForwardSpeed { get; private set; }
        /// <summary>Angle of the front wheels in degrees, positive to the right.</summary>
        public float SteerAngle { get; private set; }
        /// <summary>Steering from -1 for full left to 1 for full right, before it is reduced at speed.</summary>
        public float SteerCommand01 => profile != null && profile.maxSteeringAngle > 0f ? Mathf.Clamp(-steerCommandDeg / profile.maxSteeringAngle, -1f, 1f) : 0f;
        public float Rpm { get; private set; }
        public int Gear { get; private set; }
        public bool Reversing { get; private set; }
        public float Throttle { get; private set; }
        public float BrakeAmount { get; private set; }
        public float AirTime { get; private set; }
        public SurfaceKind Surface { get; private set; }
        public float LateralSlip { get; private set; }
        /// <summary>Number of wheels on the ground.</summary>
        public int ContactCount { get; private set; }
        internal bool OnAllWheels => ContactCount == WheelCount;
        public float SpeedKmh => ForwardSpeed * Units.KmhPerMs;

        /// <summary>Engine power factor of the engine class.</summary>
        public float ClassFactor { get; set; } = 1.1f;
        /// <summary>Scales top speed and acceleration for the engine class.</summary>
        public float SpeedScale { get; set; } = 1f;
        /// <summary>
        /// Removes the speed scale of the engine class from a speed. Thresholds use this value so they fit every
        /// class.
        /// </summary>
        public float ToOriginalSpeed(float worldSpeed) => worldSpeed / Mathf.Max(MinSpeedScale, SpeedScale);
        public float ForwardSpeedOriginal => ToOriginalSpeed(ForwardSpeed);
        /// <summary>Share of the sideways grip the rear wheels use. At 1 they slide.</summary>
        public float RearGripUsage { get; private set; }
        /// <summary>Sideways sliding speed of all wheels added up, without the speed scale.</summary>
        public float SkidEnergy => ToOriginalSpeed(LateralSlip);
        /// <summary>Set while something else moves the kart. The physics step then applies no input or forces.</summary>
        public bool Suspended { get; set; }

        readonly Wheel[] wheels = new Wheel[WheelCount];
        KartEffects effects;
        Kart kart;
        Vector3 inertiaLocal = Vector3.one;
        float steerCommandDeg;
        float prevSteer;
        bool wasGrounded;
        bool boostOverspeed;
        BoxCollider chassis;
        /// <summary>Read again on every step, because the kart can be moved to another scene.</summary>
        PhysicsScene physicsScene;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            effects = GetComponent<KartEffects>();
            kart = GetComponent<Kart>();
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.useGravity = false;
            Body.linearDamping = 0f;
            Body.angularDamping = 0f;
            Body.maxAngularVelocity = MaxAngularVelocity;
            SpeedScale = GlobalSpeedScale;
            if (profile != null) ApplyProfile();
        }

        static Vector3 FromOriginal(Vector3 v) => new(v.z, v.y, v.x);

        /// <summary>Chassis box in the kart's space.</summary>
        public static void ChassisBox(KartPhysicsProfile p, out Vector3 centre, out Vector3 halfExtents)
        {
            centre = FromOriginal(p.chassisCollOffset);
            halfExtents = FromOriginal(p.chassisSize);
        }

        void ApplyProfile()
        {
            if (profile == null || Body == null) return;
            var p = profile;
            Body.mass = p.mass;
            var half = FromOriginal(p.chassisSize);
            SetUpChassis(p, half);
            RegisterWallSlide();
            BuildWheels(p);
            ComputeInertia(p, half, chassis.center);
            Body.centerOfMass = FromOriginal(p.centerOfMass);
        }

        void SetUpChassis(KartPhysicsProfile p, Vector3 half)
        {
            chassis = GetComponent<BoxCollider>();
            if (chassis == null) chassis = gameObject.AddComponent<BoxCollider>();
            chassis.size = half * 2f;
            chassis.center = FromOriginal(p.chassisCollOffset);
            if (chassisMaterial != null) chassis.sharedMaterial = chassisMaterial;
        }

        void BuildWheels(KartPhysicsProfile p)
        {
            for (var i = 0; i < WheelCount; i++)
            {
                var front = i < 2;
                var offs = p.wheelCollOffsets != null && p.wheelCollOffsets.Length > i
                    ? p.wheelCollOffsets[i]
                    : KartPhysicsProfile.DefaultWheelOffset(i);
                wheels[i] = new Wheel
                {
                    local = FromOriginal(offs),
                    radius = front ? p.wheelsRadiusFront : p.wheelsRadiusRear,
                    front = front,
                };
            }
        }

        void ComputeInertia(KartPhysicsProfile p, Vector3 half, Vector3 boxCentre)
        {
            var vols = new float[WheelCount + 1];
            var centres = new Vector3[WheelCount + 1];
            vols[0] = 8f * half.x * half.y * half.z;
            centres[0] = boxCentre;
            for (var i = 0; i < WheelCount; i++)
            {
                vols[i + 1] = 4f / 3f * Mathf.PI * Mathf.Pow(wheels[i].radius, 3);
                centres[i + 1] = wheels[i].local;
            }
            var total = 0f;
            var centroid = Vector3.zero;
            for (var i = 0; i < vols.Length; i++) { total += vols[i]; centroid += centres[i] * vols[i]; }
            centroid /= total;
            var inertia = Vector3.zero;
            for (var i = 0; i < vols.Length; i++)
            {
                var d = centres[i] - centroid;
                var parallel = new Vector3(d.y * d.y + d.z * d.z, d.x * d.x + d.z * d.z, d.x * d.x + d.y * d.y);
                inertia += (OwnInertia(i, half) + parallel) * (vols[i] / total);
            }
            inertiaLocal = inertia * p.mass;
            Body.inertiaTensor = inertiaLocal;
            Body.inertiaTensorRotation = Quaternion.identity;
        }

        Vector3 OwnInertia(int part, Vector3 half)
        {
            if (part == 0) return new Vector3(half.y * half.y + half.z * half.z, half.x * half.x + half.z * half.z, half.x * half.x + half.y * half.y) / 3f;
            var r2 = 0.4f * wheels[part - 1].radius * wheels[part - 1].radius;
            return new Vector3(r2, r2, r2);
        }

        /// <summary>Copies the Inspector settings of another kart, for a kart built in code that has to drive the same.</summary>
        public void CopySettings(KartPhysics source)
        {
            groundMask = source.groundMask;
            chassisMaterial = source.chassisMaterial;
            solverIterations = source.solverIterations;
            contactMargin = source.contactMargin;
            lateralForceHeight = source.lateralForceHeight;
            wallMaxNormalY = source.wallMaxNormalY;
            ghostExcludeLayers = source.ghostExcludeLayers;
            runOverExcludeLayers = source.runOverExcludeLayers;
            ghostExitTimeout = source.ghostExitTimeout;
            if (profile != null) ApplyProfile();
        }

        /// <summary>Sets steering and pedals directly after a teleport to a recorded state.</summary>
        public void PrimeInput(float steerCommand01, bool throttle, bool brake)
        {
            if (profile == null) return;
            steerCommandDeg = -Mathf.Clamp(steerCommand01, -1f, 1f) * profile.maxSteeringAngle;
            prevSteer = steerCommandDeg;
            Throttle = throttle ? 1f : 0f;
            BrakeAmount = brake ? 1f : 0f;
        }

        internal event System.Action PoseCut;

        internal void SnapPose(Vector3 position, Quaternion rotation)
        {
            if (kart != null) kart.Slipstream.Cut();
            var interpolation = Body.interpolation;
            Body.interpolation = RigidbodyInterpolation.None;
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.interpolation = interpolation;
            PoseCut?.Invoke();
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            SnapPose(position, rotation);
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Throttle = 0;
            BrakeAmount = 0;
            steerCommandDeg = 0;
            SteerAngle = 0;
            Gear = 0;
            Reversing = false;
            RearGripUsage = 0f;
            boostOverspeed = false;
        }

        /// <summary>Height in metres of the kart origin above flat ground when it stands on its wheels.</summary>
        public float RestHeight
        {
            get
            {
                var h = 0f;
                for (var i = 0; i < wheels.Length; i++) h = Mathf.Max(h, wheels[i].radius - wheels[i].local.y);
                return h;
            }
        }

        /// <summary>Teleports the kart so it stands on its wheels at this point.</summary>
        public void PlaceOnGround(Vector3 point, Vector3 normal, Vector3 forward)
        {
            var along = Vector3.ProjectOnPlane(forward, normal);
            if (along.sqrMagnitude < 1e-4f) along = Vector3.ProjectOnPlane(transform.forward, normal);
            Teleport(point + normal * (RestHeight + 0.01f), Quaternion.LookRotation(along, normal));
        }

        /// <summary>Advances the kart by one physics tick.</summary>
        public void Step(in KartInput input, float h)
        {
            if (profile == null) return;
            physicsScene = gameObject.scene.GetPhysicsScene();
            UpdateIntangible(GhostKart || (effects != null && effects.GhostActive), h);
            UpdateHazardPassage(effects != null ? effects.Modifiers.hazardBurst : null, h);
            UpdateRunOver(effects != null && (effects.RunOverActive || effects.PloughActive), h);
            UpdatePropKnock(effects != null && !Suspended ? effects.PropKnockSpeed : 0f, h);
            if (Suspended)
            {
                StepSuspended();
                return;
            }
            var s = BeginStep(h);
            UpdateInput(input, h);
            s.steer = UpdateSteering(s.p, s.fx);
            s.driveTorque = UpdateGearbox(ref s);
            BeginForces(ref s);
            DetectContacts(s.rot, s.up);
            GatherContacts(ref s);
            ApplySlopeGravity(ref s);
            ApplySteeringTorque(ref s);
            ApplyDrag(ref s);
            ApplyBoostOverspeed(ref s);
            ApplyDriveAndLimits(ref s);
            Integrate(ref s);
            UpdateWheelState(ref s);
        }

        void StepSuspended()
        {
            ForwardSpeed = Vector3.Dot(Body.linearVelocity, Body.rotation * Vector3.forward);
            IsGrounded = false;
            JustLanded = false;
            wasGrounded = false;
            ContactCount = 0;
            AirTime = 0f;
            for (var i = 0; i < wheels.Length; i++) wheels[i].onGround = false;
        }

        /// <summary>Wheels are numbered front left, front right, rear left, rear right.</summary>
        public bool WheelOnGround(int i) => wheels[i].onGround;
        public Vector3 WheelContactPoint(int i) => wheels[i].point;
        public Vector3 WheelContactNormal(int i) => wheels[i].normal;
        public TrackSurface WheelSurface(int i) => wheels[i].onGround ? wheels[i].surface : null;

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            for (var i = 0; i < WheelCount; i++)
            {
                var w = wheels[i];
                Gizmos.color = w.contact ? Color.green : Color.red;
                Gizmos.DrawWireSphere(transform.TransformPoint(w.local), w.radius);
            }
        }
#endif
    }
}

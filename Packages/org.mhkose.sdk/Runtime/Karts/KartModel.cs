using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Marks the moving parts of a kart model. Put it on the kart prefab. All references are optional.</summary>
    [AddComponentMenu("MHK/Karts and Cosmetics/Kart Model")]
    public class KartModel : MonoBehaviour
    {
        [Tooltip("Front wheels. They steer and spin.")]
        public Transform[] frontWheels = System.Array.Empty<Transform>();
        [Tooltip("Rear wheels. They only spin.")]
        public Transform[] rearWheels = System.Array.Empty<Transform>();
        [Tooltip("Other parts that turn with the steering, such as the steering wheel.")]
        public Transform[] steeringPivots = System.Array.Empty<Transform>();
        [Tooltip("Degrees a steering pivot turns for each degree the front wheels turn.")]
        public float steeringPivotScale = 1f;
        [Tooltip("Radius of the wheels in metres. It sets how fast they spin.")]
        public float wheelRadius = 0.2f;
        [Tooltip("Axis the wheels spin around, in the wheel's own space.")]
        public Vector3 wheelSpinAxis = Vector3.right;
        [Tooltip("Where the driver sits.")]
        public Transform seat;
        [Tooltip("Centre of the steering wheel. Drivers slide along the seat until their hands reach it. Leave empty to use the first steering pivot.")]
        public Transform steeringWheel;
        [Tooltip("Engine part with its pivot at the mount. It shakes while the kart runs and its size depends on the engine class. Model it at its 150cc size.")]
        public Transform engine;

        public Transform SteeringWheel => steeringWheel != null ? steeringWheel : steeringPivots.Length > 0 ? steeringPivots[0] : null;
    }
}

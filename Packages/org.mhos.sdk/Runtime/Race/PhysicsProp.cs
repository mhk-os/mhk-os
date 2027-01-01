using UnityEngine;

namespace MHK.Race
{
    /// <summary>Tells the game what a loose prop is made of, which sets its mass. Without it the material is guessed from names.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [AddComponentMenu("MHK/Track/Physics Prop")]
    public class PhysicsProp : MonoBehaviour
    {
        [Tooltip("Material of the prop. Its mass is worked out from this and the size of its colliders when the track loads.")]
        public PropMaterial material = PropMaterial.Auto;
    }
}

using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Rotates the object at a constant speed.</summary>
    [AddComponentMenu("MHK/Effects/Spinner")]
    public class Spinner : MonoBehaviour
    {
        [Tooltip("Rotation around each axis in degrees per second.")]
        [SerializeField] Vector3 degreesPerSecond = new(0f, 45f, 0f);
        [Tooltip("Rotates around the object's own axes or the world axes.")]
        [SerializeField] Space space = Space.Self;

        void Update() => transform.Rotate(degreesPerSecond * Time.deltaTime, space);
    }
}

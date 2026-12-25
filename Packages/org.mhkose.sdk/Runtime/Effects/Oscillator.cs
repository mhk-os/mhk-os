using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Swings the object back and forth around a local axis, for example for flapping wings.</summary>
    [AddComponentMenu("MHK/Effects/Oscillator")]
    public class Oscillator : MonoBehaviour
    {
        [Tooltip("Local axis the object swings around.")]
        [SerializeField] Vector3 axis = Vector3.forward;
        [Tooltip("Swing to each side in degrees.")]
        [SerializeField] float amplitude = 30f;
        [Tooltip("Full swings per second.")]
        [SerializeField] float frequency = 3f;
        [Tooltip("Starting point within the swing in degrees. A full swing is 360.")]
        [SerializeField] float phase;
        [Tooltip("Angle in degrees added to the swing all the time.")]
        [SerializeField] float offset;

        Quaternion rest;
        float t;

        void Awake() => rest = transform.localRotation;

        void OnEnable() => t = 0f;

        void Update()
        {
            t += Time.deltaTime;
            var angle = offset + amplitude * Mathf.Sin(2f * Mathf.PI * frequency * t + phase * Mathf.Deg2Rad);
            transform.localRotation = rest * Quaternion.AngleAxis(angle, axis);
        }
    }
}

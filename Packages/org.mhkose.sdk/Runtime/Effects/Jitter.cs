using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Moves the object to random spots around its rest position, so a trail on it zigzags.</summary>
    [AddComponentMenu("MHK/Effects/Jitter")]
    public class Jitter : MonoBehaviour
    {
        [SerializeField, Tooltip("Largest offset in metres from the rest position along each local axis.")]
        Vector3 amplitude = new(0.15f, 0.15f, 0f);
        [SerializeField, Tooltip("Shortest and longest time in seconds between two jumps.")]
        Vector2 interval = new(0.02f, 0.05f);

        Vector3 rest;
        float next;

        void Awake() => rest = transform.localPosition;

        void Update()
        {
            next -= Time.deltaTime;
            if (next > 0f) return;
            next = Random.Range(interval.x, interval.y);
            transform.localPosition = rest + Vector3.Scale(amplitude, new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)));
        }
    }
}

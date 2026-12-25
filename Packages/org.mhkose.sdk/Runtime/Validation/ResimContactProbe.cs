using UnityEngine;

namespace MHK.Validation
{
    /// <summary>Notes when a simulated kart hits a wall. After that the simulation is no longer reliable enough to compare.</summary>
    [AddComponentMenu("")]
    public class ResimContactProbe : MonoBehaviour
    {
        /// <summary>Must match <see cref="Karts.KartPhysics.WallMaxNormalY"/>.</summary>
        const float WallMaxNormalY = 0.6f;

        public bool Touched { get; set; }

        void OnCollisionEnter(Collision c) => Check(c);
        void OnCollisionStay(Collision c) => Check(c);

        void Check(Collision c)
        {
            for (var i = 0; i < c.contactCount && !Touched; i++)
                if (Mathf.Abs(c.GetContact(i).normal.y) < WallMaxNormalY) Touched = true;
        }
    }
}

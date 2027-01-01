using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Where held items and attached effects hang on a kart.</summary>
    public static class KartMounts
    {
        /// <summary>The kart's drawn body, which moves with every spin and bob. For visuals only.</summary>
        public static Transform Parent(Kart k) => k.Visual != null ? k.Visual.Body : k.transform;

        /// <summary>Like <see cref="Parent"/> without the body bob. Gameplay must use this one, because the bob depends on the frame rate.</summary>
        public static Transform Frame(Kart k) => k.Visual != null ? k.Visual.transform : k.transform;

        /// <summary>Position of a mount in the local space of <see cref="Parent"/> and <see cref="Frame"/>.</summary>
        public static Vector3 Point(Kart k, HeldMount mount)
        {
            if (mount == HeldMount.Origin || k == null) return Vector3.zero;
            Vector3 c, h;
            var character = k.Character;
            if (character != null && character.noKartMounts.size != Vector3.zero && character.RacesBareOn(k.KartDef))
            {
                c = character.noKartMounts.center;
                h = character.noKartMounts.extents;
            }
            else if (k.TryGetComponent<BoxCollider>(out var box))
            {
                c = box.center;
                h = box.size * 0.5f;
            }
            else return Vector3.zero;
            return mount switch
            {
                HeldMount.Front => c + Vector3.forward * h.z,
                HeldMount.Back => c - Vector3.forward * h.z,
                _ => c + Vector3.up * h.y,
            };
        }
    }
}

using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Gives status effects such as a turbo or a shield to the kart that uses the item.</summary>
    [AddComponentMenu("MHK/Powerups/Self Effect Powerup")]
    public class SelfEffectPowerup : PowerupBehaviour
    {
        [Tooltip("Status effects given to the user.")]
        public StatusEffectDefinition[] effects;
        [Tooltip("Removes the spawned prefab right after giving the effects. Turn it off if other components on it still have work to do.")]
        [SerializeField] bool destroyImmediately = true;

        protected override void OnLaunch()
        {
            foreach (var e in effects) Owner.Effects.Apply(e, Owner, -1f, Usage);
            if (destroyImmediately) Remove();
        }
    }
}

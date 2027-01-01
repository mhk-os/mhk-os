using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// The moments a driver or kart can have an animation for. Add new roles at the end, because assets and ghost files store
    /// the numbers.
    /// </summary>
    public enum CharacterAnimRole
    {
        [Tooltip("Waiting while the kart stands still.")] Idle,
        [Tooltip("Driving straight ahead.")] Drive,
        [Tooltip("Pulling away from a standstill.")] Accelerate,
        [Tooltip("Braking at speed.")] Brake,
        [Tooltip("Looking back or reversing.")] Backward,
        [Tooltip("Steering left.")] TurnLeft,
        [Tooltip("Steering right.")] TurnRight,
        [Tooltip("Steering left in reverse.")] BackwardTurnLeft,
        [Tooltip("Steering right in reverse.")] BackwardTurnRight,
        [Tooltip("A short look to the left while driving.")] LookLeft,
        [Tooltip("A short look to the right while driving.")] LookRight,
        [Tooltip("Shouting at a kart on the left.")] ShoutLeft,
        [Tooltip("Shouting at a kart on the right.")] ShoutRight,
        [Tooltip("Hitting something with the front of the kart.")] CollideFront,
        [Tooltip("Being hit from behind.")] CollideBack,
        [Tooltip("Being hit on the left side.")] CollideLeft,
        [Tooltip("Being hit on the right side.")] CollideRight,
        [Tooltip("Landing after a jump.")] JumpLanding,
        [Tooltip("Shaken by a light bump.")] Shake,
        [Tooltip("Knocked out by a shot or an explosion.")] ShotDown,
        [Tooltip("Falling into a hole or off the track.")] Drop,
        [Tooltip("Coming back onto the track.")] Respawn,
        [Tooltip("Waiting for the start signal. Only drivers controlled by a player use it.")] Start,
        [Tooltip("A well-timed start boost.")] PowerStart,
        [Tooltip("A badly timed start boost.")] PowerFail,
        [Tooltip("Celebrating after the finish.")] Win,
        [Tooltip("Disappointed after the finish.")] Lose,
        [Tooltip("Not played by the game at the moment.")] EngineOnly,
        [Tooltip("Dazed by a hit. Uses Shake if there is no clip.")] Dizzy,
        [Tooltip("Hit by an electric shock. Uses Shake if there is no clip.")] Shocked,
        [Tooltip("On fire. Uses Shot Down if there is no clip.")] Burning,
        [Tooltip("Crushed by something heavy. Uses Shot Down if there is no clip.")] Crushed,
    }

    public static class CharacterAnimRoles
    {
        /// <summary>
        /// True for roles that knock the driver out for a moment. An effect that plays one holds the kart in place
        /// (<see cref="StatusEffectDefinition.HoldsKart"/>).
        /// </summary>
        public static bool IsKnockout(this CharacterAnimRole role) =>
            role is CharacterAnimRole.ShotDown or CharacterAnimRole.Burning or CharacterAnimRole.Crushed or CharacterAnimRole.Drop;
    }
}

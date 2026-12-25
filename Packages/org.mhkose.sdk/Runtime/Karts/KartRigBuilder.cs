using System.Collections.Generic;
using MHK.Core;
using MHK.Cosmetics;
using MHK.Modding;
using MHK.Race;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Builds a kart model with its driver, for races and for the menu.</summary>
    public static class KartRigBuilder
    {
        public readonly struct Rig
        {
            /// <summary>Null without a kart model.</summary>
            public readonly KartModel model;
            /// <summary>Null without a driver.</summary>
            public readonly CharacterAnimator driver;
            /// <summary>Null when the kart model has no animations.</summary>
            public readonly CharacterAnimator kart;
            /// <summary>Null when the model has no engine part.</summary>
            public readonly KartEngine engine;
            /// <summary>Null without a driver or when no cosmetics are used.</summary>
            public readonly CosmeticAnchors anchors;

            public Rig(KartModel model, CharacterAnimator driver, CharacterAnimator kart, KartEngine engine, CosmeticAnchors anchors)
            {
                this.model = model;
                this.driver = driver;
                this.kart = kart;
                this.engine = engine;
                this.anchors = anchors;
            }
        }

        const float MaxSlideForward = 0.18f, MaxSlideBack = 0.06f;

        /// <summary>
        /// Without a kart model, a driver that races without a kart becomes the kart body. Pass null cosmetics when
        /// the driver wears none.
        /// </summary>
        public static Rig Spawn(Transform parent, CharacterDefinition character, KartDefinition kartDef, Difficulty engineClass,
            IReadOnlyList<CosmeticChoice> cosmetics = null)
        {
            var model = SpawnKart(parent, kartDef, GameRoot.Instance.Config.GetDifficulty(engineClass), out var kartAnimator, out var engine);
            var seat = model != null && model.seat != null ? model.seat : parent;
            var bare = model == null && character != null && character.RacesBareOn(kartDef);
            var driver = SeatDriver(seat, character, bare ? character.noKartScale : character != null ? character.modelScale : 1f);
            CosmeticAnchors anchors = null;
            if (driver != null)
            {
                var offset = bare ? character.noKartOffset : character.seatOffset + Vector3.forward * SlideToWheel(parent, model, seat, character);
                driver.transform.position += parent.TransformVector(offset);
                if (cosmetics != null || CosmeticDresser.HasOwn(character))
                {
                    anchors = CosmeticAnchors.Measure(parent, driver.transform);
                    CosmeticDresser.Dress(anchors, cosmetics, character, GameRoot.Instance.Content);
                }
            }
            return new Rig(model, driver, kartAnimator, engine, anchors);
        }

        static float SlideToWheel(Transform parent, KartModel model, Transform seat, CharacterDefinition character)
        {
            var wheel = model != null ? model.SteeringWheel : null;
            if (wheel == null || character.handReach <= 0f) return 0f;
            var gap = parent.InverseTransformPoint(wheel.position).z - parent.InverseTransformPoint(seat.position).z - character.handReach;
            return Mathf.Clamp(gap, -MaxSlideBack, MaxSlideForward);
        }

        /// <summary>Missing entries get no rotation.</summary>
        public static Quaternion[] Rests(Transform[] ts)
        {
            var r = new Quaternion[ts.Length];
            for (var i = 0; i < ts.Length; i++) r[i] = ts[i] != null ? ts[i].localRotation : Quaternion.identity;
            return r;
        }

        /// <summary>
        /// The engine has to get its size before the animator records the rest pose, or it would jump back to its
        /// original size.
        /// </summary>
        static KartModel SpawnKart(Transform parent, KartDefinition kartDef, DifficultySettings engineClass, out CharacterAnimator kartAnimator, out KartEngine engine)
        {
            kartAnimator = null;
            engine = null;
            if (kartDef == null || kartDef.kartPrefab == null) return null;
            var k = Object.Instantiate(kartDef.kartPrefab, parent);
            k.transform.localScale *= kartDef.modelScale;
            var model = k.GetComponentInChildren<KartModel>();
            engine = KartEngine.Attach(model, engineClass);
            if (kartDef.animations != null && kartDef.animations.Count > 0)
            {
                var ka = k.GetComponentInChildren<Animator>();
                if (ka == null) ka = k.AddComponent<Animator>();
                kartAnimator = k.AddComponent<CharacterAnimator>();
                kartAnimator.Setup(kartDef.animations, ka);
            }
            return model;
        }

        static CharacterAnimator SeatDriver(Transform seat, CharacterDefinition character, float scale)
        {
            if (character == null || character.driverPrefab == null) return null;
            var d = Object.Instantiate(character.driverPrefab, seat);
            TrackWeather.ApplyDriverRain(d);
            d.transform.localScale *= scale;
            var anim = d.GetComponentInChildren<Animator>();
            if (anim == null) anim = d.AddComponent<Animator>();
            anim.applyRootMotion = false;
            foreach (var legacy in d.GetComponentsInChildren<Animation>()) legacy.enabled = false;
            var driver = d.AddComponent<CharacterAnimator>();
            driver.Setup(character.animations, anim);
            return driver;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace MHK.UI
{
    // The ported drivers aren't humanoid avatars. Drive each limb in the model's upright frame, not its
    // bone axes (different even on the two sides of one driver). Only the preview copy is posed.
    sealed class ChampionDance
    {
        enum Routine { HighKicks, SpinJump, Disco }

        readonly struct Limb
        {
            public readonly Transform end;
            readonly Transform upper, lower;
            readonly Vector3 upperAxis, lowerAxis;
            readonly Quaternion upperRest, lowerRest, endRest;

            public Limb(Transform upper, Transform lower, Transform end)
            {
                this.upper = upper;
                this.lower = lower;
                this.end = end;
                var last = lower != null ? lower : upper;
                upperAxis = (lower != null ? lower : end).position - upper.position;
                lowerAxis = end.position - last.position;
                upperRest = upper.rotation;
                lowerRest = last.rotation;
                endRest = end.rotation;
                // The old rigs put the gloves under the steering wheel and the boots under the pedals.
                if (!end.IsChildOf(last)) end.SetParent(last, true);
            }

            public void Pose(Quaternion frame, Vector3 upperDirection, Vector3 lowerDirection, Quaternion tip)
            {
                if (end == null) return;
                upper.rotation = frame * Quaternion.FromToRotation(upperAxis, upperDirection) * upperRest;
                if (lower != null) lower.rotation = frame * Quaternion.FromToRotation(lowerAxis, lowerDirection) * lowerRest;
                end.rotation = frame * tip * endRest;
            }
        }

        readonly Transform frame, head, trophy;
        readonly Quaternion headRest;
        readonly Vector3 grip;
        readonly Limb holding, waving, leftLeg, rightLeg;
        readonly Routine routine = (Routine)Random.Range(0, 3);
        Vector3 pivot, mount;
        float height;

        public ChampionDance(Transform frame, Transform driver, string id, float scale, Transform trophy)
        {
            this.frame = frame;
            this.trophy = trophy;
            var bones = new Dictionary<string, Transform>();
            foreach (var bone in driver.GetComponentsInChildren<Transform>(true)) bones.TryAdd(bone.name, bone);
            Transform Bone(string name) => bones.TryGetValue(name, out var bone) ? bone : null;
            Transform Number(int index) => Bone("bone_" + index);
            Limb Chain(Transform a, Transform b, Transform c) => a != null && c != null ? new Limb(a, b, c) : default;
            Limb Arm(string side) => Chain(Bone("Bone_Oberarm_" + side), Bone("Bone_Unterarm_" + side),
                Bone("Bone_Hand_" + side) ?? Bone("Bone_Handgelenk_" + side));
            Limb Pair(int start, int end) => Chain(Number(start), Number(start + 1), Number(end));

            // Each row gives the head, upper arms, gloves, thighs and boots. The vector goes from the wrist to
            // the centre of the gripping fingers in the unscaled bind pose, measured from the weighted vertices.
            var rig = id switch
            {
                "mhk2.moorhuhn" => (4, 30, 34, 44, 49, 23, 26, 37, 40, new Vector3(.054f, -.022f, .132f)),
                "mhk2.lesshuhn" => (4, 32, 36, 46, 47, 22, 28, 39, 42, new Vector3(.066f, .022f, .059f)),
                "mhk2.moorfrosch" => (12, 37, 40, 43, 50, 31, 33, 4, 7, new Vector3(.056f, .024f, .121f)),
                "mhk2.hank" => (10, 14, 17, 27, 31, 6, 7, 20, 23, new Vector3(-.011f, -.004f, .125f)),
                "mhk2.pumpkin" => (4, 30, 33, 39, 40, 23, 25, 36, 37, new Vector3(.027f, .016f, .070f)),
                "mhk2.turtle" => (4, 25, 30, 40, 45, 19, 21, 33, 36, new Vector3(.024f, -.031f, .145f)),
                "mhk2.snowman" => (12, 25, 28, 27, 30, 7, 9, 8, 10, new Vector3(.070f, -.033f, .126f)),
                _ => default,
            };
            var (neck, armL, armR, handL, handR, hipL, hipR, footL, footR, palm) = rig;
            var animator = driver.GetComponentInChildren<Animator>();
            if (neck != 0)
            {
                head = Number(neck);
                holding = Pair(armL, handL);
                waving = Pair(armR, handR);
                Limb Leg(int hip, int foot) => id is "mhk2.hank" or "mhk2.snowman"
                    ? Chain(Number(hip), null, Number(foot)) : Pair(hip, foot);
                leftLeg = Leg(hipL, footL);
                rightLeg = Leg(hipR, footR);
            }
            else if (animator != null && animator.isHuman)
            {
                Transform Human(HumanBodyBones bone) => animator.GetBoneTransform(bone);
                head = Human(HumanBodyBones.Head);
                holding = Chain(Human(HumanBodyBones.LeftUpperArm), Human(HumanBodyBones.LeftLowerArm), Human(HumanBodyBones.LeftHand));
                waving = Chain(Human(HumanBodyBones.RightUpperArm), Human(HumanBodyBones.RightLowerArm), Human(HumanBodyBones.RightHand));
                leftLeg = Chain(Human(HumanBodyBones.LeftUpperLeg), Human(HumanBodyBones.LeftLowerLeg), Human(HumanBodyBones.LeftFoot));
                rightLeg = Chain(Human(HumanBodyBones.RightUpperLeg), Human(HumanBodyBones.RightLowerLeg), Human(HumanBodyBones.RightFoot));
                var finger = Human(HumanBodyBones.LeftMiddleProximal);
                if (finger != null && holding.end != null) palm = (finger.position - holding.end.position) * (.8f / scale);
            }
            else
            {
                head = Bone("Bone_Kopf");
                holding = Arm("LI");
                waving = Arm("RE");
                palm = id switch
                {
                    "mhk3.affe" => new Vector3(-.113f, -.067f, .048f),
                    "mhk3.tod" => new Vector3(-.016f, -.019f, .076f),
                    "mhk3.alien" => new Vector3(-.082f, -.038f, .002f),
                    _ => new Vector3(-.167f, -.057f, .06f),
                };
            }
            if (head != null) headRest = head.rotation;
            if (holding.end != null) grip = holding.end.InverseTransformPoint(holding.end.position + palm * scale);
            Pose(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        }

        public float Frame(Bounds bounds)
        {
            height = bounds.size.y;
            pivot = bounds.center;
            var cupSize = Mathf.Min(.4f * height, .45f * bounds.size.x);
            trophy.localScale *= cupSize;
            if (holding.end == null)
            {
                // Rigid mod drivers balance the cup on top. The stem origin is .32 units above its base.
                mount = pivot + Vector3.up * (bounds.extents.y + .32f * cupSize);
                pivot.y += .465f * cupSize;
                height += .93f * cupSize;
            }
            return Mathf.Max(height * 1.52f, Mathf.Max(bounds.size.x, bounds.size.z) * 1.3f + height * .29f);
        }

        public void Play(float seconds)
        {
            switch (routine)
            {
                case Routine.HighKicks:
                    var step = seconds * (Mathf.PI * 1.55f);
                    var kick = Mathf.Sin(step);
                    var hop = Mathf.Abs(kick);
                    Pose(.14f * hop, -10f * hop, 14f * kick - 15f, -10f * kick, hop, -kick, 68f * kick, 12f * Mathf.Cos(step * 2f));
                    break;
                case Routine.SpinJump:
                    var beat = Mathf.Repeat(seconds / 2.45f, 1f);
                    var spin = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.21f, .75f, beat));
                    var jump = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.18f, .78f, beat));
                    var windUp = Mathf.Sin(beat * 2f * Mathf.PI);
                    Pose(.21f * jump, 15f * windUp, 360f * spin - 36f * windUp - 15f, 13f * windUp,
                        1f - jump, jump, -54f * jump, 18f * windUp);
                    break;
                case Routine.Disco:
                    var groove = seconds * (Mathf.PI * 1.12f);
                    var sway = Mathf.Sin(groove);
                    var point = Mathf.Cos(groove * 2f);
                    Pose(.035f * point, 7f * point, 20f * sway - 15f, 16f * sway, .45f - .4f * point,
                        point, 28f * sway, 19f * Mathf.Sin(groove * 2f));
                    break;
            }
        }

        void Pose(float lift, float pitch, float yaw, float roll, float raise, float wave, float kick, float nod)
        {
            var turn = Quaternion.Euler(pitch, yaw, roll);
            frame.SetLocalPositionAndRotation(Vector3.up * (height * lift) - turn * pivot, turn);
            if (head != null) head.rotation = turn * Quaternion.Euler(nod, -roll, -1.35f * roll) * headRest;
            var wrist = Quaternion.Euler(0f, -38f, 10f - 18f * raise);
            holding.Pose(turn, new Vector3(-1f, .82f * raise - .32f, .22f), new Vector3(-1f, .28f + raise, .32f), wrist);
            waving.Pose(turn, new Vector3(1f, wave, .24f), new Vector3(.54f, 1.55f * wave, .62f), Quaternion.Euler(-54f * wave, 40f, nod));
            Kick(leftLeg, -1f, kick);
            Kick(rightLeg, 1f, -kick);
            if (holding.end != null)
                trophy.SetPositionAndRotation(holding.end.TransformPoint(grip), turn * Quaternion.Euler(-pitch, 0f, -roll + .55f * nod));
            else trophy.SetPositionAndRotation(frame.TransformPoint(mount), turn);

            void Kick(Limb leg, float side, float angle)
            {
                var foot = Quaternion.Euler(-angle, 10f * side, 0f);
                leg.Pose(turn, foot * new Vector3(.2f * side, -1f, .27f), foot * new Vector3(0f, -1f, -.16f), foot);
            }
        }
    }
}

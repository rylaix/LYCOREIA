// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Lycoreia.Players;
using UnityEngine;

namespace Lycoreia.Game.Avatars
{
    internal sealed class TurnFeet
    {
        sealed class Foot
        {
            internal readonly Transform thigh, shin, ankle, toes;
            internal Vector3 position, target, spot;
            internal Quaternion rest;
            internal float error;
            internal void Natural(Transform root, int side, float scale)
            {
                // Centre the stance under the pelvis, preserving the idle clip's
                // sole height and toe-out. Reject split or crossed stride samples.
                var local = Quaternion.Inverse(root.rotation) * (ankle.position - root.position) / scale;
                local.x = side * Mathf.Clamp(side * local.x, .105f, .20f);
                local.z = Mathf.Clamp(local.z, -.08f, .09f);
                spot = root.position + root.rotation * local * scale;
                rest = ankle.rotation;
                error = Vector3.Distance(position, spot) / scale;
            }
            internal Quaternion rotation;
            internal float yaw, travel;
            internal Foot(Animator a, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
            {
                thigh = a.GetBoneTransform(upper);
                shin = a.GetBoneTransform(lower);
                ankle = a.GetBoneTransform(end);
                toes = a.GetBoneTransform(end == HumanBodyBones.LeftFoot ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            }
            internal void ReleaseTwist(Transform root, float heading)
            {
                float slip = StanceSteps.Slip(yaw, heading);
                if (slip == 0) return;
                var rotationDelta = Quaternion.AngleAxis(slip, root.up);
                position = root.position + rotationDelta * (position - root.position);
                rotation = rotationDelta * rotation;
                yaw += slip;
            }
            internal void Plant(float angle)
            {
                position = ankle.position;
                rotation = ankle.rotation;
                yaw = angle;
            }
        }

        readonly Foot left, right;
        Foot swing;
        readonly StanceSteps steps = new();
        readonly PlantTransition transition = new();
        float weight, drop;
        internal StanceSteps Stance => planted && transition.Settled ? steps : null;
        internal int Count => steps.Count;
        bool planted;
        Vector3 previousRoot;
#if LYCOREIA_TEST
        internal (float left, float right, float blend, float twist) Metrics(float yaw)
        {
            float Twist(Foot foot) => Mathf.Abs(Mathf.DeltaAngle(foot.yaw, yaw)) * (1 - foot.travel);
            return planted ? (left.error, right.error, weight, Mathf.Max(Twist(left), Twist(right))) : default;
        }
#endif
        internal TurnFeet(Animator a)
        {
            left = new(a, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            right = new(a, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        }

#if LYCOREIA_TEST
        internal (Vector3, Vector3, float, float) Sample()
        {
            if (!planted) return default;
            float Error(Foot f) => f == swing ? -1 : Vector3.Distance(f.position, f.ankle.position);
            return (left.ankle.position, right.ankle.position, Error(left), Error(right));
        }
#endif

        internal void Reset() { transition.Reset(); planted = false; swing = null; weight = drop = 0; }

        internal void Pose(Transform root, Transform hips, float yaw, bool idle, float dt)
        {
            if (!left.ankle || !right.ankle || !left.thigh || !left.shin || !right.thigh || !right.shin) return;
            transition.Step(idle, dt);
            weight = transition.Weight;
            if (weight <= 0) { planted = false; swing = null; drop = 0; return; }
            float scale = root.lossyScale.y;
            if (!planted || (left.position - root.position).sqrMagnitude > 1.44f * scale * scale ||
                (right.position - root.position).sqrMagnitude > 1.44f * scale * scale)
            {
                left.Plant(yaw); right.Plant(yaw); planted = true; swing = null; steps.Plant(yaw); previousRoot = root.position;
            }
            // Release in the travelling frame. Otherwise a sprint stretches the
            // support leg for the full duration of the blend back to locomotion.
            if (!transition.Settled)
            {
                left.position += root.position - previousRoot;
                right.position += root.position - previousRoot;
            }
            previousRoot = root.position;
            left.ReleaseTwist(root, yaw);
            right.ReleaseTwist(root, yaw);
            left.Natural(root, -1, scale);
            right.Natural(root, 1, scale);
            int side = steps.Advance(yaw, transition.Settled, dt, left.error, right.error,
                Quaternion.Angle(left.rotation, left.rest), Quaternion.Angle(right.rotation, right.rest));
            swing = side == 0 ? null : side < 0 ? left : right;
            // Preserve the animator's landing points before lowering the pelvis to keep
            // a straight support leg within reach as its hip travels around the root.
            float need = Mathf.Max(Prepare(left, scale), Prepare(right, scale));
            float targetDrop = Mathf.Min(need, MotionPose.MaxHipDrop * scale);
            drop += (targetDrop - drop) * (1 - Mathf.Exp(-8 * dt));
            if (hips && drop > 0) hips.position -= Vector3.up * (drop * weight);
            Solve(left, root, yaw);
            Solve(right, root, yaw);
            if (swing != null && steps.Phase >= 1) { swing.Plant(yaw); swing = null; }
        }

        float Prepare(Foot f, float scale)
        {
            float t = f == swing ? steps.Phase : 0;
            var (u, lift) = AvatarTurn.FootArc(t);
            f.travel = u;
            var goal = Vector3.Lerp(f.position, f.spot, u) + Vector3.up * (lift * scale);
            f.target = goal;
            var delta = f.thigh.position - f.target;
            float reach = Vector3.Distance(f.thigh.position, f.shin.position) + Vector3.Distance(f.shin.position, f.ankle.position) - .002f;
            return AvatarTurn.SupportDrop(delta.x, delta.y, delta.z, reach);
        }

        void Solve(Foot f, Transform root, float yaw)
        {
            var orientation = Quaternion.Slerp(f.rotation, f.rest, f.travel);
            var thigh = f.thigh.localRotation;
            var shin = f.shin.localRotation;
            var rotation = Quaternion.Slerp(f.ankle.rotation, orientation, weight);
            // Preserve anatomical toe-out without assuming the ankle bone's local axes.
            var facing = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, f.yaw) * weight * (1 - f.travel), root.up) * root.forward;
            if (f.toes)
            {
                var toeLine = rotation * Quaternion.Inverse(f.ankle.rotation) * (f.toes.position - f.ankle.position);
                var flat = Vector3.ProjectOnPlane(toeLine, root.up);
                if (flat.sqrMagnitude > .0001f) facing = flat.normalized;
            }
            // Avoid pulling either knee across the midline on a large change of heading.
            float sign = f == left ? -1 : 1;
            float outward = Mathf.Clamp(sign * Vector3.Dot(facing, root.right), .08f, .75f);
            facing = root.forward * Mathf.Sqrt(1 - outward * outward) + root.right * (sign * outward);
            RemoteAvatar.SolveTwoBoneIk(f.thigh, f.shin, f.ankle, f.target, f.thigh.position + facing);
            if (weight < 1)
            {
                f.thigh.localRotation = Quaternion.Slerp(thigh, f.thigh.localRotation, weight);
                f.shin.localRotation = Quaternion.Slerp(shin, f.shin.localRotation, weight);
            }
            f.ankle.rotation = rotation;
        }
    }
}

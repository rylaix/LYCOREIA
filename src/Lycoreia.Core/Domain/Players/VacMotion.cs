// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace Lycoreia.Players
{
    /// <summary>History in chest coordinates. All parallax iterations read the same previous frame.</summary>
    public sealed class VacMotion
    {
        const float Rad = MathF.PI / 180;
        Q rotation;
        V pivot;
        bool ready;
        public void Reset() => ready = false;

        static Q Constrain(Q target)
        {
            // Swing limits the bore direction. Leave twist free for the switch roll.
            var f = V.Transform(V.UnitZ, target);
            var axis = V.Cross(V.UnitZ, f);
            float angle = MathF.Atan2(axis.Length(), f.Z);
            float limit = Math.Clamp(HoldPose.ArmCone, 1, 60) * Rad;
            if (angle > limit)
            {
                axis = axis.LengthSquared() < 1e-10f ? V.UnitY : V.Normalize(axis);
                target = Q.CreateFromAxisAngle(axis, limit - angle) * target;
            }
            return target;
        }

        public Q Limit(Q target, float dt)
        {
            target = Constrain(target);
            if (!ready) return target;
            float distance = 2 * MathF.Acos(Math.Min(1, Math.Abs(Q.Dot(rotation, target))));
            float step = Math.Max(0, dt) * HoldPose.HandSpeed * Rad;
            return distance <= step || distance < 1e-5f ? target : Constrain(Q.Normalize(Q.Slerp(rotation, target, step / distance)));
        }

        public VacGeometry Commit(Q q, ref V grip, ArmChain right, ArmChain left,
            V tail, V muzzle, V waist, V collar, float dt)
        {
            if (ready)
            {
                // Moving a single pivot preserves both palm contacts. Reserve reach
                // for the support wrist even if the animator moves the shoulders.
                var delta = grip - pivot;
                float budget = HoldPose.GripSpeed * Math.Max(0, dt);
                if (delta.LengthSquared() > budget * budget)
                {
                    var next = VacGeometry.Fit(pivot + V.Normalize(delta) * budget, right, left);
                    var body = new Capsule(waist, collar, HoldPose.TorsoRadius);
                    if (body.Gap(next + tail, next + muzzle, HoldPose.TankRadius) >= 0) grip = next;
                }
            }
            ready = true;
            rotation = q;
            pivot = grip;
            return new(grip + tail, grip + muzzle, waist, collar);
        }
    }

    /// <summary>Transport the elbow pole onto the current bend plane before turning it.</summary>
    public struct ElbowMotion
    {
        V previous;
        public V Solve(VacGeometry geometry, ArmChain arm, V wrist, int side, float dt)
        {
            var goal = geometry.Elbow(arm, wrist, side);
            var delta = wrist - arm.Shoulder;
            float d = delta.Length();
            if (d < .001f) return goal;
            var axis = delta / d;
            var center = arm.Shoulder + axis * V.Dot(goal - arm.Shoulder, axis);
            float radius = V.Distance(goal, center);
            if (radius < .0001f) return goal;
            var pole = (goal - center) / radius;
            var last = previous - axis * V.Dot(previous, axis);
            if (last.LengthSquared() > 1e-6f)
            {
                last = V.Normalize(last);
                float angle = MathF.Atan2(V.Dot(axis, V.Cross(last, pole)), V.Dot(last, pole));
                float step = HoldPose.ElbowSpeed * (MathF.PI / 180) * Math.Max(0, dt);
                pole = V.Transform(last, Q.CreateFromAxisAngle(axis, Math.Clamp(angle, -step, step)));
            }
            // Keep the joint on its own side of the sagittal plane, including
            // near full extension where a 180 degree pole change costs very little.
            var outward = V.UnitX * side;
            outward -= axis * V.Dot(axis, outward);
            if (outward.LengthSquared() > 1e-6f)
            {
                float min = Math.Clamp((.015f - side * center.X) / (radius * outward.Length()), -1, 1);
                outward = V.Normalize(outward);
                if (V.Dot(pole, outward) < min)
                {
                    var tangent = V.Cross(axis, outward);
                    if (V.Dot(tangent, pole) < 0) tangent = -tangent;
                    pole = outward * min + tangent * MathF.Sqrt(1 - min * min);
                }
            }
            previous = pole;
            return center + pole * radius;
        }
    }
}

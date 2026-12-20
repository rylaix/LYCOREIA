// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Vector3 = System.Numerics.Vector3;

namespace Lycoreia.Players
{
    /// <summary>Chest coordinates in unscaled metres. Both wrist constraints act on one grip translation.</summary>
    public static class HoldPose
    {
        public static float GripX = .062f, GripY = -.155f, GripZ = .275f;
        public static float HandleBias = .35f, HandlePadding = .008f, SupportPalmShare = .82f;
        public static float ShoulderReach = 42f;
        public static float ArmCone = 32, HandSpeed = 220, GripSpeed = 1.6f, ElbowSpeed = 400;
        public static float StockClearance = .015f;
        public static float AimDistance = 18, PalmDepth = .025f;
        public static float TriggerLift = .86f, TriggerInward = .14f;
        public static float BarrelRadius = .08f, TankRadius = .09f, TorsoRadius = .12f, ArmRadius = .04f;
    }

    public readonly struct Capsule
    {
        public readonly Vector3 A, B;
        public readonly float Radius;
        public Capsule(Vector3 a, Vector3 b, float radius) { A = a; B = b; Radius = radius; }

        // Closest points on finite segments, including parallel axes and point capsules.
        public float Gap(Vector3 start, Vector3 end, float radius)
        {
            var u = end - start;
            var v = B - A;
            var w = start - A;
            float a = u.LengthSquared(), b = Vector3.Dot(u, v), c = v.LengthSquared();
            float d = Vector3.Dot(u, w), e = Vector3.Dot(v, w);
            float det = a * c - b * b;
            float s = det > 1e-10f ? Math.Clamp((b * e - c * d) / det, 0, 1) : 0;
            float t = c > 1e-10f ? Math.Clamp((b * s + e) / c, 0, 1) : 0;
            if (a > 1e-10f) s = Math.Clamp((b * t - d) / a, 0, 1);
            return (w + u * s - v * t).Length() - Radius - radius;
        }
    }

    public readonly struct ArmChain
    {
        public readonly Vector3 Shoulder, WristOffset;
        public readonly float Upper, Lower;
        public ArmChain(Vector3 shoulder, Vector3 wristOffset, float upper, float lower)
        {
            Shoulder = shoulder; WristOffset = wristOffset; Upper = upper; Lower = lower;
        }

        public ArmChain Slide(Vector3 displacement) => new(Shoulder, WristOffset + displacement, Upper, Lower);

        // Reserve lateral clearance for the tank and fit the remaining reach
        // in the vertical plane through the grip.
        public Vector3 FitAtSide(Vector3 pivot)
        {
            var center = Shoulder - WristOffset;
            float reach = Math.Max(.001f, Upper + Lower - .008f);
            float x = Math.Clamp(pivot.X - center.X, -reach, reach);
            var delta = new Vector3(0, pivot.Y - center.Y, pivot.Z - center.Z);
            float available = Math.Max(0, reach * reach - x * x);
            if (delta.LengthSquared() > available) delta = Vector3.Normalize(delta) * MathF.Sqrt(available);
            return center + Vector3.UnitX * x + delta;
        }

        public Vector3 Constrain(Vector3 pivot)
        {
            var center = Shoulder - WristOffset;
            var delta = pivot - center;
            float reach = Math.Max(.001f, Upper + Lower - .008f);
            return delta.LengthSquared() <= reach * reach ? pivot : center + Vector3.Normalize(delta) * reach;
        }
    }

    public readonly struct VacGeometry
    {
        public readonly Capsule Barrel, Tank, Torso;
        public VacGeometry(Vector3 rear, Vector3 front, Vector3 waist, Vector3 collar)
        {
            var joint = Vector3.Lerp(rear, front, .36f);
            Barrel = new(joint, front, HoldPose.BarrelRadius);
            Tank = new(rear, joint, HoldPose.TankRadius);
            Torso = new(waist, collar, HoldPose.TorsoRadius);
        }

        public static Vector3 Fit(Vector3 pivot, ArmChain right, ArmChain left)
        {
            for (int i = 0; i < 5; i++)
            {
                var next = right.Constrain(left.Constrain(pivot));
                if ((next - pivot).LengthSquared() < 1e-10f) break;
                pivot = next;
            }
            return pivot;
        }

        public float Clearance(Vector3 a, Vector3 b)
        {
            float r = HoldPose.ArmRadius;
            return Math.Min(Torso.Gap(a, b, r), Math.Min(Barrel.Gap(a, b, r), Tank.Gap(a, b, r)));
        }

        public static VacGeometry Place(ref Vector3 pivot, ArmChain right, ArmChain left,
            Vector3 tail, Vector3 muzzle, Vector3 waist, Vector3 collar)
        {
            pivot = Fit(pivot, right, left);
            var body = new Capsule(waist, collar, HoldPose.TorsoRadius);
            float radius = Math.Max(HoldPose.TankRadius, HoldPose.BarrelRadius);
            for (int i = 0; i < 4; i++)
            {
                float gap = body.Gap(pivot + tail, pivot + muzzle, radius);
                if (gap >= .001f) break;
                // Keep recoil in front of the chest even when the tank tilts down.
                pivot = Fit(pivot + Vector3.UnitZ * (.003f - gap), right, left);
            }
            // The long front handle can exhaust forward reach. In that case carry
            // the tank beside the ribcage instead of driving it through the torso.
            for (int i = 0; i < 5; i++)
            {
                float gap = body.Gap(pivot + tail, pivot + muzzle, radius);
                if (gap >= .001f) break;
                var next = pivot + Vector3.UnitX * (.004f - gap);
                pivot = right.FitAtSide(left.FitAtSide(next));
            }
            // The side fit can lift the stock into the trigger shoulder. Lower
            // the grip along the support arm's reach sphere, retaining lateral clearance.
            float top = right.Shoulder.Y - HoldPose.ArmRadius - HoldPose.TankRadius - HoldPose.StockClearance - tail.Y;
            if (pivot.Y > top && tail.Z < -HoldPose.TankRadius)
            {
                pivot.Y = top;
                var center = left.Shoulder - left.WristOffset;
                for (int i = 0; i < 5; i++)
                {
                    var delta = pivot - center;
                    float reach = left.Upper + left.Lower - .008f;
                    float room = reach * reach - delta.X * delta.X - delta.Y * delta.Y;
                    if (room < 0) { pivot = Fit(pivot, right, left); break; }
                    pivot.Z = Math.Min(pivot.Z, center.Z + MathF.Sqrt(room));
                    pivot = right.Constrain(pivot);
                    float gap = body.Gap(pivot + tail, pivot + muzzle, radius);
                    if (gap >= .001f) break;
                    if (i < 4) pivot.X += .004f - gap;
                }
            }
            return new(pivot + tail, pivot + muzzle, waist, collar);
        }

        // Score the cuff separately from the wrist end that contacts the trigger.
        public static Vector3 Cuff(Vector3 wrist, Vector3 elbow) => Vector3.Lerp(wrist, elbow, .18f);

        // The elbow moves on the circle where the two arm-length spheres intersect.
        // Keep the preferred pole when clear. Otherwise search the outward and lower arcs.
        public Vector3 Elbow(ArmChain arm, Vector3 wrist, int side)
        {
            var delta = wrist - arm.Shoulder;
            float d = Math.Max(.001f, delta.Length());
            var axis = delta / d;
            float along = (arm.Upper * arm.Upper - arm.Lower * arm.Lower + d * d) / (2 * d);
            var center = arm.Shoulder + axis * along;
            float radius = MathF.Sqrt(Math.Max(0, arm.Upper * arm.Upper - along * along));
            var pole = new Vector3(side, -1, -.25f);
            pole -= Vector3.Dot(pole, axis) * axis;
            if (pole.LengthSquared() < 1e-6f) pole = Vector3.Cross(axis, Vector3.UnitZ);
            pole = Vector3.Normalize(pole);
            var tangent = Vector3.Cross(axis, pole);
            var best = center + pole * radius;
            float score = float.NegativeInfinity;
            for (int i = 0; i <= 14; i++)
            {
                float angle = ((i + 1) / 2) * (i % 2 == 0 ? .19f : -.19f);
                var candidate = center + (pole * MathF.Cos(angle) + tangent * MathF.Sin(angle)) * radius;
                var cuff = side > 0 ? Cuff(wrist, candidate) : wrist;
                float gap = Math.Min(Clearance(arm.Shoulder, candidate), Clearance(candidate, cuff));
                float value = Math.Min(.008f, gap) - .002f * Math.Abs(angle);
                if (value > score) { score = value; best = candidate; }
                if (gap >= .008f) break;
            }
            return best;
        }
    }
}

// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using V = System.Numerics.Vector3;
using Q = System.Numerics.Quaternion;

namespace Lycoreia.Players
{
    /// <summary>One-sided stock and shoulder impulses. Restart from the current displacement
    /// so an early follow-up shot cannot reset the wrist or accumulate a permanent offset.</summary>
    public sealed class ShotMotion
    {
        float time = float.PositiveInfinity, from, shoulderFrom;
        public float Kick { get; private set; }
        public float Shoulder { get; private set; }
        public float Distance => Kick * ActionPose.ShotTravel;

        public void Hit()
        {
            from = Kick;
            shoulderFrom = Shoulder;
            time = 0;
        }

        public void Step(float dt)
        {
            if (float.IsPositiveInfinity(time)) return;
            time += dt;
            Kick = Impulse(time, ActionPose.ShotPeak, ActionPose.ShotSettle, from);
            Shoulder = Impulse(time, ActionPose.ShoulderPeak, ActionPose.ShotSettle, shoulderFrom);
            if (Kick == 0 && Shoulder == 0 && time > 0) time = float.PositiveInfinity;
        }

        static float Impulse(float t, float peak, float settle, float start)
        {
            peak = Math.Max(.005f, peak);
            if (t < peak)
            {
                float u = t / peak;
                return start + (1 - start) * u * u * (3 - 2 * u);
            }
            // Zero velocity at the crest and rest. The monotone tail cannot cross zero.
            float x = Math.Clamp((t - peak) / Math.Max(.01f, settle - peak), 0, 1);
            return (1 - x) * (1 - x) * (1 - x) * (1 + 3 * x);
        }

        public Q Clavicle(V offset, float weight)
        {
            var axis = V.Cross(offset, V.UnitY - .25f * V.UnitZ);
            if (axis.LengthSquared() < 1e-8f) return Q.Identity;
            float lift = (.7f * Kick + .3f * Shoulder) * weight * ActionPose.ClavicleLift;
            return Q.CreateFromAxisAngle(V.Normalize(axis), lift * MathF.PI / 180);
        }

        // Apply after the slow carrying pose has been fitted. Feeding a sharp rearward
        // impulse into the ordinary reach fit lets stock clearance erase it.
        public VacGeometry Apply(VacGeometry rig, ref V grip, V forward, V up, ArmChain right, ArmChain left)
        {
            if (Kick <= 0) return rig;
            float rise = MathF.Tan(Math.Clamp(ActionPose.ShotRise, 0, 35) * MathF.PI / 180);
            var delta = (up * rise - forward) * Distance;
            var stock = rig.Tank;
            // A downward aim raises the stock toward the trigger shoulder. Let
            // the arm absorb the rise before steering the tank around the ribs.
            for (int i = 0; i < 4; i++)
            {
                var shifted = new Capsule(stock.A + delta, stock.B + delta, stock.Radius);
                float shoulder = shifted.Gap(right.Shoulder, right.Shoulder, HoldPose.ArmRadius);
                float body = rig.Torso.Gap(shifted.A, rig.Barrel.B + delta, stock.Radius);
                float margin = .012f * Kick;
                if (shoulder >= margin && body >= 0) break;
                delta.Y -= Math.Max(0, margin - shoulder);
                delta.X += Math.Max(0, .001f - body);
            }
            var target = grip + delta;
            target = VacGeometry.Fit(target, right, left);
            delta = target - grip;
            grip = target;
            return new(stock.A + delta, rig.Barrel.B + delta, rig.Torso.A, rig.Torso.B);
        }
    }

    /// <summary>The barrel inherits the coil phase. Only the flaps have an independent clip.</summary>
    public sealed class NozzleMotion
    {
        readonly VacMechanism motor;
        internal NozzleMotion(VacMechanism motor) => this.motor = motor;
        float flap, remaining, duration, brakeSpeed;
        bool ejecting;
        float age = float.PositiveInfinity, strength, previousWidth, previousLength;
        public float BarrelAngle => motor.Rotation;
        public float FlapAngle => flap;
        public float Width { get; private set; } = 1;
        public float Length { get; private set; } = 1;

        internal void Fire(bool empty)
        {
            age = 0;
            strength = empty ? ActionPose.EmptyPop : 1;
            previousWidth = Width;
            previousLength = Length;
        }

        internal void Step(float dt, int mode)
        {
            // anim_vac_flaps_active runs backwards once per second. Preserve its
            // phase on release and on entry to the faster forward eject clip.
            if (mode != 0)
            {
                ejecting = mode > 0;
                float speed = ejecting ? ActionPose.FlapSpeed : -ActionPose.SuctionFlapSpeed;
                flap = (flap + speed * dt) % 360;
                if (flap < 0) flap += 360;
                remaining = duration = 0;
            }
            else if (ejecting && flap != 0)
            {
                if (duration == 0)
                {
                    brakeSpeed = Math.Max(1, ActionPose.FlapSpeed);
                    duration = remaining = 2 * (360 - flap) / brakeSpeed;
                }
                remaining = Math.Max(0, remaining - dt);
                flap = remaining == 0 ? 0 : 360 - .5f * brakeSpeed * remaining * remaining / duration;
            }
            if (float.IsPositiveInfinity(age)) return;
            age += dt;
            float t = age * Math.Max(.01f, ActionPose.PopSpeed);
            var scale = Sample(t);
            float entry = Math.Min(1, t / .016f);
            Width = previousWidth * (1 - entry) + (1 + scale.X * strength * ActionPose.PopWidth) * entry;
            Length = previousLength * (1 - entry) + (1 + scale.Y * strength * ActionPose.PopLength) * entry;
            if (t >= .23f)
                age = float.PositiveInfinity;
        }

        // VacBlowStart_SR2 radial and axial scale deltas. Blend the entry from
        // the current pose and shorten the long mode exit for discrete shots.
        static readonly V[] Keys =
        {
            new(.06688f, .01266f, .016f),
            new(.05781f, .02712f, 1f / 30),
            new(.04366f, .04701f, 2f / 30),
            new(.01722f, .08001f, 3f / 30),
            new(-.07614f, .17912f, 4f / 30),
            new(0, 0, .23f)
        };

        static V Sample(float t)
        {
            if (t <= Keys[0].Z) return Keys[0];
            for (int i = 1; i < Keys.Length; i++)
            {
                var a = Keys[i - 1];
                var b = Keys[i];
                if (t >= b.Z) continue;
                float u = (t - a.Z) / (b.Z - a.Z);
                return V.Lerp(a, b, u * u * (3 - 2 * u));
            }
            return default;
        }

        // Offset in part coordinates that leaves the chosen point invariant under R*S.
        public static V Compensation(V pivot, Q rotation, V scale) => pivot - V.Transform(pivot * scale, rotation);
    }
}

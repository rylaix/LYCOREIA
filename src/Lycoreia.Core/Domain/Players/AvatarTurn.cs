// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using static Lycoreia.Players.AvatarSmoother;

namespace Lycoreia.Players
{
    public static class MotionPose
    {
        public static float TurnThreshold = 38, HipRate = 11, MovingRate = 19, StepTime = .29f, StepLift = .035f;
        public static float MaxHipDrop = .016f, HeadLead = 3;
        public static float StepAngle = 46, SettleAngle = 30, PivotSpeed = 150;
        public static float TwistLimit = 64, StanceError = .09f, StopDelay = .20f, PlantBlend = .18f;
        public static float TurnLean = 4, StrafeLean = 6, AimLimit = 50, AimSpeed = 360;
    }

    public sealed class AvatarTurn
    {
        bool initialized, following;
        float speed, previous;
        public float Hips, Aim, Lean, Lead;
        public static (float spine, float chest, float neck, float head) Split(float angle, float lead = 0)
        {
            float a = Math.Clamp(angle, -85, 85);
            float chest = a * .46f, head = a * .13f;
            // Transfer twist from the chest to the head during the first part of a flick.
            float lag = Math.Clamp(lead, Math.Max(chest - 41, -26 - head), Math.Min(chest + 41, 26 - head));
            return (a * .32f, chest - lag, a * .09f, head + lag);
        }

        public static float SupportDrop(float x, float height, float z, float reach)
            => Math.Max(0, height - MathF.Sqrt(Math.Max(0, reach * reach - x * x - z * z)));

        public static (float travel, float lift) FootArc(float t)
        {
            float u = t * t * (3 - 2 * t);
            return (u, 4 * u * (1 - u) * MotionPose.StepLift);
        }

        public void Step(float body, float look, bool moving, float strafe, float dt, StanceSteps stance = null)
        {
            if (!initialized) { Hips = body; previous = look; Aim = DeltaAngle(body, look); initialized = true; }
            if (dt <= 0) return;
            float error = DeltaAngle(Hips, look);
            if (moving || Math.Abs(error) > MotionPose.TurnThreshold) following = true;
            if (following)
            {
                // Exact critical spring for a fixed target over this frame.
                float w = Math.Max(1, moving ? MotionPose.MovingRate : MotionPose.HipRate);
                float decay = MathF.Exp(-w * dt), b = speed - w * error;
                float travel = error + (b * dt - error) * decay;
                float maxTravel = Math.Max(1, MotionPose.PivotSpeed) * dt;
                if (!moving) travel = Math.Clamp(travel, -maxTravel, maxTravel);
                if (!moving && stance != null) travel = stance.LimitTravel(Hips, travel);
                Hips = Normalize(Hips + travel);
                speed = (speed - w * b * dt) * decay;
                if (!moving && Math.Abs(error) < .6f && Math.Abs(speed) < 3) { following = false; speed = 0; }
            }
            // Preserve the signed arc across 0/360. Unspent yaw belongs to the
            // root, even when the planted ankle has exhausted its normal travel.
            float limit = Math.Clamp(MotionPose.AimLimit, 1, 85);
            float rate = Math.Max(1, MotionPose.AimSpeed) * dt;
            float residual = DeltaAngle(Hips, look);
            float requested = Aim + DeltaAngle(Aim, residual);
            Aim = Math.Clamp(Aim + Math.Clamp(requested - Aim, -rate, rate), -limit, limit);
            if (Math.Abs(Aim - residual) > .0001f)
            {
                Hips = Normalize(look - Aim);
                float cap = Math.Max(1, MotionPose.PivotSpeed);
                speed = Math.Clamp(speed, -cap, cap);
                following = true;
            }
            float flick = Math.Clamp(DeltaAngle(previous, look) / (360 * dt), -1, 1);
            Lead += (MotionPose.HeadLead * flick - Lead) * (1 - MathF.Exp(-16 * dt));
            previous = look;
            if (!float.IsFinite(strafe)) strafe = 0;
            float lean = -MotionPose.TurnLean * flick - MotionPose.StrafeLean * Math.Clamp(strafe, -1, 1);
            Lean += (lean - Lean) * (1 - MathF.Exp(-10 * dt));
        }
    }

    /// <summary>One swing at a time. A quiet heading can finish a turn below the travelling threshold.</summary>
    public sealed class StanceSteps
    {
        float left, right, lastYaw, quiet;
        int side, lastSide;
        public int Count { get; private set; }
        public float Phase { get; private set; }

        public void Plant(float yaw)
        {
            left = right = lastYaw = yaw;
            side = lastSide = 0;
            quiet = Phase = 0;
        }

        public float LimitTravel(float yaw, float travel)
        {
            if (travel == 0) return 0;
            // Brake against the supporting ankle. The swinging foot is already
            // following a landing target and must not hold up the next transfer.
            float sign = Math.Sign(travel);
            float twist = Math.Max(side == -1 ? 0 : sign * DeltaAngle(left, yaw),
                                   side == 1 ? 0 : sign * DeltaAngle(right, yaw));
            float room = Math.Max(0, Math.Max(MotionPose.TwistLimit, MotionPose.StepAngle + 2) - twist);
            return sign * Math.Min(room, Math.Abs(travel) * Math.Clamp(room / 18, 0, 1));
        }

        public static float Slip(float foot, float yaw)
        {
            float twist = DeltaAngle(foot, yaw);
            float limit = Math.Clamp(MotionPose.TwistLimit, 1, 85);
            return twist - Math.Clamp(twist, -limit, limit);
        }

        public int Advance(float yaw, bool idle, float dt, float leftDistance = 0, float rightDistance = 0, float leftAngle = 0, float rightAngle = 0)
        {
            left = Normalize(left + Slip(left, yaw));
            right = Normalize(right + Slip(right, yaw));
            quiet = Math.Abs(DeltaAngle(lastYaw, yaw)) < 6 * dt ? quiet + dt : 0;
            lastYaw = yaw;
            if (side == 0 && idle)
            {
                float l = DeltaAngle(left, yaw), r = DeltaAngle(right, yaw);
                float threshold = quiet >= .12f ? MotionPose.SettleAngle : MotionPose.StepAngle;
                bool leftOff = leftDistance >= MotionPose.StanceError || Math.Max(leftAngle, Math.Abs(l)) >= threshold;
                bool rightOff = rightDistance >= MotionPose.StanceError || Math.Max(rightAngle, Math.Abs(r)) >= threshold;
                if (leftOff || rightOff)
                {
                    if (leftOff != rightOff) side = leftOff ? -1 : 1;
                    else if (lastSide != 0) side = -lastSide;
                    else if (Math.Abs(leftDistance - rightDistance) > .01f) side = leftDistance > rightDistance ? -1 : 1;
                    else side = l < 0 ? -1 : 1;
                    Phase = 0;
                    Count++;
                }
            }
            if (side == 0) return 0;
            Phase = Math.Min(1, Phase + dt / Math.Max(.04f, MotionPose.StepTime));
            int active = side;
            if (Phase >= 1)
            {
                if (side < 0) left = yaw; else right = yaw;
                lastSide = side;
                side = 0;
            }
            return active;
        }
    }

    public sealed class PlantTransition
    {
        float still, blend;
        public float Weight => blend * blend * (3 - 2 * blend);
        public bool Settled => still >= MotionPose.StopDelay;
        public void Reset() => still = blend = 0;
        public void Step(bool groundedIdle, float dt)
        {
            still = groundedIdle ? still + dt : 0;
            blend = Math.Clamp(blend + (Settled ? dt : -dt) / Math.Max(.04f, MotionPose.PlantBlend), 0, 1);
        }
    }
}

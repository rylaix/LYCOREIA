// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Net.Messages;

namespace Lycoreia.Players
{
    public static class ActionPose
    {
        public static float PumpScale = 1, PumpSpeed = 1, CoilSpeed = 1360, ShotDuration = .24f;
        public static float ShotPeak = .028f, ShotSettle = .212f, ShotTravel = .14f, ShotRise = 12;
        public static float ShoulderPeak = .052f, ShoulderKick = 4.5f, HeadStability = .9f, ClavicleLift = 13;
        public static float SuctionFlapSpeed = 360, FlapSpeed = 720, EmptyPop = .4f;
        public static float PopSpeed = 1, PopWidth = 1, PopLength = 1;
        public static float SwitchPeak = .23f, SwitchRoll = -24, SwitchDip = -8;
        public static float PulsePeak = .095f, PulseTravel = .1f, PulseRise = 9;
        public static float VacReach = .035f, VacLean = 3, JetLean = 12, JetDrop = .06f;
    }

    public sealed class AvatarActions
    {
        // Damped sine. The first crest occurs at pi/4, the return is 4%.
        struct Response
        {
            float x, v;
            public void Hit() => v = Math.Clamp(v + 2.8f, 1, 3.5f);
            public float Advance(float dt, float peak)
            {
                float t = .7853982f * dt / Math.Max(.01f, peak);
                float e = MathF.Exp(-t), c = MathF.Cos(t), s = MathF.Sin(t);
                float start = x;
                x = e * (start * c + (v + start) * s);
                v = e * (v * c - (v + 2 * start) * s);
                return Math.Clamp(x, -.2f, 1.45f);
            }
        }

        public readonly VacMechanism Vac = new();
        public readonly ShotMotion Shot = new();
        Response pulse, swap;
        float hold, thrust, clock, jetLife, suctionLife;
        public void RefreshSuction() => suctionLife = .5f;
        public float CarryTravel, Lift, Pitch, Roll, Bend;
        public float Travel => CarryTravel - Shot.Distance;
        public float Jolt => Shot.Shoulder * ActionPose.ShoulderKick;
        public void Jet() => jetLife = .28f;
        public void Trigger(PlayerFxKind kind)
        {
            switch (kind)
            {
                case PlayerFxKind.Shoot: Shot.Hit(); Vac.Fire(false); break;
                case PlayerFxKind.ShootEmpty: Vac.Fire(true); break;
                case PlayerFxKind.SlotChange: swap.Hit(); Vac.Switch(); break;
                case PlayerFxKind.Shockwave: pulse.Hit(); break;
                case PlayerFxKind.RunStart: RefreshSuction(); break;
                case PlayerFxKind.RunEnd: suctionLife = 0; break;
            }
        }
        public void Step(float dt)
        {
            // A missing run-end must not extend suction past the pose timeout.
            float active = Math.Min(dt, suctionLife);
            if (active > 0) Vac.Step(active, true);
            if (dt > active) Vac.Step(dt - active, false);
            Shot.Step(dt);
            float wave = pulse.Advance(dt, ActionPose.PulsePeak);
            float change = swap.Advance(dt, ActionPose.SwitchPeak);
            float blend = 1 - MathF.Exp(-12 * dt);
            suctionLife = Math.Max(0, suctionLife - dt);
            hold += ((suctionLife > 0 ? 1 : 0) - hold) * blend;
            thrust += ((jetLife > 0 ? 1 : 0) - thrust) * blend;
            jetLife = Math.Max(0, jetLife - dt);
            clock = (clock + dt * 25) % (2 * MathF.PI);
            float strain = hold * MathF.Sin(clock);
            CarryTravel = Math.Clamp(ActionPose.VacReach * hold - ActionPose.PulseTravel * wave, -.14f, .08f);
            Lift = .003f * strain - ActionPose.JetDrop * thrust;
            Pitch = Math.Clamp(ActionPose.SwitchDip * change - ActionPose.PulseRise * wave, -16, 14);
            Roll = ActionPose.SwitchRoll * change + strain;
            Bend = Math.Clamp(ActionPose.VacLean * hold + ActionPose.JetLean * thrust - 6 * wave - Jolt, -10, 16);
        }
    }
}

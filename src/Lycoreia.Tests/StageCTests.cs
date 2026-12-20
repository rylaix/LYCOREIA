// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Net;
using Lycoreia.Players;

namespace Lycoreia.Tests
{
    static class StageCTests
    {
        public static void Register()
        {
            T.Test("avatar/quiet stance, one alternating pair and no jitter steps", () =>
            {
                foreach (int hz in new[] { 30, 60, 144 })
                {
                    float dt = 1f / hz;
                    var turn = new AvatarTurn();
                    var steps = new StanceSteps();
                    steps.Plant(0);
                    int previous = 0;
                    for (int i = 0; i < hz * 4; i++)
                    {
                        float look = (i < hz ? 25 : 110) + MathF.Sin(i * 1.7f);
                        turn.Step(0, look, false, 0, dt);
                        int leg = steps.Advance(turn.Hips, true, dt);
                        if (i < hz) T.Eq(0, steps.Count);
                        if (leg != 0 && steps.Phase >= 1)
                        {
                            T.True(leg != previous);
                            previous = leg;
                        }
                    }
                    T.Eq(2, steps.Count);
                }
            });
            T.Test("avatar/finite capsule distance and grip reach", () =>
            {
                var x = System.Numerics.Vector3.UnitX;
                var y = System.Numerics.Vector3.UnitY;
                var c = new Capsule(-x, x, .1f);
                T.True(c.Gap(y, -y, .05f) < -.149f);
                T.True(c.Gap(x * 2, x * 3, .05f) > .84f);
                T.True(Math.Abs(c.Gap(y, y, .05f) - .85f) < .001f);
                var r = new ArmChain(.18f * x, -.05f * y, .26f, .24f);
                var l = new ArmChain(-.18f * x, -.09f * x + .19f * System.Numerics.Vector3.UnitZ, .26f, .24f);
                var pivot = VacGeometry.Fit(.38f * System.Numerics.Vector3.UnitZ, r, l);
                T.True((pivot + l.WristOffset - l.Shoulder).Length() < .5f);
                T.True((pivot + r.WristOffset - r.Shoulder).Length() < .5f);
            });
            T.Test("avatar/idle seam, movement pickup and flick recovery", () =>
            {
                foreach (int hz in new[] { 30, 60, 144 })
                {
                    float dt = 1f / hz;
                    var turn = new AvatarTurn();
                    for (int i = 0; i < hz; i++) turn.Step(350, 15, false, 0, dt);
                    T.Eq(350f, turn.Hips);
                    T.Eq(25f, turn.Aim);
                    for (int i = 0; i < hz; i++) turn.Step(15, 15, true, 1, dt);
                    T.True(Math.Abs(turn.Hips - 15) < .02 && turn.Lean < -5);
                    for (int i = 0; i < hz * 2; i++)
                    {
                        float previous = turn.Hips;
                        turn.Step(155, 155, false, 0, dt);
                        float twist = AvatarSmoother.DeltaAngle(turn.Hips, 155);
                        T.True(Math.Abs(twist) <= MotionPose.AimLimit + .001f);
                        if (i > 0) T.True(Math.Abs(AvatarSmoother.DeltaAngle(previous, turn.Hips)) <= MotionPose.PivotSpeed * dt + .001f);
                        var (s, c, n, h) = AvatarTurn.Split(turn.Aim, turn.Lead);
                        T.True(Math.Abs(s + c + n + h - turn.Aim) < .001);
                        T.True(Math.Abs(s) < 28 && Math.Abs(c) <= 41 && Math.Abs(n) < 8 && Math.Abs(h) <= 26);
                    }
                    T.True(Math.Abs(turn.Hips - 155) < .6 && Math.Abs(turn.Lean) < .01);
                }
            });
            T.Test("avatar/stance reach and landing over a turning stride", () =>
            {
                const float reach = .75f;
                float last = 0;
                for (int i = 0; i <= 60; i++)
                {
                    double radians = Math.PI * i / 180;
                    float x = .15f * (float)Math.Cos(radians), z = .15f * (float)Math.Sin(radians);
                    float drop = AvatarTurn.SupportDrop(x - .15f, reach, z, reach);
                    T.True(drop <= MotionPose.MaxHipDrop);
                    double distance = Math.Sqrt(Math.Pow(x - .15, 2) + z * z + Math.Pow(reach - drop, 2));
                    T.True(distance <= reach + .00001);
                    var (u, lift) = AvatarTurn.FootArc(i / 60f);
                    T.True(u >= last && u <= 1);
                    if (i == 0 || i == 60) T.Eq(0f, lift);
                    else T.True(lift > 0);
                    last = u;
                }
                T.Eq(1f, last);
            });
            T.Test("avatar/shot peak, stacking and flight expiry", () =>
            {
                var a = new AvatarActions();
                a.Trigger(Lycoreia.Net.Messages.PlayerFxKind.Shoot);
                float peak = 0; int time = 0;
                for (int i = 1; i <= 250; i++)
                {
                    a.Step(.001f);
                    if (a.Travel < peak) { peak = a.Travel; time = i; }
                }
                T.True(time >= 16 && time <= 34 && peak < -.12f && Math.Abs(a.Travel) < .005);
                for (int i = 0; i < 80; i++)
                {
                    a.Trigger(Lycoreia.Net.Messages.PlayerFxKind.Shoot);
                    a.Jet(); a.Step(.03f);
                    T.True(a.Travel >= -.14f && Math.Abs(a.Pitch) <= 16);
                }
                T.True(a.Lift < -.04);
                for (int i = 0; i < 120; i++) a.Step(1f / 60);
                T.True(Math.Abs(a.Bend) + Math.Abs(a.Lift) + Math.Abs(a.Travel) < .001);
            });
            T.Test("avatar/smoother interpolates one period behind, extrapolates past the newest, blends and snaps", () =>
            {
                var s = new AvatarSmoother(); T.False(s.HasState);
                s.Push(0.00, new Vec3(0, 0, 0), 0, 0); s.Push(0.05, new Vec3(1, 0, 0), 10, 0);
                var (p0, y0, _) = s.Target(0.05); T.True(Math.Abs(p0.X - 1f) < 1e-4f, "at the newest " + p0.X);
                var (p1, _, _) = s.Target(0.075); T.True(Math.Abs(p1.X - 1.5f) < 1e-3f, "extrapolated unclamped " + p1.X);
                for (int i = 0; i < 60; i++) s.Step(0.05, 1f / 60f);
                T.True(Math.Abs(s.Position.X - 1f) < 0.01f, "blended to target " + s.Position.X);
                s.Push(0.10, new Vec3(10, 0, 0), 10, 0); s.Step(0.10, 0.001f); T.True(s.Position.X > 9.9f, "more than 3 m off snaps");
                s.Push(0.15, new Vec3(float.NaN, 0, 0), 0, 0); s.Step(0.15, 0.01f); T.True(float.IsFinite(s.Position.X), "non-finite ignored");
            });
            T.Test("avatar/angles take the shortest arc", () =>
            {
                T.Eq(20f, AvatarSmoother.DeltaAngle(350, 10)); T.Eq(-20f, AvatarSmoother.DeltaAngle(10, 350)); T.Eq(180f, AvatarSmoother.DeltaAngle(0, 180));
                var s = new AvatarSmoother(); s.Push(0, Vec3.Zero, 350, 0); s.Push(0.05, Vec3.Zero, 10, 0);
                for (int i = 0; i < 30; i++) s.Step(0.05, 1f / 60f);
                T.True(s.Yaw < 15 || s.Yaw > 355, "went through 0, not around " + s.Yaw);
            });
            T.Test("avatar/visibility needs the same known scene group", () =>
            {
                T.True(AvatarRules.Visible(3, 3)); T.False(AvatarRules.Visible(3, 4)); T.False(AvatarRules.Visible(-1, -1), "unknown hides"); T.False(AvatarRules.Visible(-1, 3));
            });
            T.Test("avatar/nametag: smaller up close, constant screen size from 10 m growing to ~1.35x at 80 m, peak 1.7x, shrinks past 120 m", () =>
            {
                T.True(AvatarRules.NametagScale(2) >= AvatarRules.MinWorldScale && AvatarRules.NametagScale(2) < AvatarRules.NametagScale(9), "smaller up close");
                T.True(Math.Abs(AvatarRules.ScreenFactor(10) - 1f) < 1e-3f); T.True(Math.Abs(AvatarRules.ScreenFactor(80) - 1.35f) < 1e-3f);
                float peak = 0; for (float d = 10; d < 400; d += 1) peak = Math.Max(peak, AvatarRules.ScreenFactor(d));
                T.True(peak <= 1.7f + 1e-3f && peak >= 1.69f, "peak " + peak); T.True(AvatarRules.ScreenFactor(200) < AvatarRules.ScreenFactor(120), "shrinks past 120 m");
                T.True(AvatarRules.NametagScale(float.NaN) == AvatarRules.MinWorldScale);
            });
        }
    }
}

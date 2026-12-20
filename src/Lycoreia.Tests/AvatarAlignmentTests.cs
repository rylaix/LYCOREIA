// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Numerics;
using Lycoreia.Players;

namespace Lycoreia.Tests
{
    public static class AvatarAlignmentTests
    {
        public static void Register()
        {
            T.Test("avatar/mesh crown above bore and support below in any exported rotation", () =>
            {
                foreach (float roll in new[] { 0f, .8f, MathF.PI, -2f })
                {
                    var q = Quaternion.CreateFromYawPitchRoll(.45f, -.3f, roll);
                    Vector3 Point(float y, float z) => Vector3.Transform(new Vector3(0, y, z), q) + Vector3.One;
                    var crown = Vector3.Transform(Vector3.UnitY, q);
                    var tank = Point(0, -.05f);
                    var barrel = Point(0, .35f);
                    var grip = Point(.1f, 0);
                    var bar = Point(-.14f, .22f);
                    T.True(Vector3.Dot(VacAim.MeshUp(tank, barrel, grip), crown) > .9999f);
                    T.True(Vector3.Dot(VacAim.MeshUp(tank, barrel, grip, bar), bar - barrel) < -.13f);
                    T.True(Vector3.Dot(VacAim.MeshUp(tank, barrel, Point(-.04f, 0), bar), crown) > .9999f);
                }
            });
            T.Test("avatar/third-person convergence across the camera grid", () =>
            {
                const float rad = MathF.PI / 180;
                foreach (int pitch in new[] { -60, 0, 60 })
                foreach (int yaw in new[] { -60, 0, 60 })
                {
                    var q = Quaternion.CreateFromYawPitchRoll(yaw * rad, pitch * rad, 0);
                    var ray = Vector3.Transform(Vector3.UnitZ, q);
                    var eye = new Vector3(0, 1.55f, 0);
                    var muzzle = new Vector3(.06f, 1.12f, .28f) + ray * .4f;
                    var line = VacAim.Direction(eye, ray, muzzle);
                    T.True(Vector3.Dot(ray, line) > MathF.Cos(2 * rad));
                    var miss = Vector3.Cross(eye + ray * HoldPose.AimDistance - muzzle, line).Length();
                    T.True(miss < .0001f);
                }
            });
            T.Test("avatar/stop blend releases smoothly and repairs a stranded stride", () =>
            {
                foreach (int hz in new[] { 30, 60, 144 })
                {
                    float dt = 1f / hz;
                    var blend = new PlantTransition();
                    var stance = new StanceSteps();
                    stance.Plant(0);
                    float left = .23f, right = .19f;
                    for (int i = 0; i < hz * 2; i++)
                    {
                        float before = blend.Weight;
                        blend.Step(i < hz * 1.5f, dt);
                        T.True(Math.Abs(blend.Weight - before) <= 9 * dt);
                        if (i < hz * .15f) T.Eq(0f, blend.Weight);
                        int side = stance.Advance(0, blend.Settled, dt, left, right);
                        if (stance.Phase == 1 && side == -1) left = 0;
                        if (stance.Phase == 1 && side == 1) right = 0;
                    }
                    T.Eq(2, stance.Count);
                    T.Eq(0f, left + right + blend.Weight);
                    T.True(stance.Advance(0, true, dt, leftAngle: 55) == -1);
                }
            });
            T.Test("avatar/plant limits hip travel through a quarter turn", () =>
            {
                foreach (int hz in new[] { 30, 60, 144 })
                foreach (int angle in new[] { 25, 90, -90 })
                {
                    float dt = 1f / hz, left = 0, right = 0, peak = 0;
                    var stance = new StanceSteps();
                    var turn = new AvatarTurn();
                    stance.Plant(0);
                    for (int i = 0; i < 3 * hz; i++)
                    {
                        turn.Step(0, angle, false, 0, dt, stance);
                        float l = Math.Abs(AvatarSmoother.DeltaAngle(left, turn.Hips));
                        float r = Math.Abs(AvatarSmoother.DeltaAngle(right, turn.Hips));
                        float Offset(float twist) => .3f * MathF.Sin(twist * MathF.PI / 360);
                        int side = stance.Advance(turn.Hips, true, dt, Offset(l), Offset(r));
                        peak = Math.Max(peak, side < 0 ? r : side > 0 ? l : Math.Max(l, r));
                        if (side < 0 && stance.Phase == 1) left = turn.Hips;
                        if (side > 0 && stance.Phase == 1) right = turn.Hips;
                    }
                    T.True(peak <= MotionPose.TwistLimit + .01f);
                    if (angle == 25) T.Eq(0, stance.Count);
                    else
                    {
                        T.True(stance.Count is 2 or 3);
                        T.True(Math.Abs(AvatarSmoother.DeltaAngle(turn.Hips, angle)) < 1);
                    }
                }
            });
        }
    }
}

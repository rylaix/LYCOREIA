// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;
using Lycoreia.Net.Messages;
using Lycoreia.Players;

namespace Lycoreia.Tests
{
    public static class VacMechanismTests
    {
        public static void Register()
        {
            T.Test("avatar/pump follows the VacReload_SR2 sleeve track and returns to rest", () =>
            {
                var a = new AvatarActions();
                a.Trigger(PlayerFxKind.SlotChange);
                // Independent samples from the streamed position curves between clip frames.
                var samples = new (int ms, float pull, float lift)[]
                {
                    (33, .01334f, .01546f), (67, .09866f, .03646f), (100, .29598f, .03655f),
                    (111, .31071f, .03657f), (166, .29501f, .03655f), (200, .26440f, .03654f),
                    (233, .17978f, .03648f), (267, .06705f, .03610f), (300, 0, 0),
                    (311, -.00503f, -.00269f), (334, 0, 0)
                };
                int last = 0;
                foreach (var (ms, pull, lift) in samples)
                {
                    a.Step((ms - last) * .001f);
                    last = ms;
                    var slide = a.Vac.Slide;
                    T.True(Math.Abs(slide.Z + pull) < .0001f && Math.Abs(slide.Y - lift) < .0001f);
                    T.True(slide.X == 0 && a.Vac.Rotation == 0);
                }
                T.True(a.Vac.Slide == default);
            });
            T.Test("avatar/loaded and dry shots share spiral motion and differ in recoil", () =>
            {
                var loaded = new AvatarActions();
                var dry = new AvatarActions();
                loaded.Step(1);
                dry.Step(1);
                loaded.Trigger(PlayerFxKind.Shoot);
                dry.Trigger(PlayerFxKind.ShootEmpty);
                var coil = loaded.Vac;
                float total = 0;
                for (int i = 1; i <= 150; i++)
                {
                    float last = coil.Rotation;
                    loaded.Step(.01f);
                    dry.Step(.01f);
                    float delta = AvatarSmoother.DeltaAngle(last, coil.Rotation);
                    T.True(delta >= -.001f && delta <= 13.601f);
                    total += delta;
                    T.True(coil.Rotation == dry.Vac.Rotation && coil.Color == dry.Vac.Color);
                    T.True(dry.Travel == 0 && dry.Bend == 0 && dry.Pitch == 0);
                    if (i == 6) T.True(loaded.Travel < -.05f);
                    if (i == 24) T.True(Math.Abs(total - 326.4f) < .02f && Math.Abs(coil.Color - .98f) < .001f);
                    if (i >= 48) T.True(Math.Abs(coil.Color - .5f) < .0001f);
                    if (i > 124) T.True(Math.Abs(delta) < .001f);
                }
                T.True(total > 1006 && total < 1008);
            });
            T.Test("avatar/repeated strokes and firing settle at different frame rates", () =>
            {
                foreach (int hz in new[] { 30, 60, 144 })
                {
                    var a = new AvatarActions();
                    a.Step(1);
                    float spin = 0;
                    for (int i = 0; i < 4 * hz; i++)
                    {
                        if (i < 2 * hz && i % (hz / 8) == 0)
                        {
                            var position = a.Vac.Slide;
                            a.Trigger(PlayerFxKind.SlotChange);
                            T.True(position == a.Vac.Slide);
                            a.Trigger(i < hz ? PlayerFxKind.ShootEmpty : PlayerFxKind.Shoot);
                        }
                        float angle = a.Vac.Rotation;
                        a.Step(1f / hz);
                        spin += AvatarSmoother.DeltaAngle(angle, a.Vac.Rotation);
                        T.True(a.Vac.Slide.Length() < .314f && a.Vac.Color >= .5f && a.Vac.Color <= 1);
                        if (i == hz) T.True(a.Vac.Color == 1 && spin > 1359);
                    }
                    T.True(a.Vac.Slide == default && a.Vac.Color == .5f);
                    float stopped = a.Vac.Rotation;
                    a.Step(.1f);
                    T.Eq(stopped, a.Vac.Rotation);
                    a.RefreshSuction();
                    a.Step(.1f);
                    T.True(a.Vac.Color < .5f && AvatarSmoother.DeltaAngle(stopped, a.Vac.Rotation) < 0);
                }
            });
            T.Test("avatar/suction inherits warm and cold vac motor timing", () =>
            {
                var a = new AvatarActions();
                a.Trigger(PlayerFxKind.RunStart);
                a.Step(.1f);
                // Intensity ramps with avatar age. The 0.4 s timer starts beyond
                // the last suction wind-up key, even on the first frame.
                T.True(Math.Abs(a.Vac.Rotation + 13.6f) < .001f);
                a.Trigger(PlayerFxKind.RunEnd);
                a.Step(1);
                a.Trigger(PlayerFxKind.RunStart);
                float start = a.Vac.Rotation;
                a.Step(.1f);
                T.True(Math.Abs(AvatarSmoother.DeltaAngle(start, a.Vac.Rotation) + 136) < .001f);
                a.Trigger(PlayerFxKind.RunEnd);
                var stop = a.Vac.Rotation;
                a.Step(.5f);
                // Short suction exits from curve time 0.5. Integrated coast is 127.73 degrees.
                T.True(Math.Abs(AvatarSmoother.DeltaAngle(stop, a.Vac.Rotation) + 127.73f) < .05f);
                float end = a.Vac.Rotation;
                a.Step(.1f);
                T.Eq(end, a.Vac.Rotation);
            });
            T.Test("avatar/lost run-end coasts from the last suction pose timeout", () =>
            {
                var timeout = new AvatarActions();
                var explicitEnd = new AvatarActions();
                timeout.Step(1);
                explicitEnd.Step(1);
                timeout.RefreshSuction();
                explicitEnd.Trigger(PlayerFxKind.RunStart);
                timeout.Step(.7f);
                explicitEnd.Step(.5f);
                explicitEnd.Trigger(PlayerFxKind.RunEnd);
                explicitEnd.Step(.2f);
                T.True(Math.Abs(timeout.Vac.Rotation - explicitEnd.Vac.Rotation) < .001f);
                timeout.Step(.7f);
                var end = timeout.Vac.Rotation;
                timeout.Step(.2f);
                T.True(Math.Abs(timeout.Vac.Rotation - end) < .001f && timeout.Vac.Color == .5f);
            });
            T.Test("avatar/shot wins over live suction then returns to the same motor", () =>
            {
                var a = new AvatarActions();
                a.Step(1);
                a.RefreshSuction();
                a.Step(.1f);
                var start = a.Vac.Rotation;
                a.Trigger(PlayerFxKind.ShootEmpty);
                T.Eq(start, a.Vac.Nozzle.BarrelAngle);
                a.Step(.25f);
                // 240 ms forward followed by 10 ms in reverse within the same frame.
                T.True(Math.Abs(a.Vac.Rotation - start - 312.8f) < .01f);
                T.True(Math.Abs(a.Vac.Nozzle.FlapAngle - 133.2f) < .01f);
                T.True(a.Vac.Nozzle.Length == 1 && a.Travel >= 0);
            });
            foreach (int hz in new[] { 30, 60, 144 })
                T.Test($"avatar/suction, coast and immediate expel preserve phase and tip at {hz} Hz",
                    () => SuctionReplay(hz));
        }

        static void SuctionReplay(int hz)
        {
            var a = new AvatarActions();
            a.Step(1);
            var motor = a.Vac;
            var nozzle = motor.Nozzle;
            var pivot = new V(.012f, -.009f, .27505f);
            var frame = Q.CreateFromYawPitchRoll(.61f, -.4f, .12f);
            var anchor = new V(.24f, 1.18f, .52f);
            var tip = anchor + V.Transform(pivot, frame);
            float drift = 0, coast = 0;
            for (int i = 0; i < 6 * hz; i++)
            {
                bool suction = i < hz || i >= 3 * hz && i < 4 * hz;
                if (suction && (i == 0 || i * 10 / hz != (i - 1) * 10 / hz)) a.RefreshSuction();
                if (i == hz || i == 4 * hz) a.Trigger(PlayerFxKind.RunEnd);
                float before = motor.Rotation;
                if (i == 4 * hz)
                {
                    a.Trigger(PlayerFxKind.Shoot);
                    T.Eq(before, nozzle.BarrelAngle);
                }
                a.Step(1f / hz);
                T.Eq(motor.Rotation, nozzle.BarrelAngle);
                float delta = AvatarSmoother.DeltaAngle(before, motor.Rotation);
                float speed = delta * hz;
                if (suction) T.True(Math.Abs(speed + 1360) < .1f);
                if (i < 4 * hz) T.True(nozzle.Width == 1 && nozzle.Length == 1);
                if (i == hz / 2 - 1) T.True(Math.Abs(nozzle.FlapAngle - 180) < .01f);
                if (i >= hz && i < 2 * hz)
                {
                    T.True(speed <= .01f && speed >= -1360.1f);
                    coast += delta;
                }
                if (i >= 2 * hz && i < 3 * hz || i >= 11 * hz / 2) T.True(Math.Abs(speed) < .01f);
                if (i == 4 * hz)
                {
                    T.True(Math.Abs(speed - 1360) < .1f);
                    T.True(Math.Abs(nozzle.FlapAngle - 720f / hz) < .01f);
                }
                var spin = Q.CreateFromAxisAngle(V.UnitZ, nozzle.BarrelAngle * MathF.PI / 180);
                var scale = new V(nozzle.Width, nozzle.Width, nozzle.Length);
                var offset = NozzleMotion.Compensation(pivot, spin, scale);
                var mouth = anchor + V.Transform(offset, frame) + V.Transform(pivot * scale, frame * spin);
                drift = Math.Max(drift, V.Distance(tip, mouth));
            }
            T.True(Math.Abs(coast + 680.744f) < .02f && drift < .000001f);
        }
    }
}

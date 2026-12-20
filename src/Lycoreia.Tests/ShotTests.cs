// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Net.Messages;
using Lycoreia.Players;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace Lycoreia.Tests
{
    public static class ShotTests
    {
        public static void Register()
        {
            foreach (int hz in new[] { 30, 60, 144 })
            {
                T.Test($"avatar/recoil settles without crossing rest at {hz} Hz", () =>
                {
                    var a = new AvatarActions();
                    float dt = 1f / hz;
                    for (int shot = 0; shot < 32; shot++)
                    {
                        a.Trigger(PlayerFxKind.Shoot);
                        float high = 0;
                        for (int i = 1; i <= (int)(.24f * hz); i++)
                        {
                            float previous = a.Shot.Distance;
                            a.Step(dt);
                            high = Math.Max(high, a.Shot.Distance);
                            T.True(a.Shot.Distance >= 0 && a.Shot.Distance <= .14001f);
                            if ((i - 1) * dt >= .028f) T.True(a.Shot.Distance <= previous);
                            if (i * dt >= .212f) T.Eq(0f, a.Shot.Distance);
                        }
                        T.True(high > .135f && a.Shot.Distance == 0 && a.Jolt == 0);
                    }
                });
                T.Test($"avatar/shot and sustained grip at {hz} Hz", () =>
                {
                    FastTurnTests.Run("level", false, hz, 1, 1);
                    FastTurnTests.Run("level", false, hz, 1, 16);
                    FastTurnTests.Run("level", false, hz, 1, 16, -60);
                    FastTurnTests.Run("level", false, hz, 1, 16, 60);
                    FastTurnTests.Run("spin720", true, hz, 1, 16);
                    FastTurnTests.Run("spin720", true, hz, -1, 16);
                });
            }
            T.Test("avatar/loaded and dry spins preserve the mouth through the entire pop", () =>
            {
                foreach (var kind in new[] { PlayerFxKind.Shoot, PlayerFxKind.ShootEmpty })
                {
                    var action = new AvatarActions();
                    action.Step(1);
                    action.Trigger(kind);
                    var nozzle = action.Vac.Nozzle;
                    // Include an off-centre pivot and a non-identity parent transform.
                    var pivot = new V(.012f, -.009f, .27505f);
                    var anchor = new V(.24f, 1.18f, .52f);
                    var frame = Q.CreateFromYawPitchRoll(.61f, -.4f, .12f);
                    var tip = anchor + V.Transform(pivot, frame);
                    float maxDrift = 0, maxLength = 1;
                    for (int i = 1; i <= 1300; i++)
                    {
                        action.Step(.001f);
                        var spin = Q.CreateFromAxisAngle(V.UnitZ, nozzle.BarrelAngle * MathF.PI / 180);
                        var scale = new V(nozzle.Width, nozzle.Width, nozzle.Length);
                        var origin = anchor + V.Transform(NozzleMotion.Compensation(pivot, spin, scale), frame);
                        var mouth = origin + V.Transform(pivot * scale, frame * spin);
                        maxDrift = Math.Max(maxDrift, V.Distance(mouth, tip));
                        maxLength = Math.Max(maxLength, nozzle.Length);
                        if (kind == PlayerFxKind.ShootEmpty) T.True(action.Travel == 0 && action.Jolt == 0);
                        if (i == 16)
                            T.True(Math.Abs(nozzle.Width - (kind == PlayerFxKind.Shoot ? 1.06688f : 1.02675f)) < .001f);
                        if (i >= 240) T.True(nozzle.Width == 1 && nozzle.Length == 1);
                        if (i == 100)
                        {
                            T.True(Math.Abs(nozzle.BarrelAngle - 136) < .01f);
                            T.True(Math.Abs(nozzle.FlapAngle - 72) < .01f);
                        }
                    }
                    T.True(maxDrift < .000001f);
                    T.True(Math.Abs(maxLength - (kind == PlayerFxKind.Shoot ? 1.17912f : 1.07165f)) < .001f);
                    T.True(nozzle.Width == 1 && nozzle.Length == 1 && nozzle.BarrelAngle == action.Vac.Rotation && nozzle.FlapAngle == 0);
                }
            });
        }
    }
}

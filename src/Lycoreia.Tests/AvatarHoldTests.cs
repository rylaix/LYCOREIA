// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Numerics;
using Lycoreia.Net.Messages;
using Lycoreia.Players;

namespace Lycoreia.Tests
{
    public static class AvatarHoldTests
    {
        // Fixed dimensions isolate the two-hand constraints from humanoid retargeting.
        public static void Register()
        {
            T.Test("avatar/forearms clear the vac through consecutive switches and recoil", () =>
            {
                foreach (var kind in new[] { PlayerFxKind.SlotChange, PlayerFxKind.Shoot, PlayerFxKind.Shockwave })
                {
                    var action = new AvatarActions();
                    var direction = Vector3.Normalize(new Vector3(-HoldPose.TriggerInward, HoldPose.TriggerLift, .49f));
                    var palm = Vector3.Normalize(-Vector3.UnitX + direction * direction.X);
                    for (int i = 0; i < 240; i++)
                    {
                        if (i < 160 && i % (kind == PlayerFxKind.SlotChange ? 19 : 12) == 0) action.Trigger(kind);
                        action.Step(1f / 60);
                        var q = Quaternion.CreateFromYawPitchRoll(0, action.Pitch * MathF.PI / 180, action.Roll * MathF.PI / 180);
                        Vector3 Rotate(Vector3 v) => Vector3.Transform(v, q);
                        var bar = new Vector3(-.09f, -.065f, .195f);
                        var l = new ArmChain(new(-.18f, .04f, 0), Rotate(bar - new Vector3(0, HoldPose.PalmDepth, .054f)), .27f, .25f);
                        var r = new ArmChain(new(.18f, .04f, 0), -Rotate(.054f * direction + HoldPose.PalmDepth * palm), .27f, .25f);
                        var pivot = new Vector3(HoldPose.GripX, HoldPose.GripY + action.Lift, HoldPose.GripZ + action.Travel);
                        var rig = VacGeometry.Place(ref pivot, r, l, Rotate(new(0, .11f, -.045f)), Rotate(new(0, .11f, .36f)),
                            new(0, -.38f, 0), new(0, .08f, 0));
                        T.True(rig.Torso.Gap(rig.Tank.A, rig.Barrel.B, HoldPose.TankRadius) >= 0);
                        Check(l, -1);
                        Check(r, 1);
                        void Check(ArmChain arm, int side)
                        {
                            var wrist = pivot + arm.WristOffset;
                            var elbow = rig.Elbow(arm, wrist, side);
                            T.True(Math.Abs(Vector3.Distance(arm.Shoulder, elbow) - arm.Upper) < .0001f);
                            T.True(Math.Abs(Vector3.Distance(elbow, wrist) - arm.Lower) < .0001f);
                            T.True(rig.Clearance(elbow, wrist) >= 0 && rig.Clearance(arm.Shoulder, elbow) >= 0);
                        }
                    }
                }
            });
        }
    }
}

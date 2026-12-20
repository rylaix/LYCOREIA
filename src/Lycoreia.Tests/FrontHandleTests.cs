// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Numerics;
using Lycoreia.Net.Messages;
using Lycoreia.Players;

namespace Lycoreia.Tests
{
    public static class FrontHandleTests
    {
        // Main menu mesh_Vac has uniform scale 0.75. The projecting shaft runs
        // along negative mesh X, with a raised cap at bone_vac_handle.
        internal static FrontHandle Sleeve() => new(new(-.106f, -.2174f, .4986f),
            Vector3.UnitX * (.257261f * .75f), Vector3.UnitY * (.06487f * .75f),
            Vector3.UnitZ * (.06487f * .75f), new(-.2674f, -.2174f, .4986f));

        public static void Register()
        {
            T.Test("avatar/contact is between the handle collar and end cap", () =>
            {
                var h = Sleeve();
                T.True(h.Anchor.X < -.122f * .75f && h.Anchor.X > -.34f * .75f);
                T.True(h.Anchor.Z > .47f && h.Anchor.Y < -.2f);
                T.True(h.Distance(new(-.09f, -.151f, .195f)) > .30f);
                T.True(h.Inward.Y < -.99f && h.Fingers.Z > .99f);
            });
            T.Test("avatar/left palm stays on the shaft during slot change", () =>
            {
                foreach (int pitch in new[] { -60, -30, 0, 30, 60 })
                    Switch(pitch);
            });
        }

        static void Switch(int pitch)
        {
            const float rad = MathF.PI / 180;
            var h = Sleeve();
            var action = new AvatarActions();
            var motion = new VacMotion();
            var bendPlane = new ElbowMotion();
            float anchorError = 0;
            float maxError = 0, minAngle = 90, minCurl = 90, travel = 0, gap = 1, tankGap = 1, armGap = 1, wristGap = 1;
            Vector3 start = default;
            for (int i = 0; i <= 120; i++)
            {
                if (i == 1) action.Trigger(PlayerFxKind.SlotChange);
                action.Step(1f / 60);
                // 62% of pitch comes from the chest. Work in its rotating frame.
                var q = Quaternion.CreateFromYawPitchRoll(0, pitch * .38f * rad, action.Roll * rad);
                q = motion.Limit(q, 1f / 60);
                Vector3 Rotate(Vector3 v) => Vector3.Transform(v, q);
                var fingers = Rotate(h.Fingers);
                var normal = Rotate(h.Inward);
                var axis = Rotate(h.Axis);
                var palm = .1342f * HoldPose.SupportPalmShare * fingers + normal * h.PalmDepth;
                var wristOffset = Rotate(h.Anchor) - palm;
                var pivot = new Vector3(HoldPose.GripX, HoldPose.GripY - .002f * action.Pitch, HoldPose.GripZ);
                var collar = new Vector3(-.0556f, .1991f, .0627f);
                var shoulder = new Vector3(-.1774f, .1416f, -.0458f);
                var arm = shoulder - collar;
                var reach = pivot + wristOffset - collar;
                float excess = Vector3.Distance(pivot + wristOffset, shoulder) - .620f;
                float angle = Math.Clamp(excess / arm.Length(), 0, rad * HoldPose.ShoulderReach);
                var swing = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(arm, reach)), angle);
                shoulder = collar + Vector3.Transform(arm, swing);
                var l = new ArmChain(shoulder, wristOffset, .335f, .335f);
                var r = new ArmChain(new(.1774f, .1416f, -.0458f), Rotate(new(.037f, .067f, -.038f)), .335f, .335f);
                var rig = VacGeometry.Place(ref pivot, r, l, Rotate(new(0, -.0311f, -.2268f)),
                    Rotate(new(0, -.0311f, .7817f)), new(0, -.38f, 0), new(0, .08f, 0));
                rig = motion.Commit(q, ref pivot, r, l, Rotate(new(0, -.0311f, -.2268f)),
                    Rotate(new(0, -.0311f, .7817f)), new(0, -.38f, 0), new(0, .08f, 0), 1f / 60);
                // Rotate the menu track into the calibrated tank-to-barrel frame.
                var slide = Vector3.Transform(action.Vac.Slide * .75f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .165f));
                l = l.Slide(Rotate(slide));
                var target = pivot + l.WristOffset;
                var elbow = bendPlane.Solve(rig, l, target, -1, 1f / 60);
                T.True(elbow.X < 0);
                // Reconstruct from the actual lower-arm length, including unreachable goals.
                var wrist = elbow + Vector3.Normalize(target - elbow) * l.Lower;
                armGap = Math.Min(armGap, rig.Torso.Gap(elbow, wrist, HoldPose.ArmRadius));
                wristGap = Math.Min(wristGap, rig.Tank.Gap(elbow, wrist, HoldPose.ArmRadius));
                var contact = wrist + palm;
                var local = Vector3.Transform(contact - pivot, Quaternion.Inverse(q)) - slide;
                anchorError = Math.Max(anchorError, Vector3.Distance(local, h.Anchor));
                maxError = Math.Max(maxError, h.Distance(local));
                minAngle = Math.Min(minAngle, Math.Min(FrontHandle.Angle(fingers, axis), FrontHandle.Angle(normal, axis)));
                // Bind-pose middle phalanx in the vac frame, at full grip.
                var bend = Quaternion.CreateFromAxisAngle(-axis, 85 * .97f * .8f * rad);
                var curled = Vector3.Transform(Rotate(new(-.0103f, -.0006f, .0628f)), bend);
                minCurl = Math.Min(minCurl, FrontHandle.Angle(curled, axis));
                var joint = wrist + .1342f * fingers + curled;
                var radius = h.Distance(Vector3.Transform(joint - pivot, Quaternion.Inverse(q)) - slide);
                T.True(radius > h.Radius && radius < h.Radius + .025f);
                gap = Math.Min(gap, rig.Barrel.Gap(elbow, wrist, HoldPose.ArmRadius));
                tankGap = Math.Min(tankGap, rig.Torso.Gap(rig.Tank.A, rig.Tank.B, HoldPose.TankRadius));
                if (i == 0) start = contact;
                travel = Math.Max(travel, Vector3.Distance(start, contact));
                T.True(Math.Abs(local.X - h.Anchor.X) < .001f);
            }
            T.True(minCurl > 79 && armGap > 0 && wristGap > 0);
            T.True(anchorError < .001f && maxError < .001f && minAngle > 89 && travel > .15f && gap > 0 && tankGap >= 0);
        }
    }
}

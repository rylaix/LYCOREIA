// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Players;
using V = System.Numerics.Vector3;
using Q = System.Numerics.Quaternion;
using static System.MathF;
using static Lycoreia.Players.AvatarSmoother;

namespace Lycoreia.Tests
{
    public static class FastTurnTests
    {
        const float Rad = PI / 180;
        static float Angle(V a, V b) => Atan2(V.Cross(a, b).Length(), V.Dot(a, b)) / Rad;
        public static void Register()
        {
            T.Test("avatar/arm cone and rate survive reverse yaw and roll", () =>
            {
                var motion = new VacMotion();
                var grip = V.Zero;
                var arm = new ArmChain(V.Zero, V.Zero, .33f, .33f);
                var prior = Q.Identity;
                for (int i = 0; i < 180; i++)
                {
                    var wanted = Q.CreateFromYawPitchRoll((i < 90 ? 135 : -135) * Rad, .4f, i < 90 ? -.4f : .4f);
                    var limited = motion.Limit(wanted, 1f / 60);
                    T.True(Angle(V.UnitZ, V.Transform(V.UnitZ, limited)) <= HoldPose.ArmCone + .01f);
                    if (i > 0) CheckRate(prior, limited, 1f / 60);
                    motion.Commit(limited, ref grip, arm, arm, V.Zero, V.UnitZ, V.Zero, V.UnitY, 1f / 60);
                    prior = limited;
                }
            });
            foreach (var name in new[] { "flick90", "flick180", "spin360", "spin720", "pitchfast", "pitchstep" })
            foreach (bool network in new[] { false, true })
                T.Test($"avatar/{name} jitter={network}", () =>
                {
                    foreach (int hz in new[] { 30, 60, 144 })
                    {
                        Run(name, network, hz, 1);
                        if (name is not ("pitchfast" or "pitchstep")) Run(name, network, hz, -1);
                    }
                });
        }

        static void CheckRate(Q prior, Q q, float dt)
        {
            var relative = Q.Inverse(prior) * q;
            float half = Atan2(new V(relative.X, relative.Y, relative.Z).Length(), Abs(relative.W));
            T.True(2 * half / Rad <= HoldPose.HandSpeed * dt + .005f);
        }

        internal static void Run(string name, bool network, int hz, int sign, int shots = 0, float elevation = 0)
        {
            float dt = 1f / hz;
            var source = new CameraSweep();
            var action = new AvatarActions();
            int fired = 0;
            float back = 0, lift = 0, drift = 0, peakTime = 0, sideMax = 0, kickAngle = 0, armError = 0;
            V rest = default;
            float weakest = float.PositiveInfinity, current = 0, triggerTravel = 0, elbowTravel = 0;
            V wristRest = default, elbowRest = default;
            var motion = new VacMotion();
            var left = new ElbowMotion();
            var right = new ElbowMotion();
            var camera = new AvatarSmoother();
            var turn = new AvatarTurn();
            var feet = new StanceSteps();
            feet.Plant(350);
            var h = FrontHandleTests.Sleeve();
            var support = h.Anchor - .1342f * HoldPose.SupportPalmShare * h.Fingers - h.PalmDepth * h.Inward;
            float hip = 0, aim = 0, correction = 0, grip = 0, body = 1, arm = 1, free = 1, final = 0, wristSpeed = 0;
            int flips = 0;
            Q previous = default;
            float travel = 0, priorYaw = 350;
            V prevL = default, prevR = default, prevWrist = default;
            for (int i = 0; i <= 6 * hz; i++)
            {
                float now = i * dt;
                if (fired < shots && now >= 1 + .24f * fired)
                {
                    if (fired > 0) weakest = Min(weakest, current);
                    current = 0;
                    action.Trigger(Lycoreia.Net.Messages.PlayerFxKind.Shoot);
                    fired++;
                }
                action.Step(dt);
                if (source.Sample(name, now, network, out var yaw, out var pitch))
                    camera.Push(now, default, Normalize(350 + sign * yaw), pitch + elevation);
                if (!camera.HasState) continue;
                camera.Step(now - DefaultPeriod, dt);
                travel += DeltaAngle(priorYaw, camera.Yaw);
                priorYaw = camera.Yaw;
                turn.Step(350, camera.Yaw, false, 0, dt, feet);
                feet.Advance(turn.Hips, true, dt);
                float twist = DeltaAngle(turn.Hips, camera.Yaw);
                hip = Max(hip, Abs(twist));
                var split = AvatarTurn.Split(turn.Aim, turn.Lead);
                var chest = Q.CreateFromYawPitchRoll((split.spine + split.chest) * Rad, (camera.Pitch * .62f + action.Bend) * Rad, turn.Lean * Rad);
                var look = Q.Inverse(chest) * Q.CreateFromYawPitchRoll(twist * Rad, camera.Pitch * Rad, 0);
                var ray = V.Transform(V.UnitZ, look);
                V pivot = default;
                var collar = new V(-.0556f, .1991f, .0627f);
                var shoulder = new V(-.1774f, .1416f, -.0458f);
                var offset = shoulder - collar;
                var desired = new V(HoldPose.GripX, HoldPose.GripY, HoldPose.GripZ);
                var q = motion.Limit(look, dt);
                var reach = desired + V.Transform(support, q);
                float excess = V.Distance(reach, shoulder) - .620f;
                var swing = Q.CreateFromAxisAngle(V.Normalize(V.Cross(offset, reach - collar)),
                    Math.Clamp(excess / offset.Length(), 0, Rad * HoldPose.ShoulderReach));
                shoulder = collar + V.Transform(offset, swing);

                ArmChain l = default, r = default;
                VacGeometry rig = default;
                for (int j = 0; j < 3; j++)
                {
                    l = new(shoulder, V.Transform(support, q), .335f, .335f);
                    r = new(new(.1774f, .1416f, -.0458f), V.Transform(new V(.037f, .067f, -.038f), q), .335f, .335f);
                    pivot = desired;
                    rig = VacGeometry.Place(ref pivot, r, l, V.Transform(new V(0,-.0311f,-.2268f), q),
                        V.Transform(new V(0,-.0311f,.7817f), q), new(0,-.38f,0), new(0,.08f,0));
                    if (j == 2) break;
                    var dir = VacAim.Direction(new(0,.29f,0), ray, rig.Barrel.B);
                    var axis = V.Cross(ray, dir);
                    q = axis.LengthSquared() < 1e-10f ? look : Q.CreateFromAxisAngle(V.Normalize(axis), Angle(ray,dir) * Rad) * look;
                    q = motion.Limit(q, dt);
                }
                rig = motion.Commit(q, ref pivot, r, l, V.Transform(new V(0,-.0311f,-.2268f), q),
                    V.Transform(new V(0,-.0311f,.7817f), q), new(0,-.38f,0), new(0,.08f,0), dt);
                if (shots > 0)
                {
                    var carry = pivot;
                    var root = new V(.0556f, .1991f, .0627f);
                    var bone = r.Shoulder - root;
                    var raised = root + V.Transform(bone, action.Shot.Clavicle(bone, 1));
                    r = new ArmChain(raised, r.WristOffset, r.Upper, r.Lower);
                    rig = action.Shot.Apply(rig, ref pivot, V.Transform(V.UnitZ, q), V.Transform(V.UnitY, q), r, l);
                    var kick = V.Transform(pivot - carry, Q.Inverse(q));
                    if (fired == 0) rest = pivot;
                    current = Max(current, -kick.Z);
                    if (-kick.Z > back)
                    {
                        back = -kick.Z;
                        peakTime = action.Vac.ShotTime;
                        lift = kick.Y;
                    }
                    sideMax = Max(sideMax, Abs(kick.X));
                    kickAngle = Max(kickAngle, action.Jolt);
                    // A spinning body can settle at a different yaw within the dead zone.
                    if (now > 5.5f) drift = Max(drift, V.Distance(name == "level" ? rest : carry, pivot));
                }
                if (previous != default) CheckRate(previous, q, dt);
                previous = q;
                var barrel = V.Transform(V.UnitZ, q);
                final = Angle(ray, barrel);
                aim = Max(aim, final);
                correction = Max(correction, Angle(V.UnitZ, barrel));
                body = Min(body, rig.Torso.Gap(rig.Tank.A, rig.Barrel.B, HoldPose.TankRadius));
                Check(l, -1, ref prevL);
                Check(r, 1, ref prevR);
                void Check(ArmChain chain, int side, ref V prev)
                {
                    var target = pivot + chain.WristOffset;
                    var elbow = side < 0 ? left.Solve(rig, chain, target, side, dt) : right.Solve(rig, chain, target, side, dt);
                    var wrist = elbow + V.Normalize(target - elbow) * chain.Lower;
                    T.True(side * elbow.X > 0);
                    if (side < 0)
                    {
                        var contact = wrist + V.Transform(h.Anchor - support, q);
                        armError = Max(armError, V.Distance(contact, pivot + V.Transform(h.Anchor, q)));
                    }
                    if (shots > 0 && side > 0)
                    {
                        if (fired == 0) { wristRest = wrist; elbowRest = elbow; }
                        triggerTravel = Max(triggerTravel, V.Distance(wristRest, wrist));
                        elbowTravel = Max(elbowTravel, V.Distance(elbowRest, elbow));
                    }
                    if (prev.X * elbow.X < 0) flips++;
                    if (side < 0 && prev != default) wristSpeed = Max(wristSpeed, V.Distance(prevWrist, wrist) / dt);
                    if (side < 0) prevWrist = wrist;
                    prev = elbow;
                    grip = Max(grip, V.Distance(wrist, target));
                    var cuff = side < 0 ? wrist : VacGeometry.Cuff(wrist, elbow);
                    free = Min(free, Min(rig.Clearance(chain.Shoulder, elbow), rig.Clearance(elbow, cuff)));
                    arm = Min(arm, Min(rig.Clearance(chain.Shoulder, elbow), rig.Clearance(elbow, wrist)));
                }
            }
            if (shots > 0)
            {
                weakest = Min(weakest, current);
                T.True(triggerTravel > .11f && elbowTravel > .1f && wristSpeed < 8);
                T.True(back <= .145f && sideMax < .01f && lift > 0);
                T.True(fired == shots && flips == 0 && grip < .001f && armError < .001f);
                T.True(body >= 0 && free >= 0 && drift < .001f);
                T.True(weakest > .11f && peakTime <= .035f && aim < 2 && kickAngle > 4);
                if (name == "level" && elevation == 0) T.True(lift > .025f && weakest > .135f);
                return;
            }
            // The wrist capsule includes the palm contact at the trigger.
            T.True(arm >= -.026f);
            float expected = name switch { "spin360" => 1080, "spin720" => 2160, "flick90" => 90, "flick180" => 180, _ => 0 };
            T.True(Abs(travel - sign * expected) < .1f);
            T.True(hip <= MotionPose.AimLimit + .001f && correction <= HoldPose.ArmCone + .01f);
            T.True(flips == 0 && grip < .001f && body >= 0 && free >= 0);
            T.True(final < 2 && aim < (name == "pitchstep" ? 30 : 10) && wristSpeed < 3.5f);
        }
    }
}

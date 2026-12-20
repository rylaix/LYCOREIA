// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Lycoreia.Players;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace Lycoreia.Game.Avatars
{
    /// <summary>One rigid vac frame with a rear pivot and a sliding front handle.</summary>
    internal sealed class VacHold
    {
        static V N(Vector3 v) => new(v.x, v.y, v.z);
        static Vector3 U(V v) => new(v.X, v.Y, v.Z);

        sealed class Arm
        {
            internal readonly Transform shoulder, elbow, hand;
            readonly Transform index, middle, little;
            readonly int side;
            internal ElbowMotion bend;
            Quaternion handFromPalm;
            Vector3 knuckle;
            internal Arm(Animator a, bool left)
            {
                side = left ? -1 : 1;
                shoulder = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                elbow = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                hand = a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                index = a.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                middle = a.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                little = a.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            }

            internal void Bind(float scale)
            {
                var fingers = middle ? middle.position - hand.position : hand.forward * (.09f * scale);
                var across = index && little ? index.position - little.position : hand.right;
                var palm = Vector3.Cross(across * (-side * AvatarPose.FingerCurlSign), fingers);
                var axes = Quaternion.LookRotation(fingers, palm);
                handFromPalm = Quaternion.Inverse(axes) * hand.rotation;
                knuckle = Quaternion.Inverse(hand.rotation) * fingers / scale;
            }

            internal float supportDepth;
            internal Vector3 Contact => knuckle * (side < 0 ? HoldPose.SupportPalmShare : AvatarPose.PalmShare) +
                Quaternion.Inverse(handFromPalm) * Vector3.up * (side < 0 ? supportDepth : HoldPose.PalmDepth);

            internal Vector3 Fingers => hand.rotation * knuckle;
            internal Vector3 PalmNormal => hand.rotation * Quaternion.Inverse(handFromPalm) * Vector3.up;

            internal ArmChain Chain(VacHold rig, Vector3 contact, Quaternion palm)
            {
                float Length(Transform a, Transform b) => Vector3.Distance(a.position, b.position) / rig.scale;
                return new(rig.Local(shoulder.position), N(contact - palm * handFromPalm * Contact),
                    Length(shoulder, elbow), Length(elbow, hand));
            }

            internal void Pose(VacHold rig, ArmChain arm, V pivot, Quaternion palm, float weight, float dt)
            {
                var wrist = pivot + arm.WristOffset;
                var pole = bend.Solve(rig.geometry, arm, wrist, side, dt);
                var a = shoulder.localRotation;
                var b = elbow.localRotation;
                var c = hand.localRotation;
                RemoteAvatar.SolveTwoBoneIk(shoulder, elbow, hand, rig.World(wrist), rig.World(pole));
                hand.rotation = rig.frame * palm * handFromPalm;
                if (weight < 1)
                {
                    shoulder.localRotation = Quaternion.Slerp(a, shoulder.localRotation, weight);
                    elbow.localRotation = Quaternion.Slerp(b, elbow.localRotation, weight);
                    hand.localRotation = Quaternion.Slerp(c, hand.localRotation, weight);
                }
            }
        }

        readonly Arm left, right;
        readonly Transform chest, root, mount, barrel, tank, grip, pelvis;
        readonly Transform clavicle, triggerClavicle, handleTip;
#if LYCOREIA_TEST
        readonly Transform middleBase, middleJoint;
#endif
        readonly Renderer handleMesh;
        readonly Renderer barrelMesh, tankMesh, gripMesh;
        Quaternion chestAxes, mountAxes, frame;
        Vector3 front, rear, mountOffset, origin;
        FrontHandle handle;
        Vector3 Support => U(handle.Anchor);
        internal readonly VacParts Mechanism;
        Vector3 slide;
        Quaternion supportPalm;
        internal Vector3 HandleAxis { get; private set; }
        internal Vector3 HandlePoint { get; private set; }
        internal Vector3 HandleForward { get; private set; }
        internal float HandleRadius => handle.Radius * scale;
#if LYCOREIA_TEST
        Vector3 bar, anchor;
#endif
        float scale;
        bool bound, measuredBar;
        Vector3 meshUp;
        internal bool Ready => bound;
        internal Vector3 Nozzle { get; private set; }
        internal Vector3 Direction { get; private set; }
        internal Vector3 Up { get; private set; }
#if LYCOREIA_TEST
        float previousLeft, previousRight;
        internal int SideChanges;
        internal float KickDistance, KickLift, KickSide, Jolt;
        internal float Correction, ArmGap, CuffGap;
        internal float AimError, UpDot, AxisDistance = -1, FingerAngle = -1, PalmAngle = -1, CurlAngle = -1;
#endif
        VacGeometry geometry;
        readonly VacMotion motion = new();

        internal void ResetMotion()
        {
            motion.Reset();
            left.bend = right.bend = default;
#if LYCOREIA_TEST
            previousLeft = previousRight = 0;
#endif
        }

        Quaternion Limit(Quaternion q, float dt)
        {
            var result = motion.Limit(new(q.x, q.y, q.z, q.w), dt);
            return new(result.X, result.Y, result.Z, result.W);
        }

        internal VacHold(Animator a, Transform root, Transform chest, Transform barrel, Transform tank, Transform grip)
        {
            pelvis = a.GetBoneTransform(HumanBodyBones.Hips);
            this.root = root; this.chest = chest;
            this.barrel = barrel; this.tank = tank; this.grip = grip;
            barrelMesh = barrel.GetComponent<Renderer>();
            tankMesh = tank.GetComponent<Renderer>();
            gripMesh = grip.GetComponent<Renderer>();
            left = new(a, true); right = new(a, false);
            mount = barrel;
            while (mount.parent && mount.parent != right.hand && mount.name != "vacAttach") mount = mount.parent;
            clavicle = left.shoulder.parent;
            if (!clavicle || clavicle == chest || !clavicle.name.Contains("Clavicle")) clavicle = null;
            triggerClavicle = right.shoulder.parent;
            if (!triggerClavicle || triggerClavicle == chest || !triggerClavicle.name.Contains("Clavicle")) triggerClavicle = null;
            Renderer winding = null, petals = null;
            foreach (var t in mount.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "vac_export_mesh_vac_flaps" && t.gameObject.activeInHierarchy)
                    petals = t.GetComponent<Renderer>();
                if (t.name == "vac_export_mesh_vac_coil" && t.gameObject.activeInHierarchy)
                    winding = t.GetComponent<Renderer>();
                if (t.name == "bone_vac_handle") handleTip = t;
                if (t.name == "vac_export_mesh_vac_handle" && t.gameObject.activeInHierarchy)
                    handleMesh = t.GetComponent<Renderer>();
            }
            Mechanism = new(handleMesh, handleTip, winding, barrelMesh, petals);
#if LYCOREIA_TEST
            middleBase = a.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            middleJoint = a.GetBoneTransform(HumanBodyBones.LeftMiddleIntermediate);
            DumpMount(mount);
#endif
        }

#if LYCOREIA_TEST
        static bool dumped;
        static void DumpMount(Transform root)
        {
            if (dumped) return;
            dumped = true;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                Log.Info($"[vac-mount] name={t.name} parent={t.parent?.name} active={t.gameObject.activeInHierarchy} local={t.localPosition.ToString("F5")} scale={t.localScale.ToString("F5")}");
                foreach (var renderer in t.GetComponents<Renderer>())
                {
                    var b = renderer.localBounds;
                    Log.Info($"[vac-mount] renderer={renderer.name} local={t.localPosition.ToString("F5")} center={b.center.ToString("F5")} extents={b.extents.ToString("F5")}");
                }
            }
        }
#endif

        static Vector3 Center(Transform t, Renderer mesh) => mesh ? t.TransformPoint(mesh.localBounds.center) : t.position;
        V Local(Vector3 world) => N(Quaternion.Inverse(frame) * (world - origin) / scale);
        Vector3 World(V local) => origin + frame * U(local) * scale;

        internal void Calibrate()
        {
            if (bound) return;
            scale = root.lossyScale.y;
            left.Bind(scale); right.Bind(scale);
            var lateral = right.shoulder.position - left.shoulder.position;
            var up = chest.position - (chest.parent ? chest.parent.position : chest.position);
            if (up.sqrMagnitude < 1e-6f || Vector3.Dot(up, root.up) <= 0) up = root.up;
            var forward = Vector3.Cross(lateral, up);
            if (forward.sqrMagnitude < 1e-8f) forward = root.forward;
            chestAxes = Quaternion.Inverse(chest.rotation) * Quaternion.LookRotation(forward, up);

            var tip = Center(barrel, barrelMesh);
            var back = Center(tank, tankMesh);
            var handle = Center(grip, gripMesh);
            var axis = (tip - back).normalized;
            if (axis.sqrMagnitude < .5f) axis = (barrel.position - tank.position).normalized;
            if (axis.sqrMagnitude < .5f) return;
            measuredBar = handleMesh && handleTip;
            V? barCenter = measuredBar ? N(Center(handleMesh.transform, handleMesh)) : null;
            var above = U(VacAim.MeshUp(N(back), N(back + axis), N(handle), barCenter));
            if (above.sqrMagnitude < .5f) above = Vector3.ProjectOnPlane(back - right.hand.position, axis).normalized;
            if (above.sqrMagnitude < .5f) return;
            meshUp = Quaternion.Inverse(mount.rotation) * above;
            var inverse = Quaternion.Inverse(Quaternion.LookRotation(axis, above));
            mountAxes = inverse * mount.rotation;
            mountOffset = inverse * (mount.position - handle) / scale;
            front = inverse * (tip - handle) / scale;
            rear = inverse * (back - handle) / scale;
            if (measuredBar)
            {
                var t = handleMesh.transform;
                var half = handleMesh.localBounds.extents;
                V Point(Vector3 p) => N(inverse * (p - handle) / scale);
                V Extent(Vector3 e) => N(inverse * t.TransformVector(e) / scale);
                this.handle = new FrontHandle(Point(Center(t, handleMesh)), Extent(Vector3.right * half.x),
                    Extent(Vector3.up * half.y), Extent(Vector3.forward * half.z), Point(handleTip.position));
                supportPalm = Quaternion.LookRotation(U(this.handle.Fingers), U(this.handle.Inward));
            }
            Mechanism.Calibrate(inverse, scale);
            bound = true;
        }

        internal void Solve(Vector3 eye, Quaternion camera, AvatarActions action, float weight, float dt)
        {
            if (!bound) return;
            scale = root.lossyScale.y;
            slide = Mechanism.Animate(action.Vac);
            frame = chest.rotation * chestAxes;
            origin = chest.position;
            var ray = camera * Vector3.forward;
            var roll = Quaternion.AngleAxis(action.Roll, Vector3.forward);
            var worldAim = camera;
            var waist = pelvis ? Local(pelvis.position) : new V(0, -.38f, 0);
            // Keep the switch and recoil lifts at the grip so they cannot deflect the shot.
            var desired = new V(HoldPose.GripX, HoldPose.GripY + action.Lift - .002f * action.Pitch, HoldPose.GripZ + action.CarryTravel);
            // Approach from the exposed side of the grip. Crossing the barrel axis
            // with the cuff would put the forearm inside the tank after a roll.
            float lift = rear.y < 0 ? -HoldPose.TriggerLift : HoldPose.TriggerLift;
            var gripHand = Quaternion.LookRotation(new Vector3(-HoldPose.TriggerInward, lift, .49f), Vector3.left);
            Quaternion vac = default, trigger = default;
            ArmChain r = default, l = default;
            V pivot = default;
            left.supportDepth = handle.PalmDepth;
            Quaternion palm = default;
            // Let the collarbone advance before fitting the two wrists. Rotating
            // the clavicle keeps arm lengths fixed and leaves room to bend the elbow.
            if (measuredBar && clavicle)
            {
                var initial = Limit(Quaternion.Inverse(frame) * camera * roll, dt);
                var chain = left.Chain(this, initial * Support, initial * supportPalm);
                var target = World(desired + chain.WristOffset);
                var offset = left.shoulder.position - clavicle.position;
                float excess = Vector3.Distance(target, left.shoulder.position) - (chain.Upper + chain.Lower - .05f) * scale;
                float angle = Mathf.Clamp(excess / Mathf.Max(.001f, offset.magnitude) * Mathf.Rad2Deg, 0, HoldPose.ShoulderReach);
                var reach = Quaternion.FromToRotation(offset, target - clavicle.position);
                clavicle.rotation = Quaternion.RotateTowards(Quaternion.identity, reach, angle * weight) * clavicle.rotation;
            }
            // The reach solve moves the nozzle. Re-evaluate the small parallax term
            // against the solved pose instead of treating the shoulder as the muzzle.
            for (int i = 0; i < 3; i++)
            {
                vac = Limit(Quaternion.Inverse(frame) * worldAim * roll, dt);
                trigger = vac * gripHand;
                r = right.Chain(this, Vector3.zero, trigger);
                palm = vac * supportPalm;
                l = measuredBar ? left.Chain(this, vac * Support, palm) : r;
                pivot = desired;
                geometry = VacGeometry.Place(ref pivot, r, l, N(vac * rear), N(vac * front), waist, new V(0, .08f, 0));
                if (i == 2) break;
                var direction = U(VacAim.Direction(N(eye), N(ray), N(World(geometry.Barrel.B))));
                worldAim = Quaternion.LookRotation(direction, camera * Vector3.up);
            }

            geometry = motion.Commit(new(vac.x, vac.y, vac.z, vac.w), ref pivot, r, l,
                N(vac * rear), N(vac * front), waist, new V(0, .08f, 0), dt);

#if LYCOREIA_TEST
            var carry = pivot;
#endif
            if (triggerClavicle && action.Shot.Kick > 0)
            {
                var turn = action.Shot.Clavicle(Local(right.shoulder.position) - Local(triggerClavicle.position), weight);
                var swing = new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
                triggerClavicle.rotation = frame * swing * Quaternion.Inverse(frame) * triggerClavicle.rotation;
                r = new ArmChain(Local(right.shoulder.position), r.WristOffset, r.Upper, r.Lower);
            }
            geometry = action.Shot.Apply(geometry, ref pivot, N(vac * Vector3.forward), N(vac * Vector3.up), r, l);
#if LYCOREIA_TEST
            var impulse = Quaternion.Inverse(vac) * U(pivot - carry) * scale;
            KickDistance = -impulse.z;
            KickLift = impulse.y;
            KickSide = impulse.x;
            Jolt = action.Jolt * weight;
#endif

            // Fit the vac for full extension. Letting the stock chase the shortened
            // reach during a pump would move it forward and cancel the hand stroke.
            if (measuredBar) l = l.Slide(N(vac * slide));

            // vacAttach is parented under the wrist. Compute its absolute pose first,
            // then commit it after the parent solve to avoid inheriting the IK twice.
            var rotation = frame * vac;
            var position = World(pivot) + rotation * mountOffset * scale;
            right.Pose(this, r, pivot, trigger, weight, dt);
            if (measuredBar) left.Pose(this, l, pivot, palm, weight, dt);
            mount.SetPositionAndRotation(position, rotation * mountAxes);
            // Scale changes the bounds centre. Keep the calibrated aim line independent
            // of that deformation and read the emitter origin from the posed face.
            Direction = (Mechanism.RestCenter - Center(tank, tankMesh)).normalized;
            if (Direction.sqrMagnitude < .5f) Direction = (barrel.position - tank.position).normalized;
            Nozzle = Mechanism.Mouth;
            Up = mount.rotation * meshUp;
            if (measuredBar)
            {
                HandleAxis = rotation * U(handle.Axis);
                HandleForward = rotation * U(handle.Fingers);
                HandlePoint = World(pivot) + rotation * (Support + slide) * scale;
            }
#if LYCOREIA_TEST
            Correction = Vector3.Angle(frame * Vector3.forward, Direction);
            AimError = Vector3.Angle(Direction, ray);
            UpDot = Vector3.Dot(Up, camera * Vector3.up);
            anchor = Center(grip, gripMesh);
            if (measuredBar)
            {
                // Measure against the rendered mesh instead of reusing the IK target.
                var t = handleMesh.transform;
                var center = Center(t, handleMesh);
                var axis = t.TransformVector(Vector3.right * handleMesh.localBounds.extents.x);
                if (Vector3.Dot(axis, handleTip.position - center) < 0) axis = -axis;
                bar = center + axis * Mathf.Clamp(HoldPose.HandleBias, 0, .66f);
                var contact = left.hand.position + left.hand.rotation * left.Contact * scale;
                var along = Mathf.Clamp(Vector3.Dot(contact - center, axis.normalized), -axis.magnitude, axis.magnitude);
                AxisDistance = Vector3.Distance(contact, center + axis.normalized * along);
                FingerAngle = FrontHandle.Angle(N(left.Fingers), N(axis));
                PalmAngle = FrontHandle.Angle(N(left.PalmNormal), N(axis));
            }
#endif
        }

#if LYCOREIA_TEST
        internal static (V support, V front, V rear, bool measured, float upper, float vac, float palm) detail;
        internal static (V left, V right, float le, float re, float lb, float rb, float lt, float rt, float lk, float rk) trace;
        internal void SampleFingers()
        {
            if (bound && measuredBar && middleBase && middleJoint)
                CurlAngle = FrontHandle.Angle(N(middleJoint.position - middleBase.position), N(HandleAxis));
        }

        internal void Sample()
        {
            if (!bound) return;
            V Palm(Arm a) => Local(a.hand.position + a.hand.rotation * a.Contact * scale);
            float Gap(Arm a, Capsule c) => c.Gap(Local(a.elbow.position), Local(a.hand.position), HoldPose.ArmRadius) * scale;
            var l = Palm(left); var r = Palm(right);
            var le = Local(left.elbow.position);
            var re = Local(right.elbow.position);
            SideChanges = (le.X * previousLeft < 0 ? 1 : 0) + (re.X * previousRight < 0 ? 1 : 0);
            previousLeft = le.X;
            previousRight = re.X;
            float Upper(Arm a) => geometry.Clearance(Local(a.shoulder.position), Local(a.elbow.position));
            float common = Mathf.Min(Mathf.Min(Upper(left), Upper(right)), geometry.Clearance(le, Local(left.hand.position)));
            var wrist = Local(right.hand.position);
            ArmGap = Mathf.Min(common, geometry.Clearance(re, wrist)) * scale;
            CuffGap = Mathf.Min(common, geometry.Clearance(re, VacGeometry.Cuff(wrist, re))) * scale;
            float PalmGap(Arm a, V palm)
            {
                var wrist = Local(a.hand.position);
                return Mathf.Min(Mathf.Min(geometry.Tank.Gap(wrist, palm, .02f), geometry.Barrel.Gap(wrist, palm, .02f)),
                    geometry.Torso.Gap(wrist, palm, .02f));
            }
            detail = (N(Support + slide), N(front), N(rear), measuredBar,
                Mathf.Min(Upper(left), Upper(right)) * scale,
                geometry.Torso.Gap(geometry.Tank.A, geometry.Barrel.B, Mathf.Max(HoldPose.TankRadius, HoldPose.BarrelRadius)) * scale,
                Mathf.Min(PalmGap(left, l), PalmGap(right, r)) * scale);
            trace = (l, r, V.Distance(l, Local(bar)) * scale, V.Distance(r, Local(anchor)) * scale,
                Gap(left, geometry.Barrel), Gap(right, geometry.Barrel), Gap(left, geometry.Torso), Gap(right, geometry.Torso),
                Gap(left, geometry.Tank), Gap(right, geometry.Tank));
        }
#endif
    }
}

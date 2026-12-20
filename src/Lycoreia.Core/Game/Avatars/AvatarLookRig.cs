// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Players;
using UnityEngine;

namespace Lycoreia.Game.Avatars
{
    /// <summary>Pure split of the remote look pitch over the upper body (degrees; positive looks down, like the camera's euler x).</summary>
    public static class LookRules
    {
        public const float MaxPitch = 70f, ChestShare = .62f, NeckShare = .14f, HeadShare = .24f;
        public static (float chest, float neck, float head) Split(float pitch)
        {
            if (!float.IsFinite(pitch)) return (0, 0, 0);
            float p = Math.Clamp(pitch, -MaxPitch, MaxPitch); return (p * ChestShare, p * NeckShare, p * HeadShare);
        }
    }

    /// <summary>
    /// Removes residual bone offsets after the animator runs and plants the feet.
    /// Distributes aim over the spine, chest, neck and head, then poses the vac and solves both arms.
    /// Captures the final bone transforms after the owned rigs finish.
    /// </summary>
    public sealed class AvatarLookRig
    {
        readonly Transform _root, _chest, _neck, _head, _shoulder, _elbow, _hand, _barrel, _tank, _grip, _lShoulder, _lElbow, _lHand;
        readonly VacHold _hold;
        float _weight;
        readonly Transform _spine;
        readonly TurnFeet _feet;
        readonly Transform[] _bones;
        readonly Quaternion[] _basis, _written;
        bool _captured;
        readonly Transform _hips;
        Vector3 _hipsBase, _hipsWritten;
        public bool Ready => _root != null && _head != null;
        public bool HasVac => _shoulder != null && _elbow != null && _hand != null && _barrel != null && _tank != null;

        public AvatarLookRig(Animator a, Transform root)
        {
            _root = root;
            _chest = a.GetBoneTransform(HumanBodyBones.UpperChest) ?? a.GetBoneTransform(HumanBodyBones.Chest) ?? a.GetBoneTransform(HumanBodyBones.Spine);
            _neck = a.GetBoneTransform(HumanBodyBones.Neck); _head = a.GetBoneTransform(HumanBodyBones.Head);
            _lShoulder = a.GetBoneTransform(HumanBodyBones.LeftUpperArm); _lElbow = a.GetBoneTransform(HumanBodyBones.LeftLowerArm); _lHand = a.GetBoneTransform(HumanBodyBones.LeftHand);
            _shoulder = a.GetBoneTransform(HumanBodyBones.RightUpperArm); _elbow = a.GetBoneTransform(HumanBodyBones.RightLowerArm); _hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            if (_hand != null) foreach (var t in _hand.GetComponentsInChildren<Transform>(true))
                {
                    var n = (t.name ?? "").ToLowerInvariant(); if (!t.gameObject.activeInHierarchy) continue;
                    if (n == "vac_export_mesh_vac_barrel") _barrel = t;
                    if (_tank == null && n.Contains("vac_tank")) _tank = t;
                    if (_grip == null && n.Contains("vac_grip")) _grip = t;
                }
            _spine = a.GetBoneTransform(HumanBodyBones.Spine);
            if (_spine == _chest) _spine = null;
            _hips = a.GetBoneTransform(HumanBodyBones.Hips);
            _feet = new TurnFeet(a);
            _bones = new[] { _spine, _chest, _neck, _head, _shoulder, _elbow, _hand, _lShoulder, _lElbow, _lHand,
                a.GetBoneTransform(HumanBodyBones.LeftUpperLeg), a.GetBoneTransform(HumanBodyBones.LeftLowerLeg), a.GetBoneTransform(HumanBodyBones.LeftFoot),
                a.GetBoneTransform(HumanBodyBones.RightUpperLeg), a.GetBoneTransform(HumanBodyBones.RightLowerLeg), a.GetBoneTransform(HumanBodyBones.RightFoot), _lShoulder?.parent, _shoulder?.parent };
            _basis = new Quaternion[_bones.Length];
            _written = new Quaternion[_bones.Length];
            if (HasVac && _chest && _lHand && _lShoulder && _lElbow && _grip)
                _hold = new VacHold(a, root, _chest, _barrel, _tank, _grip);
            Log.Info($"avatar look rig: chest={_chest?.name} neck={_neck?.name} head={_head?.name} arm={_shoulder?.name}/{_elbow?.name}/{_hand?.name} vac barrel={_barrel?.name} tank={_tank?.name} grip={_grip?.name} left={_lShoulder?.name}/{_lElbow?.name}/{_lHand?.name}");
        }

        internal void Begin(AvatarTurn turn, bool idle, float dt)
        {
            if (!Ready) return;
            _weight = Mathf.MoveTowards(_weight, 1f, dt * 5f);                                   // eases in on the first frames after (re)showing
            Restore();
            _feet.Pose(_root, _hips, turn.Hips, idle, dt);
        }

        internal void Pose(float lookYaw, float pitch, AvatarTurn turn, AvatarActions action, float dt)
        {
            if (!Ready) return;
#if LYCOREIA_TEST
            _lookTwist = AvatarSmoother.DeltaAngle(turn.Hips, lookYaw);
#endif
            _hold?.Calibrate();
            var (c, n, h) = LookRules.Split(pitch);
            c += action.Bend;
            // Counter the loaded-shot jolt above the shoulders without cancelling look pitch.
            n += action.Jolt * ActionPose.HeadStability;
            var (spine, chest, neck, head) = AvatarTurn.Split(turn.Aim, turn.Lead);
            float share = _spine == null ? 0 : .4f;
            float totalYaw = 0, totalPitch = 0, totalRoll = 0;
            var inherited = Quaternion.identity;
            Bend(_spine, spine, c * share, turn.Lean);
            Bend(_chest, chest + (_spine == null ? spine : 0), c * (1 - share), _spine == null ? turn.Lean : 0);
            Bend(_neck, neck, n, 0);
            Bend(_head, head + (_neck == null ? neck : 0), h + (_neck == null ? n : 0), 0);
            void Bend(Transform bone, float twist, float bend, float roll)
            {
                if (bone == null) return;
                // Compose cumulative offsets so combined yaw and pitch retain the camera axes.
                totalYaw += twist * _weight;
                totalPitch += bend * _weight;
                totalRoll += roll * _weight;
                var offset = Quaternion.AngleAxis(totalYaw, _root.up) * Quaternion.AngleAxis(totalPitch, _root.right)
                    * Quaternion.AngleAxis(totalRoll, _root.forward);
                bone.rotation = offset * Quaternion.Inverse(inherited) * bone.rotation;
                inherited = offset;
            }
            var camera = Quaternion.Euler(Mathf.Clamp(pitch, -LookRules.MaxPitch, LookRules.MaxPitch), lookYaw, 0);
            _hold?.Solve(_head.position, camera, action, _weight, dt);
        }

        internal VacHold Hold => _hold;
        internal StanceSteps Stance => _feet.Stance;

        public void Hidden() { _weight = 0f; _feet.Reset(); _hold?.ResetMotion(); }

        // Save local rotations around the entire chain, including kick overrides.
        // Restore only untouched outputs when the animator skips a bone.
        void Restore()
        {
            if (_hips)
            {
                if (_captured && (_hips.localPosition - _hipsWritten).sqrMagnitude < 1e-10f) _hips.localPosition = _hipsBase;
                else _hipsBase = _hips.localPosition;
            }
            for (int i = 0; i < _bones.Length; i++)
            {
                var bone = _bones[i];
                if (!bone) continue;
                var q = bone.localRotation;
                if (_captured && Mathf.Abs(Quaternion.Dot(q, _written[i])) > .999999f) bone.localRotation = _basis[i];
                else _basis[i] = q;
            }
        }

#if LYCOREIA_TEST
        internal void Sample(AvatarTurn turn)
        {
            float Angle(int i) => _bones[i] ? Quaternion.Angle(_basis[i], _written[i]) : 0;
            var (l, r, le, re) = _feet.Sample();
            twist = _lookTwist;
            steps = _feet.Count;
            stanceTrace = _feet.Metrics(turn.Hips);
            _hold?.Sample();
            trace = (turn.Hips, turn.Aim, Angle(0), Angle(1), Angle(2), Angle(3), l, r, le, re);
        }
        float _lookTwist;
        internal static float twist;
        internal static int steps;
        internal static (float left, float right, float blend, float twist) stanceTrace;
        internal static (float hips, float aim, float spine, float chest, float neck, float head,
            Vector3 left, Vector3 right, float leftError, float rightError) trace;
#endif

        internal void Capture()
        {
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i]) _written[i] = _bones[i].localRotation;
            if (_hips) _hipsWritten = _hips.localPosition;
            _captured = true;
        }
    }
}

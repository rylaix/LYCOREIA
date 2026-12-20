// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Lycoreia.Players;
using UnityEngine;

namespace Lycoreia.Game.Avatars
{
    /// <summary>The menu vac exports the sliding mesh and spiral as siblings of the
    /// vac bones. Write absolute local poses so neither inherits motion twice.</summary>
    internal sealed class VacParts
    {
        // Pivot coordinates include bind scale. Compensate translation in parent space
        // so the centre of the mouth stays fixed when the tube stretches.
        sealed class Section
        {
            readonly Transform part, parent;
            readonly Vector3 position, scale, pivot, center;
            readonly Quaternion rotation;
            readonly System.Numerics.Vector3 scaledPivot;

            internal Section(Renderer mesh, bool mouth)
            {
                part = mesh.transform;
                parent = part.parent;
                position = part.localPosition;
                scale = part.localScale;
                rotation = part.localRotation;
                var bounds = mesh.localBounds;
                center = bounds.center;
                pivot = mouth ? center + Vector3.forward * bounds.extents.z : center;
                scaledPivot = new(pivot.x * scale.x, pivot.y * scale.y, pivot.z * scale.z);
            }

            internal void Pose(float degrees, float width, float length)
            {
                var spin = Quaternion.AngleAxis(degrees, Vector3.forward);
                var delta = NozzleMotion.Compensation(scaledPivot, new(spin.x, spin.y, spin.z, spin.w), new(width, width, length));
                part.localScale = new Vector3(scale.x * width, scale.y * width, scale.z * length);
                part.localRotation = rotation * spin;
                part.localPosition = position + rotation * new Vector3(delta.X, delta.Y, delta.Z);
            }

            internal Vector3 Mouth => part.TransformPoint(pivot);
            internal Vector3 RestCenter => parent.TransformPoint(position + rotation * Vector3.Scale(scale, center));
#if LYCOREIA_TEST
            internal float Angle => (Quaternion.Inverse(rotation) * part.localRotation).eulerAngles.z;
            internal float Width => part.localScale.x / scale.x;
            internal float Length => part.localScale.z / scale.z;
            internal float Drift => Vector3.Distance(Mouth, parent.TransformPoint(position + rotation * Vector3.Scale(scale, pivot)));
#endif
        }

        readonly Section barrel, flaps;
        internal Vector3 Mouth => barrel.Mouth;
        internal Vector3 RestCenter => barrel.RestCenter;
        static readonly int SpiralColor = Shader.PropertyToID("_SpiralColor");
        readonly Transform sleeve, tip, spiral;
        readonly Renderer coil;
        readonly MaterialPropertyBlock block;
        readonly Vector3 sleeveRest, tipRest;
        readonly Quaternion spiralRest;
        Vector3 up, forward;
        float lastColor = -1;

        internal VacParts(Renderer handle, Transform marker, Renderer winding, Renderer tube, Renderer petals)
        {
            barrel = new Section(tube, true);
            if (petals) flaps = new Section(petals, false);
            if (handle && marker)
            {
                sleeve = handle.transform;
                tip = marker;
                sleeveRest = sleeve.localPosition;
                tipRest = tip.localPosition;
            }
            if (winding)
            {
                coil = winding;
                spiral = winding.transform;
                spiralRest = spiral.localRotation;
                block = new MaterialPropertyBlock();
            }
        }

        internal void Calibrate(Quaternion toVac, float scale)
        {
            if (!sleeve) return;
            var track = sleeve.parent;
            up = toVac * track.TransformVector(Vector3.up) / scale;
            forward = toVac * track.TransformVector(Vector3.forward) / scale;
        }

        internal Vector3 Animate(VacMechanism state)
        {
            var nozzle = state.Nozzle;
            barrel.Pose(nozzle.BarrelAngle, nozzle.Width, nozzle.Length);
            flaps?.Pose(nozzle.FlapAngle, nozzle.Width, nozzle.Length);
            var offset = state.Slide;
            if (sleeve && tip)
            {
                var slide = new Vector3(0, offset.Y, offset.Z);
                sleeve.localPosition = sleeveRest + slide;
                tip.localPosition = tipRest + slide;
            }
            if (spiral && coil)
            {
                spiral.localRotation = Quaternion.AngleAxis(state.Rotation, Vector3.forward) * spiralRest;
                if (state.Color != lastColor)
                {
                    coil.GetPropertyBlock(block);
                    block.SetFloat(SpiralColor, state.Color);
                    coil.SetPropertyBlock(block);
                    lastColor = state.Color;
                }
            }
            return up * offset.Y + forward * offset.Z;
        }

#if LYCOREIA_TEST
        internal float BarrelAngle, FlapAngle, Width, Length, MouthDrift;
        internal float Travel, Lift, Metres, Angle, Color = -1, SwitchTime, ShotTime;
        internal float TubeSpeed, CoilSpeed;
        bool measured;
        internal void Measure(VacMechanism state, float dt)
        {
            float oldBarrel = BarrelAngle, oldCoil = Angle;
            BarrelAngle = barrel.Angle;
            FlapAngle = flaps?.Angle ?? -1;
            Width = barrel.Width;
            Length = barrel.Length;
            MouthDrift = barrel.Drift;
            SwitchTime = state.SwitchTime;
            ShotTime = state.ShotTime;
            if (sleeve)
            {
                var delta = sleeve.localPosition - sleeveRest;
                Travel = -delta.z;
                Lift = delta.y;
                Metres = sleeve.parent.TransformVector(delta).magnitude;
            }
            if (spiral && coil)
            {
                Angle = (spiral.localRotation * Quaternion.Inverse(spiralRest)).eulerAngles.z;
                coil.GetPropertyBlock(block);
                Color = block.GetFloat(SpiralColor);
            }
            if (measured && dt > 0)
            {
                TubeSpeed = Mathf.DeltaAngle(oldBarrel, BarrelAngle) / dt;
                CoilSpeed = Mathf.DeltaAngle(oldCoil, Angle) / dt;
            }
            measured = true;
        }
#endif
    }
}

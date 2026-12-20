// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using V = System.Numerics.Vector3;

namespace Lycoreia.Players
{
    /// <summary>Oriented bounds of the front handle, expressed in the rigid vac frame.</summary>
    public readonly struct FrontHandle
    {
        public readonly V Center, Axis, Fingers, Inward;
        public readonly float HalfLength, Radius;

        public FrontHandle(V center, V x, V y, V z, V tip)
        {
            Center = center;
            // Extents are transformed vectors, so this also handles rotated and mirrored mounts.
            if (y.LengthSquared() > x.LengthSquared()) (x, y) = (y, x);
            if (z.LengthSquared() > x.LengthSquared()) (x, z) = (z, x);
            HalfLength = x.Length();
            Axis = V.Normalize(V.Dot(x, tip - center) < 0 ? -x : x);
            // Shaft radius is modelled at 72% of the end cap radius on the exported handle.
            Radius = Math.Min(y.Length(), z.Length()) * .72f;
            Fingers = V.Normalize(V.UnitZ - Axis * Axis.Z);
            Inward = V.Normalize(V.Cross(-Axis, Fingers));
        }

        // Centre of the exposed sleeve between the socket and the enlarged end cap.
        public V Anchor => Center + Axis * (HalfLength * Math.Clamp(HoldPose.HandleBias, 0, .66f));
        public float PalmDepth => Radius + HoldPose.HandlePadding;

        public float Distance(V contact)
        {
            var offset = contact - Center;
            return (offset - Axis * Math.Clamp(V.Dot(offset, Axis), -HalfLength, HalfLength)).Length();
        }

        public static float Angle(V direction, V axis) =>
            MathF.Acos(Math.Clamp(Math.Abs(V.Dot(V.Normalize(direction), V.Normalize(axis))), 0, 1)) * (180 / MathF.PI);
    }
}

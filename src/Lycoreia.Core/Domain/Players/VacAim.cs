// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using V = System.Numerics.Vector3;

namespace Lycoreia.Players
{
    public static class VacAim
    {
        // The exported grip's centre is on the crown side of the tank/barrel line.
        // A separate underside bar, when present, provides an independent sign check.
        public static V MeshUp(V tank, V barrel, V grip, V? bar = null)
        {
            V axis = V.Normalize(barrel - tank);
            V Radial(V p) => p - tank - V.Dot(p - tank, axis) * axis;
            var up = Radial(grip);
            if (bar.HasValue)
            {
                var down = Radial(bar.Value);
                if (up.LengthSquared() < 1e-8f) up = -down;
                else if (V.Dot(up, down) > 0) up = -up;
            }
            return up.LengthSquared() > 1e-8f ? V.Normalize(up) : V.Zero;
        }

        // Convergence corrects parallax without allowing a close or noisy eye estimate
        // to pull the muzzle far off the camera direction.
        public static V Direction(V eye, V ray, V muzzle)
        {
            var toEye = eye - muzzle;
            var lateral = toEye - V.Dot(toEye, ray) * ray;
            float range = Math.Max(HoldPose.AimDistance + V.Dot(toEye, ray), lateral.Length() * 29f);
            return V.Normalize(ray * Math.Max(1f, range) + lateral);
        }
    }
}

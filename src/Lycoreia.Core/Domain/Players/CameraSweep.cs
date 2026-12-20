// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
#if LYCOREIA_TEST
using System;

namespace Lycoreia.Players
{
    // Sample the sender clock independently of arrival jitter and render cadence.
    public struct CameraSweep
    {
        int packet;
        public bool Sample(string name, float time, bool network, out float yaw, out float pitch)
        {
            yaw = pitch = 0;
            if (network)
            {
                float sent = packet * .05f;
                float delay = (packet % 5) switch { 1 => .016f, 2 => -.009f, 3 => .012f, 4 => -.013f, _ => 0 };
                if (time + .00001f < sent + .014f + delay) return false;
                time = sent;
                packet++;
            }
            float t = Math.Clamp(time - .5f, 0, 3);
            float flick = Math.Min(1, t * 10);
            switch (name)
            {
                case "flick90": yaw = 90 * flick; break;
                case "flick180": yaw = 180 * flick; break;
                case "spin360": yaw = 360 * t; break;
                case "spin720": yaw = 720 * t; break;
                case "pitchstep": pitch = t == 0 || t >= 3 ? 0 : (int)(t * 2) % 2 == 0 ? 65 : -65; break;
                case "pitchfast": pitch = 65 * MathF.Sin(10 * MathF.PI * t); break;
            }
            return true;
        }
    }
}
#endif

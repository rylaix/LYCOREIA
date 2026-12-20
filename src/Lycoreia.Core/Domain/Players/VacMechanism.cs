// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using V = System.Numerics.Vector3;

namespace Lycoreia.Players
{
    /// <summary>Vac-local pump track and motor. The handle moves independently of the rear grip.</summary>
    public sealed class VacMechanism
    {
        // VacReload_SR2, MainC/root_vac/bone_vac_handle. Displacement and velocity
        // are in the export's local Y/Z plane, before the menu model's scale.
        readonly struct Key
        {
            public readonly V Offset, Slope;
            public Key(float lift, float pull, float dy, float dz)
            {
                Offset = new(0, lift, -pull);
                Slope = new(0, dy, dz);
            }
        }

        static readonly Key[] Track =
        {
            new(0, 0, .469f, -.414f),
            new(.01564f, .01381f, .545f, -1.458f),
            new(.03636f, .09722f, .314f, -4.233f),
            new(.03655f, .29598f, .003f, -2.981f),
            new(.03655f, .29598f, 0, 0),
            new(.03655f, .29484f, 0, .271f),
            new(.03654f, .26440f, 0, 1.758f),
            new(.03648f, .17880f, -.004f, 2.947f),
            new(.03629f, .06794f, -.547f, 2.682f),
            new(0, 0, -.544f, 1.019f),
            new(0, 0, 0, 0)
        };

        static V Sample(float time)
        {
            float frame = time * 30;
            int i = (int)frame;
            if (i >= Track.Length - 1) return default;
            float u = frame - i, v = 1 - u;
            var a = Track[i];
            var b = Track[i + 1];
            return V.Lerp(a.Offset, b.Offset, u * u * (1 + 2 * v))
                + (v * a.Slope - u * b.Slope) * (u * v / 30);
        }

        public readonly NozzleMotion Nozzle;
        public VacMechanism() => Nozzle = new NozzleMotion(this);

        public V Slide { get; private set; }
        public float SwitchTime { get; private set; } = 1;
        public float Rotation { get; private set; }
        public float Color { get; private set; } = .5f;
        public float ShotTime { get; private set; } = 2;
        V interruption;
        float clipTime = 1;
        float timer, intensity, firing;
        int mode, direction = 1;

        public void Switch()
        {
            interruption = Slide;
            clipTime = SwitchTime = 0;
        }

        public void Fire(bool empty)
        {
            Nozzle.Fire(empty);
            // Expel is an impulse. Bridge successive impulses over the default cooldown.
            firing = ActionPose.ShotDuration;
            ShotTime = 0;
        }

        public void Step(float dt, bool suction)
        {
            if (dt <= 0) return;
            SwitchTime = Math.Min(1, SwitchTime + dt);
            if (clipTime < 1)
            {
                clipTime += dt * Math.Max(.01f, ActionPose.PumpSpeed);
                float t = clipTime;
                float fade = Math.Min(1, t * 10);
                var sample = Sample(t) * ActionPose.PumpScale;
                Slide = interruption == default ? sample : V.Lerp(interruption, sample, fade * fade * (3 - 2 * fade));
                if (t >= 1f / 3) clipTime = 1;
            }
            ShotTime = Math.Min(2, ShotTime + dt);
            if (firing > 0)
            {
                float active = Math.Min(firing, dt);
                Motor(active, 1);
                firing -= active;
                dt -= active;
            }
            if (dt > 0) Motor(dt, suction ? -1 : 0);
        }

        void Motor(float dt, int next)
        {
            if (next != mode)
            {
                if (next != 0)
                {
                    direction = next;
                    timer = Math.Max(timer, next > 0 ? .2f : .4f);
                }
                else if (mode > 0) timer = Math.Min(1, timer * 3);
                mode = next;
            }
            Nozzle.Step(dt, mode);
            float target = .5f + .5f * mode;
            Color += Math.Clamp(target - Color, -2 * dt, 2 * dt);
            intensity = Math.Min(1, intensity + dt);
            float start = timer;
            timer = Math.Clamp(timer + (mode == 0 ? -dt : dt), 0, 1);
            // Both up curves have reached their last key by the mode's minimum
            // timer. Both down curves use the same unweighted Hermite segment.
            float area = mode != 0 ? dt : Coast(start) - Coast(timer);
            Rotation = (Rotation + direction * ActionPose.CoilSpeed * intensity * area) % 360;
        }

        // Integral of smoothstep plus the last key's small negative tangent.
        static float Coast(float t) => t * t * t * (1 - .5f * t + .0065668f * (1f / 3 - .25f * t));
    }
}

// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
#if LYCOREIA_TEST
using Il2CppMonomiPark.SlimeRancher.Player.PlayerItems;
using UnityEngine;

namespace Lycoreia.Game.Avatars
{
    /// <summary>Compare local and remote vac motion on the same render clock.</summary>
    internal static class VacPartTrace
    {
        internal static readonly bool Enabled = Environment.GetEnvironmentVariable("LYCOREIA_TEST_VAC_PARTS") == "1";
        static VacuumItem item;
        static Transform handle, coil, barrel, flaps;
        static double retryAt;

        internal static void Local()
        {
            double time = Time.unscaledTimeAsDouble;
            if (!item || !handle || !coil)
            {
                if (time < retryAt) return;
                retryAt = time + 1;
                item = GameActorWorld.LocalVacuum;
                if (!item) return;
                coil = item._spinningVacTransform;
                if (!coil || !coil.parent) return;
                barrel = coil.Find("bone_vac_barrel");
                flaps = coil.parent.Find("mesh_vac_flaps/vac_flaps_base");
                handle = coil.parent.Find("bone_vac_handle");
                if (!handle) return;
            }
            // The binding can be acquired mid-stroke. Compare to the exported rest pose.
            var position = handle.localPosition;
            var colors = item._vacColorAnimator;
            float color = colors ? colors._colorVal : -1;
            var scale = barrel ? barrel.localScale : Vector3.zero;
            float angle = flaps ? flaps.localEulerAngles.z : -1;
            Log.Info($"[vac-parts] t={time:F4} local radial={scale.x:F5} axial={scale.z:F5} flapDeg={angle:F2} mode={item._vacMode} pumpZ={.745256f - position.z:F5} pumpY={position.y + .307023f:F5} coilDeg={coil.localEulerAngles.z:F2} spiral={color:F4}");
        }

        internal static void Remote(string id, VacHold hold, float coneGap)
        {
            var p = hold.Mechanism;
            Log.Info($"[vac-parts] t={Time.unscaledTimeAsDouble:F4} id={id} kickM={hold.KickDistance:F5} liftM={hold.KickLift:F5} joltDeg={hold.Jolt:F3} tubeDeg={p.BarrelAngle:F2} tubeDps={p.TubeSpeed:F2} coilDps={p.CoilSpeed:F2} flapDeg={p.FlapAngle:F2} radial={p.Width:F5} axial={p.Length:F5} mouthDrift={p.MouthDrift:F6} nozzleM={coneGap:F6} lookDeg={hold.AimError:F3} pumpT={p.SwitchTime:F4} pumpZ={p.Travel:F5} pumpY={p.Lift:F5} pumpM={p.Metres:F5} handleM={hold.AxisDistance:F5} shotT={p.ShotTime:F4} coilDeg={p.Angle:F2} spiral={p.Color:F4}");
        }
    }
}
#endif

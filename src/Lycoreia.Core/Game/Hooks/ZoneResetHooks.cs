// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using HarmonyLib;
using Il2Cpp;

namespace Lycoreia.Game.Hooks
{
    static class ZoneReset
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 60_000);

        /// <summary>False on a guest in a session: the host's reset reaches it as normal actor spawns and destroys.</summary>
        internal static bool MayRun(ZoneDirector zone, string step)
        {
            if (!HookGuard.Active || !Mod.IsGuest) return true;
            string name = null; try { name = zone != null ? zone.name : null; } catch { }
            Rl.Info("zone-reset:" + step, $"zone reset {step} skipped on the guest ({name ?? "?"})");
            Mod.Diagnostics?.Record("world", "zone-reset-skipped", $"step={step}; zone={name}");
            return false;
        }
    }

    [HarmonyPatch(typeof(ZoneDirector), nameof(ZoneDirector.ResetCrates))]
    static class ZoneResetCratesHook
    {
        static bool Prefix(ZoneDirector __instance)
        {
            try { return ZoneReset.MayRun(__instance, "crates"); }
            catch (Exception e) { HookGuard.Fail("ZoneDirector.ResetCrates", e); return true; }
        }
    }

    [HarmonyPatch(typeof(ZoneDirector), nameof(ZoneDirector.ResetAuxItems))]
    static class ZoneResetAuxItemsHook
    {
        static bool Prefix(ZoneDirector __instance)
        {
            try { return ZoneReset.MayRun(__instance, "aux-items"); }
            catch (Exception e) { HookGuard.Fail("ZoneDirector.ResetAuxItems", e); return true; }
        }
    }
}

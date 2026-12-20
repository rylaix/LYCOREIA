// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.DataModel;

namespace Lycoreia.Game.Hooks
{
    [HarmonyPatch(typeof(AmmoModel), nameof(AmmoModel.Reset))]
    static class AmmoModelResetGuard
    {
        static void Prefix(AmmoModel __instance, Il2CppReferenceArray<AmmoSlotDefinition> ammoSlotDefinitions)
        {
            try
            {
                var slots = __instance?.Slots; if (slots == null || ammoSlotDefinitions == null) return;
                if (slots.Length <= ammoSlotDefinitions.Length) return;
                Log.Warn($"storage model had {slots.Length} slots for {ammoSlotDefinitions.Length} definitions: started empty instead of failing the load");
                Mod.Diagnostics?.Record("world", "ammo-reset-mismatch", $"slots={slots.Length}; defs={ammoSlotDefinitions.Length}");
                __instance.Slots = null;
            }
            catch (Exception e) { HookGuard.Fail("AmmoModel.Reset", e); }
        }
    }
}

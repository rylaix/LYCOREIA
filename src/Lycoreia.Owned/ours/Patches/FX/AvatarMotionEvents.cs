// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Player;
using Il2CppMonomiPark.SlimeRancher.Player.CharacterController.Abilities;
using Il2CppMonomiPark.SlimeRancher.Player.PlayerItems;
using Lycoreia.Net.Messages;

namespace Lycoreia.Owned.Patches.FX;

[HarmonyPatch(typeof(AmmoSlotManager), "SetSelectedSlot")]
internal static class OnSlotSelected
{
    static void Postfix(AmmoSlotManager __instance, bool __result)
    {
        if (__result) Publish(__instance);
    }

    internal static void Publish(AmmoSlotManager ammo)
    {
        if (SceneContext.Instance?.PlayerState?.Ammo?.Pointer == ammo.Pointer)
            OnVacuumSuctionStarted.Publish(PlayerFxKind.SlotChange);
    }
}

[HarmonyPatch(typeof(AmmoSlotManager), "NextAmmoSlot")]
internal static class OnSlotNext
{
    static void Postfix(AmmoSlotManager __instance) => OnSlotSelected.Publish(__instance);
}

[HarmonyPatch(typeof(AmmoSlotManager), "PrevAmmoSlot")]
internal static class OnSlotPrevious
{
    static void Postfix(AmmoSlotManager __instance) => OnSlotSelected.Publish(__instance);
}

[HarmonyPatch(typeof(VacuumItem), "ShootEffect")]
internal static class OnVacShot
{
    static void Postfix() => OnVacuumSuctionStarted.Publish(PlayerFxKind.Shoot);
}

// Expel checks the held object before the slot. Inspect the slot before
// PopFromSelectedSlot so firing the last item cannot also send a dry shot.
[HarmonyPatch(typeof(VacuumItem), nameof(VacuumItem.Expel), new[] { typeof(float) })]
internal static class OnVacEmptyShot
{
    static void Prefix(VacuumItem __instance)
    {
        if (!Mod.IsNetworkActive || !__instance || __instance._held) return;
        var ammo = SceneContext.Instance?.PlayerState?.Ammo;
        if (ammo != null && !ammo.HasSelectedAmmo())
            OnVacuumSuctionStarted.Publish(PlayerFxKind.ShootEmpty);
    }
}

// Called from the powered branch of JetpackAbilityBehavior.Update, even when audio is muted.
[HarmonyPatch(typeof(JetpackAbilityBehavior), "UpdateJetpackRunAudio")]
internal static class OnJetThrust
{
    static float next;
    static void Postfix()
    {
        float now = UnityEngine.Time.unscaledTime;
        if (now < next || !Mod.IsNetworkActive || Mod.LocalId == null) return;
        next = now + .1f;
        Mod.Node.SendAuto(new JetThrust { PlayerId = Mod.LocalId });
    }
}

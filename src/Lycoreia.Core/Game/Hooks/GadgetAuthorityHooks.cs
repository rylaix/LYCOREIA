// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Caretaker;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Sanctuary;
using Il2CppMonomiPark.SlimeRancher.World;
using Lycoreia.Game.World;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;

namespace Lycoreia.Game.Hooks
{
    static class GadgetAuthority
    {
        static readonly Dictionary<string, int> Skipped = new Dictionary<string, int>();

        static void NoteSkipped(string what)
        {
            Skipped.TryGetValue(what, out int n); Skipped[what] = ++n;
            if (n == 1 || n == 100 || n % 1000 == 0) Mod.Diagnostics?.Record("gadgets", "trigger-skipped", $"what={what}; count={n}; reason=guest");
        }

        /// <summary>Trigger gadgets: the host runs the native body and may consume a guest's actor; a guest skips it while the host
        /// has the gadget loaded, and runs it itself when the host is in another scene group.</summary>
        internal static bool EnterTrigger(string what, out bool consume)
        {
            consume = false;
            try
            {
                if (!Mod.IsNetworkActive) return true;
                if (!GadgetTriggerRules.MayAct(true, Mod.IsHost)) { if (!ActorRuntime.HostSharesScene()) return true; NoteSkipped(what); return false; }
                SlimeFoodAuthorityHook.HostConsumeDepth++; consume = true; return true;
            }
            catch (Exception e) { HookGuard.Fail(what, e); return true; }
        }

        internal static Exception LeaveTrigger(Exception e, bool consume) { if (consume && SlimeFoodAuthorityHook.HostConsumeDepth > 0) SlimeFoodAuthorityHook.HostConsumeDepth--; return e; }

        /// <summary>Timers and spawners that write shared state: host only online, unless the host is in another scene group.</summary>
        internal static bool HostOnly(string what)
        {
            try
            {
                if (GadgetTriggerRules.MayAct(Mod.IsNetworkActive, Mod.IsHost) || !ActorRuntime.HostSharesScene()) return true;
                NoteSkipped(what); return false;
            }
            catch (Exception e) { HookGuard.Fail(what, e); return true; }
        }
    }

    [HarmonyPatch(typeof(GadgetChickenCloner), nameof(GadgetChickenCloner.OnTriggerEnter))]
    static class ChickenClonerHostOnlyHook
    {
        static bool Prefix(out bool __state) => GadgetAuthority.EnterTrigger("GadgetChickenCloner.OnTriggerEnter", out __state);
        static Exception Finalizer(Exception __exception, bool __state) => GadgetAuthority.LeaveTrigger(__exception, __state);
    }

    [HarmonyPatch(typeof(LemonPhasor), nameof(LemonPhasor.OnTriggerEnter))]
    static class LemonPhasorHostOnlyHook
    {
        static bool Prefix(out bool __state) => GadgetAuthority.EnterTrigger("LemonPhasor.OnTriggerEnter", out __state);
        static Exception Finalizer(Exception __exception, bool __state) => GadgetAuthority.LeaveTrigger(__exception, __state);
    }

    [HarmonyPatch(typeof(GordoSnare), nameof(GordoSnare.OnTriggerEnter))]
    static class GordoSnareTriggerHostOnlyHook
    {
        static bool Prefix(out bool __state) => GadgetAuthority.EnterTrigger("GordoSnare.OnTriggerEnter", out __state);
        static Exception Finalizer(Exception __exception, bool __state) => GadgetAuthority.LeaveTrigger(__exception, __state);
    }

    /// <summary>The random gordo of a baited snare is rolled by the host only; the result reaches the guests as a SnareState.</summary>
    [HarmonyPatch(typeof(SnareModel), nameof(SnareModel.SnareGordo), new Type[0])]
    static class SnareRollHostOnlyHook
    {
        static bool Prefix(ref bool __result)
        {
            if (GadgetAuthority.HostOnly("SnareModel.SnareGordo")) return true;
            __result = false; return false;
        }
    }

    /// <summary>The echo itself is an actor: only the host spawns it (the guest sees the replica).</summary>
    [HarmonyPatch(typeof(EchoNet), nameof(EchoNet.SpawnAt))]
    static class EchoNetSpawnHostOnlyHook { static bool Prefix() => GadgetAuthority.HostOnly("EchoNet.SpawnAt"); }

    [HarmonyPatch(typeof(DecoSpawner), nameof(DecoSpawner.Tick))]
    static class DecoSpawnerTickHostOnlyHook { static bool Prefix() => GadgetAuthority.HostOnly("DecoSpawner.Tick"); }

    [HarmonyPatch(typeof(SprinkleCanister), nameof(SprinkleCanister.Tick))]
    static class SprinkleTickHostOnlyHook { static bool Prefix() => GadgetAuthority.HostOnly("SprinkleCanister.Tick"); }

    [HarmonyPatch(typeof(SprinkleCanister), nameof(SprinkleCanister.FastForward))]
    static class SprinkleFastForwardHostOnlyHook { static bool Prefix() => GadgetAuthority.HostOnly("SprinkleCanister.FastForward"); }

    [HarmonyPatch(typeof(SprinkleCanister), nameof(SprinkleCanister.UpdateToTime))]
    static class SprinkleUpdateToTimeHostOnlyHook { static bool Prefix() => GadgetAuthority.HostOnly("SprinkleCanister.UpdateToTime"); }

    /// <summary>A gadget stacked on another one (the placing seat only runs this); the other seats never learn the stack otherwise.</summary>
    [HarmonyPatch(typeof(Gadget), nameof(Gadget.AddStackedGadget))]
    static class GadgetStackHook
    {
        static void Postfix(Gadget __instance, Gadget gadget)
        {
            try
            {
                if (!GadgetAdapter.On || __instance == null || gadget == null) return;
                var parent = __instance.GetModel(); var child = gadget.GetModel(); if (parent == null || child == null) return;
                long p = parent.actorId.Value, c = child.actorId.Value; if (!StackRules.Valid(p, c)) return;
                var m = new GadgetStack { Parent = p, Child = c };
                if (Mod.IsHost) Mod.Node.SendToAll(m); else Mod.Node.SendToHost(m);
                Mod.Diagnostics?.Record("gadgets", "stack-sent", $"parent={p}; child={c}");
            }
            catch (Exception e) { HookGuard.Fail("Gadget.AddStackedGadget", e); }
        }
    }
}

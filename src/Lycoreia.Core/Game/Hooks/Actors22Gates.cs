// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.World;
using Lycoreia.Actors;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    static class Actors22Gates
    {
        static readonly Dictionary<MethodBase, int> MethodIndex = new Dictionary<MethodBase, int>();
        static readonly HashSet<long> Logged = new HashSet<long>();
        static readonly TimedFlagCache Leaders = new TimedFlagCache(1.0);

        /// <summary>False when the component belongs to an actor this seat does not own.</summary>
        internal static bool OwnerRuns(Component c, MethodBase method)
        {
            if (!HookGuard.Active || c == null) return true;
            if (BehaviourAuthority.ShouldRun(c)) return true;
            if (Logged.Count < 4096)
            {
                if (!MethodIndex.TryGetValue(method, out int idx)) MethodIndex[method] = idx = MethodIndex.Count + 1;
                var l = ActorLink.Of(c);
                if (l && Logged.Add(l.Id * 64 + idx))
                    Mod.Diagnostics?.Record("actors", "replica-behaviour-skipped", $"id={l.Id}; owner={l.CurrentOwnerId}; step={method?.DeclaringType?.Name}.{method?.Name}");
            }
            return false;
        }

        /// <summary>True when this seat leads spawning around the spawner (cached for a second per spawner).</summary>
        internal static bool LeadsSpawner(PeriodicActorSpawner s)
        {
            if (!HookGuard.Active || s == null) return true;
            // Scene groups can reuse world coordinates. A host in another scene group must not
            // suppress a guest spawner merely because the host's stale/remote position overlaps it.
            if (Mod.IsGuest && !ActorRuntime.HostSharesScene()) return true;
            return Leaders.Get(s.GetInstanceID(), Time.unscaledTimeAsDouble, () => ActorRuntime.IsSpawnLeader(s.transform.position));
        }
    }

    [HarmonyPatch]
    static class ActorComponentOwnerOnlyHook
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SlimeEatWater), nameof(SlimeEatWater.Update));
            yield return AccessTools.Method(typeof(SlimeEatWater), nameof(SlimeEatWater.Produce));
            yield return AccessTools.Method(typeof(SlimeEatWater), nameof(SlimeEatWater.EatImmediate));
            yield return AccessTools.Method(typeof(SlimeEatAsh), nameof(SlimeEatAsh.Update));
            yield return AccessTools.Method(typeof(SlimeEatAsh), nameof(SlimeEatAsh.Produce));
            yield return AccessTools.Method(typeof(SlimeEatAsh), nameof(SlimeEatAsh.EatImmediate));
            yield return AccessTools.Method(typeof(PollenCloudController), nameof(PollenCloudController.Update));
            yield return AccessTools.Method(typeof(VineBulbBreakOnImpact), nameof(VineBulbBreakOnImpact.BreakOpen));
        }

        static bool Prefix(Component __instance, MethodBase __originalMethod)
        {
            try { return Actors22Gates.OwnerRuns(__instance, __originalMethod); }
            catch (Exception e) { HookGuard.Fail("actor-owner-only", e); return true; }
        }
    }

    [HarmonyPatch]
    static class PeriodicSpawnerLeaderHook
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PeriodicActorSpawner), nameof(PeriodicActorSpawner.FixedUpdate));
            yield return AccessTools.Method(typeof(PeriodicActorSpawner), nameof(PeriodicActorSpawner.DoSpawn));
        }

        static bool Prefix(PeriodicActorSpawner __instance)
        {
            try { return Actors22Gates.LeadsSpawner(__instance); }
            catch (Exception e) { HookGuard.Fail("PeriodicActorSpawner", e); return true; }
        }
    }
}

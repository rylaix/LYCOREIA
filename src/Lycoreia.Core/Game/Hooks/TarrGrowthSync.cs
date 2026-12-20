// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Slime;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class TarrGrowthSync
    {
        sealed class Entry
        {
            public TarrGrowthController C; public uint Key; public double SeenAt;
            public int AppliedRev = -1; public bool Burst;
            public bool Held; public double HeldGrowth, HeldSpawn;
            public bool Sent; public double SentValue, SentAt; public ushort Seq;
        }
        sealed class Wanted { public ushort Seq; public double Eaten; public int Rev; }

        static readonly Dictionary<IntPtr, Entry> Known = new Dictionary<IntPtr, Entry>();
        static readonly Dictionary<uint, Wanted> Want = new Dictionary<uint, Wanted>();
        static readonly List<IntPtr> Scratch = new List<IntPtr>();
        static bool _installed; static int _rev; static double _nextPrune;

        static double Now => Time.unscaledTimeAsDouble;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<TarrGrowthState>(Side.Guest, (c, m) => GuestReceive(m));
            Mod.Snapshots.Register(SnapStep.Components, SendSnapshot);
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset()
        {
            Want.Clear();
            foreach (var e in Known.Values)
            {
                e.AppliedRev = -1; e.Sent = false; e.Burst = false;
                try { if (e.C != null) Release(e.C, e); } catch (Exception ex) { HookGuard.Fail("tarr-growth.reset", ex); }
            }
        }

        /// <summary>False on a guest while the host has the growth loaded: that seat never spawns, eats or explodes it on its own.</summary>
        internal static bool MayRun() => !HookGuard.Active || TarrGrowthRules.MaySimulate(Mod.IsHost) || !ActorRuntime.HostSharesScene();

        /// <summary>Gives the native timers back (session over, or the host left the scene and this seat runs the growth again).</summary>
        static void Release(TarrGrowthController c, Entry e)
        {
            if (!e.Held) return; e.Held = false; e.AppliedRev = -1;
            if (c._nextGrowthTime >= TarrGrowthRules.FarFuture) c._nextGrowthTime = e.HeldGrowth;
            if (c._nextSpawnTime >= TarrGrowthRules.FarFuture) c._nextSpawnTime = e.HeldSpawn;
        }

        static Entry EntryOf(TarrGrowthController c, double now)
        {
            if (!Known.TryGetValue(c.Pointer, out var e))
            {
                var go = c.gameObject; var p = go.transform.position;
                Known[c.Pointer] = e = new Entry { C = c, Key = TarrGrowthRules.Key(go.name, p.x, p.y, p.z) };
            }
            e.SeenAt = now;
            if (now >= _nextPrune) { _nextPrune = now + 30; Prune(now); }
            return e;
        }

        static void Prune(double now)
        {
            Scratch.Clear();
            foreach (var kv in Known) if (now - kv.Value.SeenAt > 30) Scratch.Add(kv.Key);
            foreach (var k in Scratch) Known.Remove(k);
        }

        // ---- hooks

        internal static void BeforeUpdate(TarrGrowthController c)
        {
            if (!HookGuard.Active || Mod.IsHost) return;
            var e = EntryOf(c, Now);
            if (!ActorRuntime.HostSharesScene()) { Release(c, e); return; }                 // the host is elsewhere: this seat runs it like offline
            if (!e.Held) { e.Held = true; e.HeldGrowth = c._nextGrowthTime; e.HeldSpawn = c._nextSpawnTime; }
            c._nextGrowthTime = TarrGrowthRules.FarFuture;                                 // the host grows it and spawns its Tarr
            c._nextSpawnTime = TarrGrowthRules.FarFuture;
            if (Want.TryGetValue(e.Key, out var w) && w.Rev != e.AppliedRev) Apply(c, e, w);
        }

        internal static void AfterUpdate(TarrGrowthController c)
        {
            if (!HookGuard.Active || !Mod.IsHost) return;
            double now = Now; var e = EntryOf(c, now);
            Publish(e, c._eatenCount, c._explodeCount, now);
        }

        /// <summary>The host's explosion or clearing, sent at once (the object is destroyed right after).</summary>
        internal static void AfterImmediate(TarrGrowthController c, bool damagePlayer)
        {
            if (!HookGuard.Active || !Mod.IsHost) return;
            double now = Now; var e = EntryOf(c, now);
            Publish(e, damagePlayer ? TarrGrowthRules.BurstCode : TarrGrowthRules.ClearedCode, c._explodeCount, now);
        }

        static void Publish(Entry e, double eaten, int explodeCount, double now)
        {
            if (!TarrGrowthRules.ShouldSend(e.Sent, e.SentValue, eaten, explodeCount, now, e.SentAt)) return;
            e.Sent = true; e.SentValue = eaten; e.SentAt = now;
            Mod.Node.SendToAll(new TarrGrowthState { Key = e.Key, Seq = ++e.Seq, Eaten = eaten }, Delivery.Reliable);
        }

        // ---- guest side

        static void Apply(TarrGrowthController c, Entry e, Wanted w)
        {
            e.AppliedRev = w.Rev;
            int explode = c._explodeCount;
            switch (TarrGrowthRules.PhaseOf(w.Eaten, explode))
            {
                case GrowthPhase.Growing:
                    c.SetEatenCount(w.Eaten); break;
                case GrowthPhase.Bursting:
                    c.SetEatenCount(w.Eaten);
                    if (!e.Burst) { e.Burst = true; c.StartCoroutine(c.ReachedTarget(true)); }   // same explosion as the host, without its Tarr spawns
                    break;
                case GrowthPhase.Burst:
                    if (!e.Burst) { e.Burst = true; c.ImmediateReachedTarget(true); }
                    break;
                case GrowthPhase.Cleared:
                    if (!e.Burst) { e.Burst = true; c.ImmediateReachedTarget(false); }
                    break;
            }
            Mod.Diagnostics?.Record("tarr-growth", "applied", $"key={e.Key:x8}; eaten={w.Eaten:0.##}; explode={explode}");
        }

        static void GuestReceive(TarrGrowthState m)
        {
            if (!Mod.IsNetworkActive) return;
            bool known = Want.TryGetValue(m.Key, out var w);
            if (!TarrGrowthRules.Accept(known, known ? w.Seq : (ushort)0, m.Seq)) return;
            if (!known) Want[m.Key] = w = new Wanted();
            w.Seq = m.Seq; w.Eaten = m.Eaten; w.Rev = ++_rev;
        }

        static void SendSnapshot(SnapshotContext ctx)
        {
            if (!Mod.IsHost) return;
            double now = Now;
            foreach (var e in Known.Values)
            {
                if (e.C == null) continue;
                try { ctx.Send(new TarrGrowthState { Key = e.Key, Seq = ++e.Seq, Eaten = e.C._eatenCount }); }
                catch (Exception ex) { HookGuard.Fail("tarr-growth.snapshot", ex); }
            }
        }
    }

    [HarmonyPatch(typeof(TarrGrowthController), nameof(TarrGrowthController.Update))]
    static class TarrGrowthUpdateHook
    {
        static void Prefix(TarrGrowthController __instance)
        {
            try { TarrGrowthSync.BeforeUpdate(__instance); }
            catch (Exception e) { HookGuard.Fail("TarrGrowthController.Update", e); }
        }
        static void Postfix(TarrGrowthController __instance)
        {
            try { TarrGrowthSync.AfterUpdate(__instance); }
            catch (Exception e) { HookGuard.Fail("TarrGrowthController.Update", e); }
        }
    }

    /// <summary>Tarr and sludge spawns and the eating of food belong to the host.</summary>
    [HarmonyPatch]
    static class TarrGrowthHostOnlyHook
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TarrGrowthController), nameof(TarrGrowthController.SpawnTarr));
            yield return AccessTools.Method(typeof(TarrGrowthController), nameof(TarrGrowthController.ExplodeSpawnTarr));
            yield return AccessTools.Method(typeof(TarrGrowthController), nameof(TarrGrowthController.DoEat));
        }
        static bool Prefix()
        {
            try { return TarrGrowthSync.MayRun(); }
            catch (Exception e) { HookGuard.Fail("TarrGrowthController.host-only", e); return true; }
        }
    }

    /// <summary>The host's growth eats a guest's food too: the food's destroy goes out to every seat instead of being suppressed.</summary>
    [HarmonyPatch(typeof(TarrGrowthController), nameof(TarrGrowthController.MaybeEat))]
    static class TarrGrowthEatHook
    {
        static bool Prefix(out bool __state)
        {
            __state = false;
            try
            {
                if (!HookGuard.Active) return true;
                if (!Mod.IsHost) return !ActorRuntime.HostSharesScene();
                SlimeFoodAuthorityHook.HostConsumeDepth++; __state = true; return true;
            }
            catch (Exception e) { HookGuard.Fail("TarrGrowthController.MaybeEat", e); return true; }
        }
        static Exception Finalizer(Exception __exception, bool __state)
        {
            if (__state && SlimeFoodAuthorityHook.HostConsumeDepth > 0) SlimeFoodAuthorityHook.HostConsumeDepth--;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(TarrGrowthController), nameof(TarrGrowthController.ImmediateReachedTarget))]
    static class TarrGrowthImmediateHook
    {
        static void Postfix(TarrGrowthController __instance, bool damagePlayer)
        {
            try { TarrGrowthSync.AfterImmediate(__instance, damagePlayer); }
            catch (Exception e) { HookGuard.Fail("TarrGrowthController.ImmediateReachedTarget", e); }
        }
    }
}

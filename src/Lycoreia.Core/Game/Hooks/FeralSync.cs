// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class FeralSync
    {
        sealed class Inst { public long Id; public bool Known, Replica; public double CheckedAt, SeenAt; public int AppliedRev = -1; public bool Due; }
        sealed class OwnedState { public ushort Seq; public bool Feral, Announced; }
        sealed class Wanted { public string Owner; public ushort Seq; public bool Feral; public int Rev; }

        static readonly Dictionary<IntPtr, Inst> Insts = new Dictionary<IntPtr, Inst>();
        static readonly Dictionary<long, OwnedState> Owned = new Dictionary<long, OwnedState>();
        static readonly Dictionary<long, Wanted> Want = new Dictionary<long, Wanted>();
        static readonly List<IntPtr> Scratch = new List<IntPtr>();
        static readonly List<long> IdScratch = new List<long>();
        static bool _installed, _applying; static int _rev; static double _nextPrune;

        static double Now => Time.unscaledTimeAsDouble;
        static bool Active => Mod.IsNetworkActive && Mod.Actors != null && Mod.Initialised;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<FeralStates>(Side.Host, (c, m) => HostReceive(c, m));
            Mod.Node.On<FeralStates>(Side.Guest, (c, m) => GuestReceive(m));
            Mod.Snapshots.Register(SnapStep.SlimeBehavior, SendSnapshot);
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset()
        {
            Owned.Clear(); Want.Clear();
            foreach (var st in Insts.Values) { st.CheckedAt = 0; st.AppliedRev = -1; }
        }

        /// <summary>MakeFeral outside this class's own apply runs only on the owner.</summary>
        internal static bool MayMakeFeral(SlimeFeral f) => _applying || BehaviourAuthority.ShouldRun(f);

        /// <summary>Returns false to skip the native UpdateInstance (this seat holds a replica).</summary>
        internal static bool BeforeUpdate(SlimeFeral f)
        {
            if (!Active) { if (Insts.Count > 0) Insts.Remove(f.Pointer); return true; }
            double now = Now;
            var st = StateOf(f, now);
            if (!st.Known) return true;
            if (!st.Replica) { if (st.Due) Observe(f, st); return true; }
            if (Want.TryGetValue(st.Id, out var w) && w.Rev != st.AppliedRev) Apply(f, st, w);
            return false;
        }

        static Inst StateOf(SlimeFeral f, double now)
        {
            var ptr = f.Pointer;
            if (!Insts.TryGetValue(ptr, out var st)) Insts[ptr] = st = new Inst();
            st.SeenAt = now;
            if (now >= _nextPrune) { _nextPrune = now + 15; Prune(now); }
            if (now < st.CheckedAt) return st;
            st.CheckedAt = now + FeralRules.CheckSeconds;
            var link = ActorLink.Of(f);
            long id = link ? link.Id : 0; bool replica = link && !link.LocallyOwned;
            if (id != st.Id) { st.Id = id; st.Known = false; st.AppliedRev = -1; }
            if (st.Known && st.Replica && !replica && Owned.TryGetValue(id, out var o)) o.Announced = false;   // this seat simulates it now: report what it holds
            st.Replica = replica; st.Known = id > 0;
            st.Due = true;
            return st;
        }

        // ---- owner side

        static void Observe(SlimeFeral f, Inst st)
        {
            st.Due = false;
            bool feral;
            try { feral = f.IsFeral(); } catch { return; }                                    // no model yet
            if (!Owned.TryGetValue(st.Id, out var o)) Owned[st.Id] = o = new OwnedState();
            if (!FeralRules.ShouldAnnounce(o.Announced, o.Feral, feral)) return;
            o.Announced = true; o.Feral = feral; o.Seq++;
            Send(new FeralState { ActorId = st.Id, Seq = o.Seq, Feral = feral });
            Mod.Diagnostics?.Record("feral", "announce", $"actor={st.Id}; feral={feral}");
        }

        static void Send(FeralState s)
        {
            var m = new FeralStates(); m.States.Add(s);
            if (Mod.IsHost) Mod.Node.SendToAll(m, Delivery.Reliable); else Mod.Node.SendToHost(m, Delivery.Reliable);
        }

        // ---- replica side

        static void Apply(SlimeFeral f, Inst st, Wanted w)
        {
            st.AppliedRev = w.Rev;
            bool now;
            try { now = f.IsFeral(); } catch { st.AppliedRev = -1; return; }
            if (!FeralRules.NeedsApply(true, w.Feral, now)) return;
            _applying = true;
            try
            {
                using (Applying.Enter()) { if (w.Feral) f.MakeFeral(); else f.MakeNotFeral(false); }
                Mod.Diagnostics?.Record("feral", "applied", $"actor={st.Id}; feral={w.Feral}");
            }
            catch (Exception e) { HookGuard.Fail("feral.apply", e); }
            finally { _applying = false; }
        }

        // ---- network

        static Verdict HostReceive(Ctx c, FeralStates m)
        {
            if (!Active) return Verdict.Reject;
            var relay = new FeralStates();
            foreach (var s in m.States)
            {
                if (!FeralRules.Valid(s.ActorId)) continue;
                if (!Mod.Actors.Table.TryGet(s.ActorId, out var e) || e.Owner != c.SenderId) continue;   // only the owner speaks for a slime
                if (Store(s, e.Owner)) relay.States.Add(s);
            }
            if (relay.States.Count > 0) Mod.Node.SendToAllExcept(relay, c.Sender);
            return Verdict.Reject;                                                                        // relayed above
        }

        static void GuestReceive(FeralStates m)
        {
            if (!Active) return;
            foreach (var s in m.States)
            {
                if (!FeralRules.Valid(s.ActorId)) continue;
                if (!Mod.Actors.Table.TryGet(s.ActorId, out var e) || e.Owner == Mod.LocalId) continue;
                Store(s, e.Owner);
            }
        }

        static bool Store(FeralState s, string owner)
        {
            bool known = Want.TryGetValue(s.ActorId, out var w);
            if (!SlimeBehaviourRules.Accept(known, known ? w.Owner : null, known ? w.Seq : (ushort)0, owner, s.Seq)) return false;
            if (!known) Want[s.ActorId] = w = new Wanted();
            w.Owner = owner; w.Seq = s.Seq; w.Feral = s.Feral; w.Rev = ++_rev;
            return true;
        }

        /// <summary>Late joiners learn every feral slime the host knows of (its own and the ones other owners reported).</summary>
        static void SendSnapshot(SnapshotContext ctx)
        {
            if (!Mod.IsHost || Mod.Actors == null) return;
            var m = new FeralStates();
            void Add(long id, ushort seq)
            {
                m.States.Add(new FeralState { ActorId = id, Seq = seq, Feral = true });
                if (m.States.Count >= FeralRules.MaxPerMessage) { ctx.Send(m); m = new FeralStates(); }
            }
            foreach (var kv in Want) if (kv.Value.Feral && Mod.Actors.Table.TryGet(kv.Key, out var e) && e.Owner != Mod.LocalId) Add(kv.Key, kv.Value.Seq);
            foreach (var kv in Owned) if (kv.Value.Feral && Mod.Actors.Table.TryGet(kv.Key, out var e) && e.Owner == Mod.LocalId) Add(kv.Key, kv.Value.Seq);
            if (m.States.Count > 0) ctx.Send(m);
        }

        static void Prune(double now)
        {
            Scratch.Clear();
            foreach (var kv in Insts) if (now - kv.Value.SeenAt > 10) Scratch.Add(kv.Key);
            foreach (var k in Scratch) Insts.Remove(k);
            if (Mod.Actors == null) return;
            IdScratch.Clear();
            foreach (var id in Owned.Keys) if (!Mod.Actors.Table.TryGet(id, out _)) IdScratch.Add(id);
            foreach (var id in Want.Keys) if (!Mod.Actors.Table.TryGet(id, out _)) IdScratch.Add(id);
            foreach (var id in IdScratch) { Owned.Remove(id); Want.Remove(id); }
        }
    }

    [HarmonyPatch(typeof(SlimeFeral), nameof(SlimeFeral.UpdateInstance))]
    static class SlimeFeralUpdateHook
    {
        static bool Prefix(SlimeFeral __instance)
        {
            try { return FeralSync.BeforeUpdate(__instance); }
            catch (Exception e) { HookGuard.Fail("SlimeFeral.UpdateInstance", e); return true; }
        }
    }

    [HarmonyPatch(typeof(SlimeFeral), nameof(SlimeFeral.MakeFeral))]
    static class SlimeFeralMakeFeralHook
    {
        static bool Prefix(SlimeFeral __instance)
        {
            try { return FeralSync.MayMakeFeral(__instance); }
            catch (Exception e) { HookGuard.Fail("SlimeFeral.MakeFeral", e); return true; }
        }
    }
}

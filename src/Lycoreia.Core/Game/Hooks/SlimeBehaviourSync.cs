// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppMonomiPark.SlimeRancher;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class SlimeBehaviourSync
    {
        sealed class PlexerState
        {
            public long Id; public bool Known, Replica; public double CheckedAt, SeenAt;
            public IntPtr LastBehaviour = Unknown; public int AppliedRev = -1;
        }
        sealed class OwnedState { public ushort Seq; public byte Index = SlimeBehaviourRules.None; public uint Hash; public bool Has; public double SentAt; }
        sealed class Wanted { public string Owner; public ushort Seq; public byte Index; public uint Hash; public int Rev; }
        readonly struct ClassInfo { public readonly uint Hash; public readonly bool Elsewhere; public ClassInfo(uint h, bool e) { Hash = h; Elsewhere = e; } }

        static readonly IntPtr Unknown = new IntPtr(-1);
        static readonly Dictionary<IntPtr, PlexerState> Plexers = new Dictionary<IntPtr, PlexerState>();
        static readonly Dictionary<long, OwnedState> Owned = new Dictionary<long, OwnedState>();
        static readonly Dictionary<long, Wanted> Want = new Dictionary<long, Wanted>();
        static readonly Dictionary<IntPtr, ClassInfo> Classes = new Dictionary<IntPtr, ClassInfo>();
        static readonly List<SlimeBehaviourState> Changes = new List<SlimeBehaviourState>();
        static readonly List<IntPtr> Scratch = new List<IntPtr>();
        static readonly List<long> IdScratch = new List<long>();
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static int _rev, _currOffset = -1;
        static IntPtr _fixedPlexer;          // the replica plexer whose own FixedUpdateInstance is running (its Action may end itself)
        static int _fixedFrame;              // frame it was set in: a marker a native error left behind expires with the frame
        static bool _driving, _installed;
        static double _nextRefresh, _nextPrune, _nextSummary;
        static int _sent, _received, _applied, _missing, _relayed;

        static bool Active => Mod.IsNetworkActive && Mod.Actors != null && Mod.Initialised;
        static double Now => Time.unscaledTimeAsDouble;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<SlimeBehaviourStates>(Side.Host, (c, m) => HostReceive(c, m));
            Mod.Node.On<SlimeBehaviourStates>(Side.Guest, (c, m) => GuestReceive(m));
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset()
        {
            Owned.Clear(); Want.Clear(); Changes.Clear();
            foreach (var st in Plexers.Values) { st.CheckedAt = 0; st.AppliedRev = -1; st.LastBehaviour = Unknown; }
        }

        // ---- plexer hooks

        /// <summary>Returns true when this plexer is a driven replica.</summary>
        internal static bool BeforeFixed(SubbehaviourPlexer p)
        {
            if (!Active) { if (Plexers.Count > 0) Plexers.Remove(p.Pointer); return false; }
            double now = Now;
            var st = StateOf(p, now);
            if (!st.Known || !st.Replica) return false;
            p._nextRethinkTime = Time.fixedTimeAsDouble + SlimeBehaviourRules.HoldRethinkSeconds;
            Drive(p, st);
            _fixedPlexer = p.Pointer; _fixedFrame = Time.frameCount;
            return true;
        }

        internal static void AfterFixed(SubbehaviourPlexer p, bool replica)
        {
            if (replica) { _fixedPlexer = IntPtr.Zero; return; }
            if (!Active || !Plexers.TryGetValue(p.Pointer, out var st) || !st.Known || st.Replica) return;
            Observe(p, st);
        }

        /// <summary>Rethinks and forced behaviours from outside the replica's own Action (player near, daze, collisions) wait for the owner.</summary>
        internal static bool AllowForce(SubbehaviourPlexer p, bool ownAction)
        {
            if (_driving || !Active || Lycoreia.Owned.Shared.Managers.NetworkSlimeBehaviorManager.ApplyingState) return true;
            if (!Plexers.TryGetValue(p.Pointer, out var st) || !st.Known || !st.Replica) return true;
            return ownAction && _fixedPlexer == p.Pointer;
        }

        /// <summary>True while a replica's own plexer step runs its Action (ReplicaSpawnGuard drops spawns made then).</summary>
        internal static bool InReplicaAction => ReplicaSpawnRules.ActionActive(_fixedPlexer != IntPtr.Zero, _fixedFrame, Time.frameCount);
        /// <summary>True while a received subbehaviour is being selected on a replica.</summary>
        internal static bool Driving => _driving;
        internal static string ReplicaSource()
        {
            if (_driving) return "drive";
            return _fixedPlexer != IntPtr.Zero && Plexers.TryGetValue(_fixedPlexer, out var st) ? "plexer-action:actor=" + st.Id : "plexer-action";
        }

        static PlexerState StateOf(SubbehaviourPlexer p, double now)
        {
            var ptr = p.Pointer;
            if (!Plexers.TryGetValue(ptr, out var st)) Plexers[ptr] = st = new PlexerState();
            st.SeenAt = now;
            if (now < st.CheckedAt) return st;
            st.CheckedAt = now + 0.5;
            var link = ActorLink.Of(p);
            long id = link ? link.Id : 0; bool replica = link && !link.LocallyOwned;
            if (id != st.Id) { st.Id = id; st.Known = false; st.LastBehaviour = Unknown; st.AppliedRev = -1; }
            if (st.Known && st.Replica && !replica)
            {
                p._nextRethinkTime = 0;                                                        // our seat simulates it now: think at once
                st.LastBehaviour = Unknown; if (Owned.TryGetValue(id, out var o)) o.Has = false;  // and publish whatever it picks
            }
            if (st.Known && !st.Replica && replica) st.AppliedRev = -1;
            st.Replica = replica; st.Known = id > 0;
            return st;
        }

        // ---- owner side

        static void Observe(SubbehaviourPlexer p, PlexerState st)
        {
            IntPtr cur = ReadCurrent(p);
            if (cur == st.LastBehaviour) return;
            st.LastBehaviour = cur;
            byte index = SlimeBehaviourRules.None; uint hash = 0;
            if (cur != IntPtr.Zero)
            {
                int i = IndexOf(p, cur);
                if (i >= 0 && i < SlimeBehaviourRules.None) { index = (byte)i; hash = Info(cur).Hash; }
            }
            if (!Owned.TryGetValue(st.Id, out var o)) Owned[st.Id] = o = new OwnedState();
            if (o.Has && o.Index == index && o.Hash == hash) return;
            o.Has = true; o.Index = index; o.Hash = hash; o.Seq++; o.SentAt = Now;
            Changes.Add(new SlimeBehaviourState { ActorId = st.Id, Seq = o.Seq, Index = index, TypeHash = hash });
        }

        // ---- replica side

        static void Drive(SubbehaviourPlexer p, PlexerState st)
        {
            if (!Want.TryGetValue(st.Id, out var w) || w.Rev == st.AppliedRev) return;
            if (p.IsCaptive()) return;                                                       // the game unset it; apply once it is free
            st.AppliedRev = w.Rev;
            Subbehaviour target = null;
            if (w.Index != SlimeBehaviourRules.None)
            {
                target = Resolve(p, w.Index, w.Hash);
                if (target == null) { _missing++; if (Rl.ShouldEmit("missing", out _)) Mod.Diagnostics?.Record("slime-behavior", "sync-missing", $"actor={st.Id}; index={w.Index}; hash={w.Hash:x8}"); }
                else if (Info(target.Pointer).Elsewhere) target = null;
            }
            IntPtr cur = ReadCurrent(p), want = target != null ? target.Pointer : IntPtr.Zero;
            if (cur == want) return;
            _driving = true;
            try
            {
                using (Applying.Enter())
                {
                    if (cur != IntPtr.Zero) p.UnsetBehavior();
                    if (target != null) p.SetBehavior(target);
                }
                _applied++;
            }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.drive", e); }
            finally { _driving = false; }
        }

        static Subbehaviour Resolve(SubbehaviourPlexer p, byte index, uint hash)
        {
            var arr = p._subbehaviors; if (arr == null) return null;
            if (index < arr.Length) { var sb = arr[index]; if (sb != null && Info(sb.Pointer).Hash == hash) return sb; }
            for (int i = 0; i < arr.Length; i++) { var sb = arr[i]; if (sb != null && Info(sb.Pointer).Hash == hash) return sb; }
            return null;
        }

        static int IndexOf(SubbehaviourPlexer p, IntPtr behaviour)
        {
            var arr = p._subbehaviors; if (arr == null) return -1;
            for (int i = 0; i < arr.Length; i++) { var sb = arr[i]; if (sb != null && sb.Pointer == behaviour) return i; }
            return -1;
        }

        static IntPtr ReadCurrent(SubbehaviourPlexer p)
        {
            if (_currOffset < 0)
            {
                _currOffset = 0;
                try
                {
                    var f = typeof(SubbehaviourPlexer).GetField("NativeFieldInfoPtr__currBehavior", BindingFlags.NonPublic | BindingFlags.Static);
                    if (f != null) _currOffset = (int)IL2CPP.il2cpp_field_get_offset((IntPtr)f.GetValue(null));
                }
                catch (Exception e) { HookGuard.Fail("slime-behaviour.offset", e); }
            }
            if (_currOffset > 0) return Marshal.ReadIntPtr(p.Pointer + _currOffset);
            var b = p._currBehavior; return b != null ? b.Pointer : IntPtr.Zero;
        }

        static ClassInfo Info(IntPtr obj)
        {
            var cls = IL2CPP.il2cpp_object_get_class(obj);
            if (Classes.TryGetValue(cls, out var info)) return info;
            string name = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(cls)) ?? "";
            string ns = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_namespace(cls)) ?? "";
            info = new ClassInfo(SlimeBehaviourRules.Hash(ns.Length > 0 ? ns + "." + name : name), SlimeBehaviourRules.SyncedElsewhere(name));
            Classes[cls] = info; return info;
        }

        // ---- network

        static Verdict HostReceive(Ctx c, SlimeBehaviourStates m)
        {
            if (!Active) return Verdict.Reject;
            var relay = new SlimeBehaviourStates();
            foreach (var s in m.States)
            {
                if (!SlimeBehaviourRules.Valid(s.ActorId, s.Index, s.TypeHash)) continue;
                if (!Mod.Actors.Table.TryGet(s.ActorId, out var e) || e.Owner != c.SenderId) continue;   // only the owner speaks for a slime
                if (Store(s, e.Owner)) relay.States.Add(s);
            }
            if (relay.States.Count > 0) { Mod.Node.SendToAllExcept(relay, c.Sender); _relayed += relay.States.Count; }
            return Verdict.Reject;                                                                        // relayed above
        }

        static void GuestReceive(SlimeBehaviourStates m)
        {
            if (!Active) return;
            foreach (var s in m.States)
            {
                if (!SlimeBehaviourRules.Valid(s.ActorId, s.Index, s.TypeHash)) continue;
                if (!Mod.Actors.Table.TryGet(s.ActorId, out var e) || e.Owner == Mod.LocalId) continue;
                Store(s, e.Owner);
            }
        }

        static bool Store(SlimeBehaviourState s, string owner)
        {
            _received++;
            bool known = Want.TryGetValue(s.ActorId, out var w);
            if (!SlimeBehaviourRules.Accept(known, known ? w.Owner : null, known ? w.Seq : (ushort)0, owner, s.Seq)) return false;
            if (!known) Want[s.ActorId] = w = new Wanted();
            w.Owner = owner; w.Seq = s.Seq; w.Index = s.Index; w.Hash = s.TypeHash; w.Rev = ++_rev;
            return true;
        }

        static void Send(SlimeBehaviourStates m, Delivery mode)
        {
            if (Mod.IsHost) Mod.Node.SendToAll(m, mode); else Mod.Node.SendToHost(m, mode);
            _sent += m.States.Count;
        }

        static void SendAll(List<SlimeBehaviourState> list, Delivery mode)
        {
            for (int i = 0; i < list.Count; i += SlimeBehaviourRules.MaxPerMessage)
            {
                var m = new SlimeBehaviourStates();
                for (int j = i; j < Math.Min(list.Count, i + SlimeBehaviourRules.MaxPerMessage); j++) m.States.Add(list[j]);
                Send(m, mode);
            }
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "slime-behaviour-sync";
            static readonly List<SlimeBehaviourState> Refresh = new List<SlimeBehaviourState>();
            void IFramePump.Pump()
            {
                if (!Active) return;
                double now = Now;
                if (Changes.Count > 0) { SendAll(Changes, Delivery.Reliable); Changes.Clear(); }
                if (now >= _nextRefresh)
                {
                    _nextRefresh = now + 0.25; Refresh.Clear();
                    foreach (var kv in Owned)
                    {
                        var o = kv.Value;
                        if (!o.Has || now - o.SentAt < SlimeBehaviourRules.RefreshSeconds) continue;
                        if (Mod.Actors.Table.OwnerOf(kv.Key) != Mod.LocalId) continue;
                        o.SentAt = now; Refresh.Add(new SlimeBehaviourState { ActorId = kv.Key, Seq = o.Seq, Index = o.Index, TypeHash = o.Hash });
                        if (Refresh.Count >= SlimeBehaviourRules.MaxPerMessage) break;
                    }
                    if (Refresh.Count > 0) SendAll(Refresh, Delivery.Unreliable);
                }
                if (now >= _nextPrune) { _nextPrune = now + 10; Prune(now); }
                if (now >= _nextSummary)
                {
                    _nextSummary = now + 30;
                    if (_sent + _received + _applied + _missing > 0)
                        Mod.Diagnostics?.Record("slime-behavior", "sync", $"sent={_sent}; received={_received}; applied={_applied}; missing={_missing}; relayed={_relayed}; plexers={Plexers.Count}; owned={Owned.Count}; wanted={Want.Count}");
                    _sent = _received = _applied = _missing = _relayed = 0;
                }
            }
        }

        static void Prune(double now)
        {
            Scratch.Clear();
            foreach (var kv in Plexers) if (now - kv.Value.SeenAt > 10) Scratch.Add(kv.Key);
            foreach (var k in Scratch) Plexers.Remove(k);
            IdScratch.Clear();
            foreach (var id in Owned.Keys) if (!Mod.Actors.Table.TryGet(id, out _)) IdScratch.Add(id);
            foreach (var id in Want.Keys) if (!Mod.Actors.Table.TryGet(id, out _)) IdScratch.Add(id);
            foreach (var id in IdScratch) { Owned.Remove(id); Want.Remove(id); }
        }
    }

    [HarmonyPatch(typeof(SubbehaviourPlexer), nameof(SubbehaviourPlexer.FixedUpdateInstance))]
    static class SlimeBehaviourPlexerHook
    {
        static void Prefix(SubbehaviourPlexer __instance, out bool __state)
        {
            __state = false;
            try { __state = SlimeBehaviourSync.BeforeFixed(__instance); }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.before", e); }
        }
        static void Postfix(SubbehaviourPlexer __instance, bool __state)
        {
            try { SlimeBehaviourSync.AfterFixed(__instance, __state); }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.after", e); }
        }
        static void Finalizer(SubbehaviourPlexer __instance, bool __state, Exception __exception)
        {
            if (__exception == null || !__state) return;                                   // the postfix did not run: end the replica step here
            try { SlimeBehaviourSync.AfterFixed(__instance, true); }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.finalizer", e); }
        }
    }

    [HarmonyPatch(typeof(SubbehaviourPlexer), nameof(SubbehaviourPlexer.ForceRethink))]
    static class SlimeBehaviourForceRethinkHook
    {
        static bool Prefix(SubbehaviourPlexer __instance)
        {
            try { return SlimeBehaviourSync.AllowForce(__instance, true); }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.rethink", e); return true; }
        }
    }

    [HarmonyPatch(typeof(SubbehaviourPlexer), nameof(SubbehaviourPlexer.ForceBehavior))]
    static class SlimeBehaviourForceBehaviorHook
    {
        static bool Prefix(SubbehaviourPlexer __instance)
        {
            try { return SlimeBehaviourSync.AllowForce(__instance, false); }
            catch (Exception e) { HookGuard.Fail("slime-behaviour.force", e); return true; }
        }
    }
}

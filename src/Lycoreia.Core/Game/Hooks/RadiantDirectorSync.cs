// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Persist;
using Il2CppMonomiPark.SlimeRancher.Slime;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class RadiantDirectorSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static RadiantModelState _pending; static int _lastHash; static bool _haveHash, _installed; static double _nextCheck;
        public const double CheckEvery = 0.5;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;
        static RadiantSlimeDirector Dir { get { try { var sc = SceneContext.Instance; return sc != null ? sc.RadiantSlimeDirector : null; } catch { return null; } } }
        static RadiantSlimesModel Model { get { try { return Dir?.RadiantSlimesModel; } catch { return null; } } }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<RadiantEvent>(Side.Host, (c, m) => { HostReceive(m, c.SenderId); return Verdict.Accept; });
            Mod.Node.On<RadiantModelState>(Side.Guest, (c, m) => { _pending = RadiantStateRules.Copy(m); TryApply(); });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
            s.ClientAdded += _ => _haveHash = false;
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Sanctuary, ctx =>
            {
                var m = Capture(); if (m == null) return;
                ctx.Send(m); Mod.Diagnostics?.Record("world", "radiant-model-snapshot", $"collected={m.Collected.Count}; lost={m.Lost.Count}; bags={m.Bags.Count}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static void Reset() { _pending = null; _haveHash = false; _nextCheck = 0; }

        // ------------------------------------------------------------------ model <-> message
        static RadiantModelState Capture()
        {
            var model = Model; if (model == null) return null;
            var m = new RadiantModelState { LastCollected = model.LastTimeRadiantCollected, LastLostRespawned = model.LastTimeLostRadiantRespawned, SanctuaryBoost = model.ApplySanctuaryUnlockedRadiantBoost };
            if (model.RadiantsCollected != null)
                foreach (var kv in model.RadiantsCollected) { int id = ActorTypes.IdOf(kv.Key); if (id != 0) m.Collected.Add(new RadiantCountEntry { Type = id, Count = kv.Value }); }
            if (model.LostRadiantIdQueue != null && model.LostRadiantTimeQueue != null)
            {
                var times = new List<double>(); foreach (var t in model.LostRadiantTimeQueue) times.Add(t);
                int i = 0;
                foreach (var def in model.LostRadiantIdQueue)
                {
                    double time = i < times.Count ? times[i] : 0; i++;
                    int id = ActorTypes.IdOf(def); if (id != 0) m.Lost.Add(new RadiantLostEntry { Type = id, Time = time });
                }
            }
            if (model.RadiantShuffleBags != null)
                foreach (var kv in model.RadiantShuffleBags)
                {
                    int id = ActorTypes.IdOf(kv.Key); var bag = kv.Value; if (id == 0 || bag == null) continue;
                    m.Bags.Add(new RadiantBagEntry { Type = id, Current = bag.CurrentIndex, SpawnIndex = bag.RadiantSpawnIndex, Size = bag.Size });
                }
            m.Collected.Sort((a, b) => a.Type.CompareTo(b.Type)); m.Bags.Sort((a, b) => a.Type.CompareTo(b.Type));
            return m;
        }

        static void TryApply()
        {
            var m = _pending; var model = Model; if (m == null || model == null) return;
            try
            {
                using (Applying.Enter()) Apply(model, m);
                _pending = null;
                Mod.Diagnostics?.Record("world", "radiant-model-applied", $"collected={m.Collected.Count}; lost={m.Lost.Count}; bags={m.Bags.Count}");
            }
            catch (Exception e) { Rl.Warn("apply", "radiant model apply failed: " + e.Message); _pending = null; }
        }

        static void Apply(RadiantSlimesModel model, RadiantModelState m)
        {
            model.LastTimeRadiantCollected = m.LastCollected; model.LastTimeLostRadiantRespawned = m.LastLostRespawned; model.ApplySanctuaryUnlockedRadiantBoost = m.SanctuaryBoost;
            model.RadiantsCollected.Clear();
            foreach (var e in m.Collected) if (ActorTypes.TryGetType(e.Type, out var t) && t != null) model.RadiantsCollected[t] = e.Count;
            model.LostRadiantIdQueue.Clear(); model.LostRadiantTimeQueue.Clear();
            foreach (var e in m.Lost)
                if (ActorTypes.TryGetType(e.Type, out var t) && t != null) { model.LostRadiantIdQueue.Enqueue(t); model.LostRadiantTimeQueue.Enqueue(e.Time); }
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in m.Bags)
            {
                if (!ShuffleBagRules.Valid(e.Current, e.SpawnIndex, e.Size) || !ActorTypes.TryGetType(e.Type, out var t) || t == null) continue;
                keep.Add(t.ReferenceId); SetBag(model, t, e.Current, e.SpawnIndex, e.Size);
            }
            var stale = new List<IdentifiableType>();
            foreach (var kv in model.RadiantShuffleBags) if (kv.Key != null && !keep.Contains(kv.Key.ReferenceId)) stale.Add(kv.Key);
            foreach (var k in stale) model.RadiantShuffleBags.Remove(k);
        }

        static void SetBag(RadiantSlimesModel model, IdentifiableType type, int current, int spawnIndex, int size)
        {
            if (!model.RadiantShuffleBags.TryGetValue(type, out var bag) || bag == null) { bag = new RadiantShuffleBag(size); model.RadiantShuffleBags[type] = bag; }
            bag.Size = size; bag.CurrentIndex = current; bag.RadiantSpawnIndex = spawnIndex;
        }

        // ------------------------------------------------------------------ host: what a guest's director did
        static void HostReceive(RadiantEvent m, string sender)
        {
            var dir = Dir; var model = Model;
            if (dir == null || model == null) { Rl.Warn("host-no-director", "radiant event from a guest but this scene has no radiant director"); return; }
            try
            {
                IdentifiableType type = null;
                if (m.Kind != RadiantEventKind.Dequeued && (!ActorTypes.TryGetType(m.Type, out type) || type == null)) { Rl.Warn("type:" + m.Type, $"radiant event for unknown type {m.Type}"); return; }
                switch (m.Kind)
                {
                    case RadiantEventKind.Collected: dir.RegisterNewRadiantAsCollected(type, m.Time); break;
                    case RadiantEventKind.Lost: if (m.Count > 0 && m.Count < 1000) dir.MarkRadiantAsLost(type, m.Time, m.IsLargo, m.Count); break;
                    case RadiantEventKind.Dequeued: { dir.DequeueEarliestLostRadiant(out var gone); break; }
                    case RadiantEventKind.Bag:
                        if (ShuffleBagRules.Valid(m.Current, m.SpawnIndex, m.Size)) SetBag(model, type, m.Current, m.SpawnIndex, m.Size);
                        break;
                }
                _haveHash = false;                                                             // publish at the next check
                Mod.Diagnostics?.Record("world", "radiant-event-applied", $"kind={m.Kind}; type={m.Type}; from={sender}");
            }
            catch (Exception e) { Rl.Warn("host-apply", "radiant event apply failed: " + e.Message); }
        }

        // ------------------------------------------------------------------ guest: forward
        static bool Forwarding => Net && Mod.IsGuest && !Applying.Active;

        static void Forward(RadiantEvent m)
        {
            try { Mod.Node.SendToHost(m); Mod.Diagnostics?.Record("world", "radiant-event-sent", $"kind={m.Kind}; type={m.Type}"); }
            catch (Exception e) { Rl.Warn("send", "radiant event send failed: " + e.Message); }
        }

        // ------------------------------------------------------------------ pump
        public sealed class SyncPump : IFramePump
        {
            public string Name => "radiant-sync";
            public void Pump()
            {
                if (!Net) return;
                double now = Time.unscaledTimeAsDouble;
                if (Mod.IsGuest) { if (_pending != null) TryApply(); return; }
                if (now < _nextCheck) return; _nextCheck = now + CheckEvery;
                var m = Capture(); if (m == null) return;
                int h = RadiantStateRules.Hash(m);
                if (_haveHash && h == _lastHash) return;
                _haveHash = true; _lastHash = h;
                Mod.Node.SendToAll(m);
            }
        }

        // ------------------------------------------------------------------ hooks
        [HarmonyPatch(typeof(RadiantSlimeDirector), nameof(RadiantSlimeDirector.CollectAndRegister))]
        static class CollectHook
        {
            static void Prefix(RadiantSlimeDirector __instance, Identifiable actor, out (double time, int type) __state)
            {
                __state = (0, 0);
                try
                {
                    if (!Forwarding) return;
                    var model = __instance.RadiantSlimesModel; var rad = actor != null ? actor.GetComponent<SlimeRadiant>() : null;
                    var def = rad != null && rad._slimeModel != null ? rad._slimeModel.RadiantBaseType : null;
                    if (model != null) __state = (model.LastTimeRadiantCollected, ActorTypes.IdOf(def));
                }
                catch (Exception e) { HookGuard.Fail("RadiantSlimeDirector.CollectAndRegister", e); }
            }

            static void Postfix(RadiantSlimeDirector __instance, (double time, int type) __state)
            {
                try
                {
                    if (__state.type == 0 || !Forwarding) return;
                    double now = __instance.RadiantSlimesModel.LastTimeRadiantCollected;
                    if (now == __state.time) return;                                           // native refused (already collected)
                    Forward(new RadiantEvent { Kind = RadiantEventKind.Collected, Type = __state.type, Time = now });
                }
                catch (Exception e) { HookGuard.Fail("RadiantSlimeDirector.CollectAndRegister.post", e); }
            }
        }

        [HarmonyPatch(typeof(RadiantSlimeDirector), nameof(RadiantSlimeDirector.MarkRadiantAsLost))]
        static class LostHook
        {
            static void Postfix(IdentifiableType id, double lostTime, bool isLargo, int count)
            {
                try { if (Forwarding) { int t = ActorTypes.IdOf(id); if (t != 0) Forward(new RadiantEvent { Kind = RadiantEventKind.Lost, Type = t, Time = lostTime, IsLargo = isLargo, Count = count }); } }
                catch (Exception e) { HookGuard.Fail("RadiantSlimeDirector.MarkRadiantAsLost", e); }
            }
        }

        [HarmonyPatch(typeof(RadiantSlimeDirector), nameof(RadiantSlimeDirector.DequeueEarliestLostRadiant))]
        static class DequeueHook
        {
            static void Postfix(bool __result)
            {
                try { if (__result && Forwarding) Forward(new RadiantEvent { Kind = RadiantEventKind.Dequeued }); }   // the host pops its own queue
                catch (Exception e) { HookGuard.Fail("RadiantSlimeDirector.DequeueEarliestLostRadiant", e); }
            }
        }

        [HarmonyPatch(typeof(RadiantSlimeDirector), nameof(RadiantSlimeDirector.DrawFromRadiantShuffleBag))]
        static class DrawHook
        {
            static void Postfix(RadiantSlimeDirector __instance, IdentifiableType id)
            {
                try
                {
                    if (!Forwarding || id == null) return;
                    var bags = __instance.RadiantSlimesModel?.RadiantShuffleBags;
                    if (bags == null || !bags.TryGetValue(id, out var bag) || bag == null) return;
                    int t = ActorTypes.IdOf(id); if (t == 0) return;
                    Forward(new RadiantEvent { Kind = RadiantEventKind.Bag, Type = t, Current = bag.CurrentIndex, SpawnIndex = bag.RadiantSpawnIndex, Size = bag.Size });
                }
                catch (Exception e) { HookGuard.Fail("RadiantSlimeDirector.DrawFromRadiantShuffleBag", e); }
            }
        }
    }
}

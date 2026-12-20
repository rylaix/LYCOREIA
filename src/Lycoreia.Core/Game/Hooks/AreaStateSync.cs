// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.World;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class AreaStateSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static readonly AreaMembership Members = new AreaMembership();
        static readonly Dictionary<string, AreaDefinition> Areas = new Dictionary<string, AreaDefinition>(StringComparer.Ordinal);
        static readonly List<(string area, bool inside, double until)> Pending = new List<(string, bool, double)>();
        static AreaDirector _dir; static int _nativeDepth; static bool _installed, _reportAfterJoin, _seeded; static double _nextTry;
        const double PendingSeconds = 20;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;
        static string Key(AreaDefinition a) { try { return a != null ? a.ReferenceId : null; } catch { return null; } }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<AreaPresence>(Side.Host, (c, m) => { HostPresence(c.SenderId, m.Area, m.Inside); return Verdict.Accept; });
            Mod.Node.On<AreaStates>(Side.Guest, (c, m) => { foreach (var e in m.Areas) Pending.Add((e.Id, e.Flag, Time.unscaledTimeAsDouble + PendingSeconds)); _nextTry = 0; });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientDisconnected += _ => Reset();
            s.ClientJoined += () => { Reset(); _reportAfterJoin = true; };
            s.ClientRemoved += p => { if (Mod.IsHost && p?.PlayerId != null) foreach (var a in Members.Drop(p.PlayerId)) Publish(a, false); };
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Sanctuary, ctx =>
            {
                Seed();
                var m = new AreaStates { Full = true };
                foreach (var a in Members.Active()) m.Areas.Add(new IdFlag { Id = a, Flag = true });
                if (m.Areas.Count == 0) return;
                ctx.Send(m); Mod.Diagnostics?.Record("world", "area-snapshot", $"areas={m.Areas.Count}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static double _nextDirScan, _nextAreaScan;
        static void Reset() { Members.Clear(); Pending.Clear(); _seeded = false; _reportAfterJoin = false; _nativeDepth = 0; }

        static AreaDirector Director()
        {
            if (_dir != null) return _dir;
            double now = Time.unscaledTimeAsDouble; if (now < _nextDirScan) return null; _nextDirScan = now + 2;
            try { foreach (var d in Resources.FindObjectsOfTypeAll<AreaDirector>()) if (d != null) return _dir = d; } catch { }
            return null;
        }

        static AreaDefinition Lookup(string key)
        {
            if (key == null) return null;
            if (Areas.TryGetValue(key, out var a) && a != null) return a;
            double now = Time.unscaledTimeAsDouble; if (Areas.Count > 0 && now < _nextAreaScan) return null; _nextAreaScan = now + 5;   // definitions load once; a miss after that is a bad key
            try { foreach (var d in Resources.FindObjectsOfTypeAll<AreaDefinition>()) { var k = Key(d); if (k != null) Areas[k] = d; } } catch { }
            return Areas.TryGetValue(key, out a) ? a : null;
        }

        /// <summary>The host's player may already stand in an area when the session starts: that is presence too.</summary>
        static void Seed()
        {
            if (_seeded || !Net || !Mod.IsHost) return;
            var dir = Director(); if (dir == null || dir._areaState == null) return;
            _seeded = true;
            foreach (var kv in dir._areaState) { var k = Key(kv.Key); if (k != null && kv.Value) Members.Set(Mod.LocalId, k, true); }
        }

        static bool ApplyNative(string key, bool occupied)
        {
            var dir = Director(); var area = Lookup(key); if (dir == null || area == null) return false;
            _nativeDepth++;
            try { dir.SetAreaState(area, occupied); }
            finally { _nativeDepth--; }
            Mod.Diagnostics?.Record("world", "area-state-applied", $"area={area.name}; occupied={occupied}");
            return true;
        }

        // ------------------------------------------------------------------ host
        static void HostPresence(string player, string key, bool inside)
        {
            if (player == null || key == null) return;
            if (player != Mod.LocalId && !Areas.ContainsKey(key) && Lookup(key) == null) { Rl.Warn("area-unknown", "unknown area from " + player + ": " + key); return; }
            if (Members.Set(player, key, inside)) Publish(key, inside);
        }

        static void Publish(string key, bool occupied)
        {
            if (!ApplyNative(key, occupied)) Rl.Warn("area:" + key, "area " + key + " is not loaded on the host");
            var m = new AreaStates(); m.Areas.Add(new IdFlag { Id = key, Flag = occupied });
            Mod.Node.SendToAll(m);
        }

        // ------------------------------------------------------------------ pump
        public sealed class SyncPump : IFramePump
        {
            public string Name => "area-state-sync";
            public void Pump()
            {
                if (!Net) return;
                double now = Time.unscaledTimeAsDouble;
                if (Mod.IsHost) { Seed(); return; }
                if (_reportAfterJoin) ReportPresence();
                if (Pending.Count == 0 || now < _nextTry) return; _nextTry = now + 0.5;
                for (int i = 0; i < Pending.Count; i++)
                {
                    var (area, inside, until) = Pending[i];
                    if (now > until) { Pending.RemoveAt(i--); continue; }
                    try { if (ApplyNative(area, inside)) Pending.RemoveAt(i--); }
                    catch (Exception e) { Rl.Warn("apply", "area state apply failed: " + e.Message); Pending.RemoveAt(i--); }
                }
            }

            static void ReportPresence()
            {
                var dir = Director(); if (dir == null || dir._areaState == null) return;
                _reportAfterJoin = false;
                foreach (var kv in dir._areaState)
                {
                    var k = Key(kv.Key); if (k == null || !kv.Value) continue;
                    Mod.Node.SendToHost(new AreaPresence { Area = k, Inside = true });
                }
            }
        }

        // ------------------------------------------------------------------ hook
        [HarmonyPatch(typeof(AreaDirector), nameof(AreaDirector.SetAreaState))]
        static class SetAreaStateHook
        {
            static bool Prefix(AreaDirector __instance, AreaDefinition area, bool inArea)
            {
                try
                {
                    if (!Net || _nativeDepth > 0 || Applying.Active) return true;
                    string key = Key(area); if (key == null) return true;
                    _dir = __instance; Areas[key] = area;
                    if (Mod.IsHost) { Seed(); HostPresence(Mod.LocalId, key, inArea); }
                    else Mod.Node.SendToHost(new AreaPresence { Area = key, Inside = inArea });
                    return false;                                                                  // the shared state comes back from the host
                }
                catch (Exception e) { HookGuard.Fail("AreaDirector.SetAreaState", e); return true; }
            }
        }
    }
}

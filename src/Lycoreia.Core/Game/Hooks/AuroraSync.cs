// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Aurora;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class AuroraSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static List<AuroraWindow> _wanted; static int _sentHash; static bool _haveSent, _dirty, _installed; static double _nextCheck;
        public const double CheckEvery = 2.0;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;
        static AuroraDirector Director() => SceneObjectCache.One<AuroraDirector>();          // 2026-12-18: a FindObjectOfType per check cost ~25 ms every 2 s

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<AuroraWindows>(Side.Guest, (c, m) => { _wanted = new List<AuroraWindow>(m.Windows); _dirty = true; _nextCheck = 0; });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
            s.ClientAdded += _ => _haveSent = false;
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Weather, ctx =>
            {
                var dir = Director(); if (dir == null) return;
                var m = new AuroraWindows { Windows = Capture(dir) }; if (m.Windows.Count == 0) return;
                ctx.Send(m); Mod.Diagnostics?.Record("world", "aurora-snapshot", $"windows={m.Windows.Count}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static void Reset() { _wanted = null; _haveSent = false; _dirty = false; _nextCheck = 0; }

        static List<AuroraWindow> Capture(AuroraDirector dir)
        {
            var list = new List<AuroraWindow>();
            if (dir.Groups == null) return list;
            int g = 0;
            foreach (var group in dir.Groups)
            {
                if (group != null && group.AuroraObjects != null)
                {
                    int i = 0;
                    foreach (var o in group.AuroraObjects)
                    {
                        if (o != null && o._isSetup) list.Add(new AuroraWindow { Group = g, Index = i, Start = o._triggerStartHour, End = o._triggerEndHour, State = (byte)o._triggerState });
                        i++;
                    }
                }
                g++;
            }
            return list;
        }

        static int Hash(List<AuroraWindow> l)
        {
            unchecked { int h = 17; foreach (var w in l) { h = h * 31 + w.Group; h = h * 31 + w.Index; h = h * 31 + w.Start.GetHashCode(); h = h * 31 + w.End.GetHashCode(); h = h * 31 + w.State; } return h; }
        }

        /// <summary>True when every announced window now sits in this seat's objects (objects not set up yet keep the work pending).</summary>
        static bool ApplyAll(AuroraDirector dir)
        {
            if (dir.Groups == null || _wanted == null) return false;
            bool complete = true; int changed = 0;
            foreach (var w in _wanted)
            {
                if (!AuroraWindowRules.Valid(w.Start, w.End, w.State) || w.Group < 0 || w.Group >= dir.Groups.Count) continue;
                var group = dir.Groups[w.Group]; if (group == null || group.AuroraObjects == null || w.Index < 0 || w.Index >= group.AuroraObjects.Count) continue;
                var o = group.AuroraObjects[w.Index]; if (o == null) continue;
                if (!o._isSetup) { complete = false; continue; }
                if (o._triggerStartHour == w.Start && o._triggerEndHour == w.End && (byte)o._triggerState == w.State) continue;
                o._triggerStartHour = w.Start; o._triggerEndHour = w.End; o._triggerState = (AuroraObject.AuroraState)w.State;
                o.ResetState(o._triggerState); changed++;
            }
            if (changed > 0) Mod.Diagnostics?.Record("world", "aurora-applied", $"changed={changed}; windows={_wanted.Count}");
            return complete;
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "aurora-sync";
            public void Pump()
            {
                if (!Net) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextCheck) return; _nextCheck = now + CheckEvery;
                var dir = Director(); if (dir == null) return;
                try
                {
                    if (Mod.IsHost)
                    {
                        var w = Capture(dir); if (w.Count == 0) return;
                        int h = Hash(w); if (_haveSent && h == _sentHash) return;
                        _haveSent = true; _sentHash = h;
                        Mod.Node.SendToAll(new AuroraWindows { Windows = w });
                        Mod.Diagnostics?.Record("world", "aurora-announced", $"windows={w.Count}");
                        return;
                    }
                    if (_wanted != null && _dirty) _dirty = !ApplyAll(dir);
                }
                catch (Exception e) { Rl.Warn("pump", "aurora sync failed: " + e.Message); }
            }
        }

        /// <summary>An object that is set up after the host's windows arrived (scene load) takes them at the next check.</summary>
        [HarmonyPatch(typeof(AuroraObject), nameof(AuroraObject.Setup))]
        static class SetupHook
        {
            static void Postfix()
            {
                try { if (Net && Mod.IsGuest && _wanted != null) { _dirty = true; _nextCheck = 0; } }
                catch (Exception e) { HookGuard.Fail("AuroraObject.Setup", e); }
            }
        }
    }
}

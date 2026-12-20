// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class PhaseSiteSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static HashSet<string> _wanted; static string _sentSignature; static double _nextCheck; static int _updateDepth; static bool _installed;
        public const double CheckEvery = 1.0;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;
        static PhaseSiteDirector Director() => SceneObjectCache.One<PhaseSiteDirector>();    // 2026-12-18: a FindObjectOfType per check cost ~25 ms every second

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<PhaseSiteMove>(Side.Guest, (c, m) => OnMove(m.Source, m.Target));
            Mod.Node.On<PhaseSiteState>(Side.Guest, (c, m) => { _wanted = new HashSet<string>(m.Occupied, StringComparer.Ordinal); _nextCheck = 0; });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
            s.ClientAdded += _ => _sentSignature = null;
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Components, ctx =>
            {
                var dir = Director(); if (dir == null) return;
                var m = new PhaseSiteState { Occupied = OccupiedIds(dir) };
                ctx.Send(m); Mod.Diagnostics?.Record("world", "phase-sites-snapshot", $"occupied={m.Occupied.Count}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static void Reset() { _wanted = null; _sentSignature = null; _nextCheck = 0; _updateDepth = 0; }

        static List<string> OccupiedIds(PhaseSiteDirector dir)
        {
            var ids = new List<string>();
            if (dir.OccupiedPhaseSites != null) foreach (var s in dir.OccupiedPhaseSites) if (s != null && !string.IsNullOrEmpty(s.Id)) ids.Add(s.Id);
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        static PhaseSite Find(PhaseSiteDirector dir, string id)
        {
            if (dir.OccupiedPhaseSites != null) foreach (var s in dir.OccupiedPhaseSites) if (s != null && s.Id == id) return s;
            if (dir.AvailablePhaseSites != null) foreach (var s in dir.AvailablePhaseSites) if (s != null && s.Id == id) return s;
            return null;
        }

        // ------------------------------------------------------------------ guest
        static void OnMove(string source, string target)
        {
            if (_wanted != null) { _wanted.Remove(source ?? ""); if (!string.IsNullOrEmpty(target)) _wanted.Add(target); }
            else _wanted = null;
            Reconcile(Director(), source, target);
        }

        /// <summary>Runs the announced move when this seat still has the object on the source site; otherwise the periodic reconcile fixes it.</summary>
        static void Reconcile(PhaseSiteDirector dir, string source, string target)
        {
            if (dir == null) return;
            try
            {
                var src = Find(dir, source); var tgt = Find(dir, target);
                if (src == null || tgt == null || src.PhaseableObject == null || tgt.PhaseableObject != null) return;
                using (Applying.Enter()) dir.Phase(src, tgt);
                Mod.Diagnostics?.Record("world", "phase-move-applied", $"from={source}; to={target}");
            }
            catch (Exception e) { Rl.Warn("move", "phase move failed: " + e.Message); }
        }

        static void FixDifferences(PhaseSiteDirector dir)
        {
            var plan = PhaseSiteRules.Plan(OccupiedIds(dir), _wanted);
            if (plan.Empty) return;
            using (Applying.Enter())
            {
                foreach (var (from, to) in plan.Moves)
                {
                    var src = Find(dir, from); var tgt = Find(dir, to);
                    if (src != null && tgt != null && src.PhaseableObject != null && tgt.PhaseableObject == null) dir.Phase(src, tgt);
                }
                foreach (var id in plan.Clears)
                {
                    var site = Find(dir, id); var obj = site != null ? site.PhaseableObject : null; if (site == null) continue;
                    dir.ClearSite(site); if (obj != null) UnityEngine.Object.Destroy(obj.gameObject);
                }
                foreach (var id in plan.Places) if (Find(dir, id) != null) dir.PlacePhaseObject(id);
            }
            Mod.Diagnostics?.Record("world", "phase-sites-reconciled", $"moves={plan.Moves.Count}; clears={plan.Clears.Count}; places={plan.Places.Count}");
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "phase-site-sync";
            public void Pump()
            {
                if (!Net) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextCheck) return; _nextCheck = now + CheckEvery;
                var dir = Director(); if (dir == null) return;
                try
                {
                    if (Mod.IsGuest) { if (_wanted != null && ActorRuntime.HostSharesScene()) FixDifferences(dir); return; }
                    var ids = OccupiedIds(dir); string sig = string.Join("|", ids);
                    if (sig == _sentSignature) return;
                    _sentSignature = sig;
                    Mod.Node.SendToAll(new PhaseSiteState { Occupied = ids });
                }
                catch (Exception e) { Rl.Warn("pump", "phase site pump failed: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ hooks
        [HarmonyPatch(typeof(PhaseSiteDirector), nameof(PhaseSiteDirector.Update))]
        static class UpdateHook
        {
            static bool Prefix()
            {
                try { if (!Net) return true; if (Mod.IsGuest) return !ActorRuntime.HostSharesScene(); _updateDepth++; return true; }   // host elsewhere: this seat moves its own
                catch (Exception e) { HookGuard.Fail("PhaseSiteDirector.Update", e); return true; }
            }
            static Exception Finalizer(Exception __exception) { if (_updateDepth > 0) _updateDepth--; return __exception; }
        }

        /// <summary>The host's own move inside Update: remember where the object came from, announce once it is placed.</summary>
        [HarmonyPatch(typeof(PhaseSiteDirector), nameof(PhaseSiteDirector.PlacePhaseObject), new[] { typeof(PhaseSite), typeof(PhaseableObject) })]
        static class PlaceHook
        {
            static void Prefix(PhaseSiteDirector __instance, PhaseableObject phasingObject, out string __state)
            {
                __state = null;
                try
                {
                    if (_updateDepth == 0 || !Net || !Mod.IsHost || phasingObject == null || __instance.OccupiedPhaseSites == null) return;
                    foreach (var s in __instance.OccupiedPhaseSites)
                        if (s != null && s.PhaseableObject != null && s.PhaseableObject.Pointer == phasingObject.Pointer) { __state = s.Id; return; }
                }
                catch (Exception e) { HookGuard.Fail("PhaseSiteDirector.PlacePhaseObject", e); }
            }

            static void Postfix(PhaseSite site, string __state)
            {
                try
                {
                    if (__state == null || site == null || !Net || !Mod.IsHost) return;
                    Mod.Node.SendToAll(new PhaseSiteMove { Source = __state, Target = site.Id });
                    _sentSignature = null;                                                       // the next check republishes the set
                    Mod.Diagnostics?.Record("world", "phase-move-announced", $"from={__state}; to={site.Id}");
                }
                catch (Exception e) { HookGuard.Fail("PhaseSiteDirector.PlacePhaseObject.post", e); }
            }
        }
    }
}

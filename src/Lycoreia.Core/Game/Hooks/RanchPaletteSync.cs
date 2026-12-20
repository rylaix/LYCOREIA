// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Ranch;
using Lycoreia.Domain;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class RanchPaletteSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static readonly List<RanchPaletteChoice> _incoming = new List<RanchPaletteChoice>();
        static int _applying; static bool _installed; static double _nextRetry;

        static bool Active => Mod.IsNetworkActive && Mod.Initialised;
        static PaletteDirector Director { get { try { return SceneContext.Instance != null ? SceneContext.Instance.PaletteDirector : null; } catch { return null; } } }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<RanchPaletteChange>(Side.Host, (c, m) => { if (!HostAuthority.Require(c) || !RanchPaletteRules.Valid(m.Choice.TargetRef, m.Choice.PaletteRef)) return Verdict.Reject; Queue(m.Choice); return Verdict.Relay; });
            Mod.Node.On<RanchPaletteChange>(Side.Guest, (c, m) => { if (RanchPaletteRules.Valid(m.Choice.TargetRef, m.Choice.PaletteRef)) Queue(m.Choice); });
            Mod.Node.On<InitialRanchPalettes>(Side.Guest, (c, m) => { foreach (var ch in m.Items) if (RanchPaletteRules.Valid(ch.TargetRef, ch.PaletteRef)) Queue(ch); });
            Mod.Snapshots.Register(SnapStep.VacPalettes, ctx =>
            {
                var m = new InitialRanchPalettes(); var d = Director;
                try
                {
                    var applied = d?._model?._appliedPalettes;
                    if (applied != null)
                        foreach (var kv in applied)
                            if (kv.Key != null && kv.Value != null && RanchPaletteRules.IsShared(IsVac(kv.Key)) && RanchPaletteRules.Valid(kv.Key.ReferenceId, kv.Value.ReferenceId))
                                m.Items.Add(new RanchPaletteChoice { TargetRef = kv.Key.ReferenceId, PaletteRef = kv.Value.ReferenceId });
                }
                catch (Exception e) { Rl.Warn("snapshot", "ranch palette snapshot failed: " + e.Message); }
                ctx.Send(m);
                Mod.Diagnostics?.Record("world", "ranch-palettes-snapshot", $"targets={m.Items.Count}; peer={ctx.Peer?.PlayerId}");
            });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset() { lock (_incoming) _incoming.Clear(); }
        static void Queue(RanchPaletteChoice c) { lock (_incoming) _incoming.Add(c); }
        static bool IsVac(PaletteTarget t) { try { return t.TryCast<VacPaletteTarget>() != null; } catch { return false; } }

        internal static void OnLocalSet(PaletteTarget target, Palette palette)
        {
            if (!Active || Applying.Active || _applying > 0 || target == null || palette == null || !RanchPaletteRules.IsShared(IsVac(target))) return;
            if (!RanchPaletteRules.Valid(target.ReferenceId, palette.ReferenceId)) return;
            var m = new RanchPaletteChange { Choice = new RanchPaletteChoice { TargetRef = target.ReferenceId, PaletteRef = palette.ReferenceId } };
            if (Mod.IsHost) Mod.Node.SendToAll(m); else Mod.Node.SendToHost(m);
            Mod.Diagnostics?.Record("world", "ranch-palette-sent", $"target={target.ReferenceId}; palette={palette.ReferenceId}");
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "ranch-palettes";
            public void Pump()
            {
                if (!Active) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextRetry) return; _nextRetry = now + 0.5;
                List<RanchPaletteChoice> batch;
                lock (_incoming) { if (_incoming.Count == 0) return; batch = new List<RanchPaletteChoice>(_incoming); _incoming.Clear(); }
                var d = Director;
                if (d == null || d._paletteTargets == null || d._palettes == null || GameState.Loading) { lock (_incoming) _incoming.InsertRange(0, batch); return; }
                _applying++;
                try
                {
                    int n = 0;
                    foreach (var ch in batch)
                    {
                        try
                        {
                            if (!d._paletteTargets.TryGetWithKey(ch.TargetRef, out var target) || target == null || IsVac(target)) { Rl.Warn("target:" + ch.TargetRef, "ranch palette target unknown here: " + ch.TargetRef); continue; }
                            if (!d._palettes.TryGetWithKey(ch.PaletteRef, out var palette) || palette == null) { Rl.Warn("palette:" + ch.PaletteRef, "ranch palette unknown here: " + ch.PaletteRef); continue; }
                            var cur = d.GetPaletteForTarget(target);
                            if (cur != null && cur.ReferenceId == palette.ReferenceId) continue;
                            d.SetPalette(target, palette); n++;
                        }
                        catch (Exception e) { Rl.Warn("apply", "ranch palette apply failed: " + e.Message); }
                    }
                    if (n > 0) Mod.Diagnostics?.Record("world", "ranch-palettes-applied", $"changed={n}");
                }
                finally { _applying--; }
            }
        }
    }

    [HarmonyPatch(typeof(PaletteDirector), nameof(PaletteDirector.SetPalette))]
    static class RanchPaletteSetHook
    {
        static void Postfix(PaletteTarget target, Palette palette)
        { try { RanchPaletteSync.OnLocalSet(target, palette); } catch (Exception e) { HookGuard.Fail("PaletteDirector.SetPalette", e); } }
    }
}

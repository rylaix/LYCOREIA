// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Lycoreia.Domain;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class SecretStyleSync
    {
        static readonly DiscoveryLedger Sent = new DiscoveryLedger();
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static readonly List<string> _incoming = new List<string>();
        static int _applying; static bool _installed; static double _nextRetry;

        static bool Active => Mod.IsNetworkActive && Mod.Initialised;
        static SecretStyleDiscoveriesModel Model { get { try { return SceneContext.Instance?.SlimeAppearanceDirector?.secretStyleDiscoveriesModel; } catch { return null; } } }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<SecretStyleDiscovered>(Side.Host, (c, m) => { if (!HostAuthority.Require(c) || !DiscoveryLedger.Valid(m.SlimeRef)) return Verdict.Reject; Queue(m.SlimeRef); return Verdict.Relay; });
            Mod.Node.On<SecretStyleDiscovered>(Side.Guest, (c, m) => { if (DiscoveryLedger.Valid(m.SlimeRef)) Queue(m.SlimeRef); });
            Mod.Node.On<InitialSecretStyles>(Side.Guest, (c, m) => { foreach (var r in m.Slimes) if (DiscoveryLedger.Valid(r)) Queue(r); });
            Mod.Snapshots.Register(SnapStep.Progression, ctx =>
            {
                var m = new InitialSecretStyles(); var model = Model;
                try { if (model != null) foreach (var def in model.discoveredSecretStyles) if (def != null && DiscoveryLedger.Valid(def.ReferenceId)) m.Slimes.Add(def.ReferenceId); }
                catch (Exception e) { Rl.Warn("snapshot", "secret style snapshot failed: " + e.Message); }
                ctx.Send(m);
                Mod.Diagnostics?.Record("world", "secret-styles-snapshot", $"styles={m.Slimes.Count}; peer={ctx.Peer?.PlayerId}");
            });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset() { Sent.Clear(); lock (_incoming) _incoming.Clear(); }
        static void Queue(string slime) { lock (_incoming) _incoming.Add(slime); }

        internal static void OnDiscover(SlimeDefinition def, bool discovered)
        {
            if (!discovered || !Active || Applying.Active || _applying > 0 || def == null) return;
            string r = def.ReferenceId; if (!Sent.Add(r)) return;
            var m = new SecretStyleDiscovered { SlimeRef = r };
            if (Mod.IsHost) Mod.Node.SendToAll(m); else Mod.Node.SendToHost(m);
            Mod.Diagnostics?.Record("world", "secret-style-discovered", $"slime={r}");
        }

        static SlimeDefinition Slime(string reference)
        {
            try
            {
                var table = GameContext.Instance?.LookupDirector?._identifiableTypeByRefId;
                if (table != null && table.TryGetValue(reference, out var t) && t != null) return t.TryCast<SlimeDefinition>();
            }
            catch { }
            return null;
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "secret-styles";
            public void Pump()
            {
                if (!Active) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextRetry) return; _nextRetry = now + 0.5;
                List<string> batch;
                lock (_incoming) { if (_incoming.Count == 0) return; batch = new List<string>(_incoming); _incoming.Clear(); }
                var model = Model;
                if (model == null) { lock (_incoming) _incoming.InsertRange(0, batch); return; }
                _applying++;
                try
                {
                    int n = 0;
                    foreach (var r in batch)
                    {
                        try
                        {
                            Sent.Add(r);
                            var def = Slime(r); if (def == null) { Rl.Warn("slime:" + r, "secret style slime unknown here: " + r); continue; }
                            if (model.Discover(def)) n++;
                        }
                        catch (Exception e) { Rl.Warn("apply", "secret style apply failed: " + e.Message); }
                    }
                    Mod.Diagnostics?.Record("world", "secret-styles-applied", $"received={batch.Count}; new={n}");
                }
                finally { _applying--; }
            }
        }
    }

    [HarmonyPatch(typeof(SecretStyleDiscoveriesModel), nameof(SecretStyleDiscoveriesModel.Discover))]
    static class SecretStyleDiscoverHook
    {
        static void Postfix(SlimeDefinition slimeDefinition, bool __result)
        { try { SecretStyleSync.OnDiscover(slimeDefinition, __result); } catch (Exception e) { HookGuard.Fail("SecretStyleDiscoveriesModel.Discover", e); } }
    }
}

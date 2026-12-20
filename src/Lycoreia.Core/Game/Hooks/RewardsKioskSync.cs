// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Prestige;
using Lycoreia.Domain;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class RewardsKioskSync
    {
        static readonly RewardProgressLedger Ledger = new RewardProgressLedger();
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static readonly List<RewardProgressChange> _incoming = new List<RewardProgressChange>();
        static readonly List<string> _granted = new List<string>();
        static int _applying, _advancing, _grantDepth; static bool _installed, _grantCheck;
        static double _nextRetry;

        static bool Active => Mod.IsNetworkActive && Mod.Initialised;
        static EndGameRewardsDataModel Model { get { try { return GameState.Model?.player?.EndGameRewards; } catch { return null; } } }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<RewardProgressChange>(Side.Host, (c, m) => HostReceive(c, m));
            Mod.Node.On<RewardProgressChange>(Side.Guest, (c, m) => { Queue(m); });
            Mod.Node.On<RewardGranted>(Side.Guest, (c, m) => { if (!string.IsNullOrEmpty(m.RewardId)) lock (_granted) _granted.Add(m.RewardId); });
            Mod.Node.On<InitialRewardProgress>(Side.Guest, (c, m) => { foreach (var p in m.Items) Queue(new RewardProgressChange { P = p }); });
            Mod.Snapshots.Register(SnapStep.Progression, ctx =>
            {
                var m = new InitialRewardProgress(); Collect(m.Items);
                ctx.Send(m);
                Mod.Diagnostics?.Record("world", "rewards-snapshot", $"items={m.Items.Count}; peer={ctx.Peer?.PlayerId}");
            });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset() { Ledger.Clear(); lock (_incoming) _incoming.Clear(); lock (_granted) _granted.Clear(); _grantCheck = false; }

        static void Collect(List<RewardItemProgress> into)
        {
            var model = Model; if (model == null) return;
            try
            {
                foreach (var kv in model.RewardsProgress)
                {
                    var counts = kv.Value?.CountsCollected; if (counts == null) continue;
                    foreach (var item in counts)
                    {
                        string r = item.Key != null ? item.Key.ReferenceId : null;
                        if (!RewardProgressLedger.Valid(kv.Key, r, item.Value)) continue;
                        into.Add(new RewardItemProgress { RewardId = kv.Key, ItemRef = r, Count = item.Value });
                    }
                }
            }
            catch (Exception e) { Rl.Warn("collect", "rewards snapshot failed: " + e.Message); }
        }

        // ---- local changes

        internal static void OnLocalSet(string rewardId, IdentifiableType item, int count)
        {
            if (!Active || Applying.Active || _applying > 0 || item == null) return;
            string r = item.ReferenceId;
            if (!RewardProgressLedger.Valid(rewardId, r, count) || !Ledger.Note(rewardId, r, count)) return;
            Send(new RewardProgressChange { P = new RewardItemProgress { RewardId = rewardId, ItemRef = r, Count = count } });
            Mod.Diagnostics?.Record("world", "reward-progress-sent", $"reward={rewardId}; item={r}; count={count}");
        }

        internal static void OnLocalClear(string rewardId, bool cleared)
        {
            if (!Active || Applying.Active || _applying > 0 || !cleared || string.IsNullOrEmpty(rewardId)) return;
            Ledger.NoteCleared(rewardId);
            Send(new RewardProgressChange { P = new RewardItemProgress { RewardId = rewardId, ItemRef = "", Count = 0 }, Clear = true });
            Mod.Diagnostics?.Record("world", "reward-progress-cleared", $"reward={rewardId}");
        }

        static void Send(Msg m) { if (Mod.IsHost) Mod.Node.SendToAll(m); else Mod.Node.SendToHost(m); }

        // ---- grants (host only; a guest's cost-met state waits for the host)

        /// <summary>Prefix of both grant entry points: a guest never dispenses, the host does it for everyone.</summary>
        internal static bool MayGrant(RewardTrackViewModel track, out string rewardId)
        {
            rewardId = null; if (!Active) return true;
            if (Mod.IsHost)
            {
                // a guest's deposit applied here can make the native view model grant inside the applying scope, where the
                // progress clear would not be published: hold it and grant from the pump instead
                if (_applying > 0) { _grantCheck = true; return false; }
                // GrantRewardIfCostMet may run GrantReward inside: only the outermost call announces, and only when the cost was met
                if (_grantDepth++ == 0) { try { if (track.IsCostMet) rewardId = track.CurrentRewardId; } catch { } }
                return true;
            }
            if (_advancing > 0) return true;                // the guest's own track advance (PickNextReward) never reaches the grant
            Mod.Diagnostics?.Record("world", "reward-grant-deferred", "waiting for the host");
            return false;
        }

        internal static void OnGrantEnd(string rewardId, bool completed)
        {
            if (_grantDepth > 0) _grantDepth--;
            if (!completed || !Active || !Mod.IsHost || string.IsNullOrEmpty(rewardId)) return;
            Mod.Node.SendToAll(new RewardGranted { RewardId = rewardId });
            Mod.Diagnostics?.Record("world", "reward-granted", $"reward={rewardId}");
        }

        // ---- received

        static Verdict HostReceive(Ctx c, RewardProgressChange m)
        {
            if (!HostAuthority.Require(c) || m == null) return Verdict.Reject;
            if (!m.Clear && !RewardProgressLedger.Valid(m.P.RewardId, m.P.ItemRef, m.P.Count)) return Verdict.Reject;
            if (m.Clear && string.IsNullOrEmpty(m.P.RewardId)) return Verdict.Reject;
            Queue(m); _grantCheck = true;
            return Verdict.Relay;
        }

        static void Queue(RewardProgressChange m) { lock (_incoming) _incoming.Add(m); }

        static IdentifiableType ItemFor(string reference)
        {
            try
            {
                var table = GameContext.Instance?.LookupDirector?._identifiableTypeByRefId;
                if (table != null && table.TryGetValue(reference, out var t) && t != null) return t;
            }
            catch { }
            return null;
        }

        static void ApplyIncoming()
        {
            List<RewardProgressChange> batch;
            lock (_incoming) { if (_incoming.Count == 0) return; batch = new List<RewardProgressChange>(_incoming); _incoming.Clear(); }
            var model = Model;
            if (model == null) { lock (_incoming) _incoming.InsertRange(0, batch); return; }
            _applying++;
            try
            {
                foreach (var m in batch)
                {
                    try
                    {
                        if (m.Clear) { Ledger.NoteCleared(m.P.RewardId); model.ClearRewardProgress(m.P.RewardId); continue; }
                        var item = ItemFor(m.P.ItemRef);
                        if (item == null) { Rl.Warn("item:" + m.P.ItemRef, "rewards item unknown here: " + m.P.ItemRef); continue; }
                        Ledger.Note(m.P.RewardId, m.P.ItemRef, m.P.Count);
                        model.SetItemProgress(m.P.RewardId, item, m.P.Count);
                    }
                    catch (Exception e) { Rl.Warn("apply", "reward progress apply failed: " + e.Message); }
                }
            }
            finally { _applying--; }
            Mod.Diagnostics?.Record("world", "reward-progress-applied", $"changes={batch.Count}");
        }

        static void GrantHostSide()
        {
            if (!Mod.IsHost || !_grantCheck) return;
            try
            {
                var tracks = RewardsKiosk.Instance?._viewModel?.RewardTracks; if (tracks == null) return;     // kiosk not loaded: try again later
                _grantCheck = false;
                // outside Applying, so the items the kiosk dispenses are published like any local spawn
                foreach (var t in tracks) if (t != null && t.IsCostMet) t.GrantRewardIfCostMet();
            }
            catch (Exception e) { Rl.Warn("grant", "host reward grant failed: " + e.Message); }
        }

        static void MoveGuestTracks()
        {
            List<string> ids;
            lock (_granted) { if (_granted.Count == 0) return; ids = new List<string>(_granted); _granted.Clear(); }
            var tracks = RewardsKiosk.Instance?._viewModel?.RewardTracks;
            if (tracks == null) { lock (_granted) _granted.AddRange(ids); return; }
            _applying++; _advancing++;
            try
            {
                foreach (var id in ids)
                    foreach (var t in tracks)
                        if (t != null && t.CurrentRewardId == id) { t.PickNextReward(); Mod.Diagnostics?.Record("world", "reward-track-advanced", $"reward={id}"); break; }
            }
            catch (Exception e) { Rl.Warn("advance", "reward track advance failed: " + e.Message); }
            finally { _applying--; _advancing--; }
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "rewards-kiosk";
            public void Pump()
            {
                if (!Active) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextRetry) return;
                _nextRetry = now + 0.25;
                ApplyIncoming();
                if (Mod.IsHost) GrantHostSide(); else MoveGuestTracks();
            }
        }
    }

    [HarmonyPatch(typeof(EndGameRewardsDataModel), nameof(EndGameRewardsDataModel.SetItemProgress))]
    static class RewardItemProgressHook
    {
        static void Postfix(string rewardId, IdentifiableType identifiableType, int countCollected)
        { try { RewardsKioskSync.OnLocalSet(rewardId, identifiableType, countCollected); } catch (Exception e) { HookGuard.Fail("EndGameRewardsDataModel.SetItemProgress", e); } }
    }

    [HarmonyPatch(typeof(EndGameRewardsDataModel), nameof(EndGameRewardsDataModel.ClearRewardProgress))]
    static class RewardProgressClearHook
    {
        static void Postfix(string rewardId, bool __result)
        { try { RewardsKioskSync.OnLocalClear(rewardId, __result); } catch (Exception e) { HookGuard.Fail("EndGameRewardsDataModel.ClearRewardProgress", e); } }
    }

    /// <summary>Both grant entry points. The host dispenses and announces; a guest keeps its cost-met bar until the host's announcement.</summary>
    [HarmonyPatch]
    static class RewardGrantHooks
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(RewardTrackViewModel), nameof(RewardTrackViewModel.GrantReward));
            yield return AccessTools.Method(typeof(RewardTrackViewModel), nameof(RewardTrackViewModel.GrantRewardIfCostMet));
        }
        static bool Prefix(RewardTrackViewModel __instance, out string __state)
        {
            __state = null;
            try { return RewardsKioskSync.MayGrant(__instance, out __state); }
            catch (Exception e) { HookGuard.Fail("RewardTrackViewModel.Grant", e); return true; }
        }
        static Exception Finalizer(Exception __exception, string __state)
        {
            try { RewardsKioskSync.OnGrantEnd(__state, __exception == null); }
            catch (Exception e) { HookGuard.Fail("RewardTrackViewModel.Grant", e); }
            return __exception;
        }
    }
}

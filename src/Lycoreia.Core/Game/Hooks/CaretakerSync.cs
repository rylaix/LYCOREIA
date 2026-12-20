// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Caretaker;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class CaretakerSync
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static CaretakerPick _pending, _last; static double _pendingUntil, _nextTry; static bool _bypass, _installed; static IntPtr _lastDir;
        const double PendingSeconds = 30, TryEvery = 0.5;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<CaretakerPick>(Side.Guest, (c, m) => { _pending = Copy(m); _pendingUntil = Time.unscaledTimeAsDouble + PendingSeconds; TryApply(); });
            s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Sanctuary, ctx =>
            {
                var dir = Director(); if (dir == null || _last == null || _lastDir != dir.Pointer) return;
                var m = Build(dir, _last.SpawnerId, _last.PoseId); if (m == null) return;
                ctx.Send(m); Mod.Diagnostics?.Record("world", "caretaker-snapshot", $"spawner={m.SpawnerId}; pose={m.PoseId}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static void Reset() { _pending = null; }

        static CaretakerSpawnerDirector Director() => SceneObjectCache.One<CaretakerSpawnerDirector>(2);
        static string PoseKey(CaretakerPoseType p) => p == null ? "" : !string.IsNullOrEmpty(p._persistenceId) ? p._persistenceId : p.ReferenceId ?? "";

        static CaretakerPick Copy(CaretakerPick m) => new CaretakerPick
        {
            SpawnerId = m.SpawnerId, PoseId = m.PoseId, ModelSpawnerId = m.ModelSpawnerId, ModelPoseId = m.ModelPoseId, ExpireTime = m.ExpireTime,
            FirstSpawn = m.FirstSpawn, SecondSpawn = m.SecondSpawn, PoseCounts = new List<IdCount>(m.PoseCounts),
        };

        static CaretakerPick Build(CaretakerSpawnerDirector dir, string spawnerId, string poseId)
        {
            var model = dir._model; if (model == null || string.IsNullOrEmpty(spawnerId)) return null;
            var m = new CaretakerPick
            {
                SpawnerId = spawnerId, PoseId = poseId ?? "", ModelSpawnerId = model.CurrentSpawnerId ?? "", ModelPoseId = model.CurrentPoseId ?? "",
                ExpireTime = model.CurrPoseExpireTime, FirstSpawn = model.IsFirstCaretakerSpawn, SecondSpawn = model.IsSecondCaretakerSpawn,
            };
            if (model.CurrCyclePoseSpawnCounts != null) foreach (var kv in model.CurrCyclePoseSpawnCounts) m.PoseCounts.Add(new IdCount { Id = kv.Key, Count = kv.Value });
            m.PoseCounts.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return m;
        }

        // ------------------------------------------------------------------ guest: apply
        static bool TryApply()
        {
            var m = _pending; if (m == null) return true;
            if (Time.unscaledTimeAsDouble > _pendingUntil) { _pending = null; Rl.Warn("expired", "caretaker pick from the host never found its spawner here"); return true; }
            try
            {
                var dir = Director(); if (dir == null || dir._model == null || dir._caretakerSpawners == null) return false;
                CaretakerSpawner spawner = null;
                foreach (var s in dir._caretakerSpawners) if (s != null && s.Id == m.SpawnerId) { spawner = s; break; }
                if (spawner == null) return false;
                CaretakerPoseType pose = FindPose(spawner, m.PoseId);
                if (pose == null) return false;
                var model = dir._model;
                using (Applying.Enter())
                {
                    model.IsFirstCaretakerSpawn = m.FirstSpawn; model.IsSecondCaretakerSpawn = m.SecondSpawn;
                    model.CurrCyclePoseSpawnCounts.Clear();
                    foreach (var e in m.PoseCounts) model.CurrCyclePoseSpawnCounts[e.Id] = e.Count;
                    foreach (var other in dir._caretakerSpawners) if (other != null && other.Pointer != spawner.Pointer && other._caretakerObj != null) other.Despawn();
                    _bypass = true;
                    try { dir.Spawn(spawner, pose, false); } finally { _bypass = false; }
                    model.CurrentSpawnerId = m.ModelSpawnerId; model.CurrentPoseId = m.ModelPoseId; model.CurrPoseExpireTime = m.ExpireTime;
                }
                _pending = null;
                Mod.Diagnostics?.Record("world", "caretaker-applied", $"spawner={m.SpawnerId}; pose={m.PoseId}");
                return true;
            }
            catch (Exception e) { Rl.Warn("apply", "caretaker apply failed: " + e.Message); _pending = null; return true; }
        }

        static CaretakerPoseType FindPose(CaretakerSpawner spawner, string id)
        {
            if (spawner.PoseTypes != null) foreach (var p in spawner.PoseTypes) if (p != null && (PoseKey(p) == id || p.ReferenceId == id)) return p;
            var first = spawner.OverrideFirstSpawnPose; if (first != null && (PoseKey(first) == id || first.ReferenceId == id)) return first;
            var second = spawner.OverrideSecondSpawnPose; if (second != null && (PoseKey(second) == id || second.ReferenceId == id)) return second;
            return null;
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "caretaker-sync";
            public void Pump()
            {
                if (_pending == null || !Net || !Mod.IsGuest) return;
                double now = Time.unscaledTimeAsDouble; if (now < _nextTry) return; _nextTry = now + TryEvery;
                TryApply();
            }
        }

        // ------------------------------------------------------------------ hooks
        /// <summary>A guest does not pick: the host's pick arrives as a message.</summary>
        [HarmonyPatch(typeof(CaretakerSpawnerDirector), nameof(CaretakerSpawnerDirector.SpawnCaretaker))]
        static class SpawnCaretakerHook
        {
            static bool Prefix()
            {
                try { return !(Net && Mod.IsGuest && !_bypass); }
                catch (Exception e) { HookGuard.Fail("CaretakerSpawnerDirector.SpawnCaretaker", e); return true; }
            }
        }

        [HarmonyPatch(typeof(CaretakerSpawnerDirector), nameof(CaretakerSpawnerDirector.Spawn))]
        static class SpawnHook
        {
            static void Postfix(CaretakerSpawnerDirector __instance, CaretakerSpawner spawner, CaretakerPoseType pose)
            {
                try
                {
                    if (_bypass || spawner == null || pose == null || Applying.Active) return;
                    if (Net && Mod.IsGuest) return;
                    _lastDir = __instance.Pointer;
                    var m = Build(__instance, spawner.Id, PoseKey(pose)); if (m == null) return;
                    _last = m;
                    if (!Net || !Mod.IsHost) return;
                    Mod.Node.SendToAll(m);
                    Mod.Diagnostics?.Record("world", "caretaker-announced", $"spawner={m.SpawnerId}; pose={m.PoseId}");
                }
                catch (Exception e) { HookGuard.Fail("CaretakerSpawnerDirector.Spawn", e); }
            }
        }
    }
}

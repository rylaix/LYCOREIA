// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Weather.Activity;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;
using UnityEngine;
using GameStrike = Il2CppMonomiPark.SlimeRancher.World.LightningStrike;
using PeriodicSpawner = Il2CppMonomiPark.SlimeRancher.World.PeriodicActorSpawner;

namespace Lycoreia.Game.Hooks
{
    public static class StormSync
    {
        sealed class Hosted { public GameObject Go; public byte Kind; public string Source; public Vector3 SentPos; public Quaternion SentRot; public double NextCheck; }
        sealed class Mirror { public GameObject Go; public Vector3 Pos; public Quaternion Rot; }

        static readonly Dictionary<int, Hosted> Owned = new Dictionary<int, Hosted>();
        static readonly Dictionary<int, Mirror> Mirrors = new Dictionary<int, Mirror>();
        static readonly List<(TornadoSpawn msg, double until)> Pending = new List<(TornadoSpawn, double)>();
        static readonly Dictionary<IntPtr, bool> StrikePrefabs = new Dictionary<IntPtr, bool>();
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static int _lastId, _strikeDepth; static bool _bypass, _installed;
        const double PendingSeconds = 20;

        static bool Net => Mod.Initialised && Mod.IsNetworkActive;
        static double Now => Time.unscaledTimeAsDouble;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<Lycoreia.Net.Messages.LightningStrike>(Side.Guest, (c, m) => ApplyStrike(m));
            Mod.Node.On<TornadoSpawn>(Side.Guest, (c, m) => ApplyTornado(m, true));
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
            // a guest that joins while a tornado is up gets a copy of it
            Mod.Snapshots.Register(Lycoreia.Snapshot.SnapStep.Tornadoes, ctx =>
            {
                int n = 0;
                foreach (var kv in Owned)
                {
                    var h = kv.Value; if (h.Go == null) continue;
                    var t = h.Go.transform; ctx.Send(Spawned(kv.Key, h.Kind, h.Source, t.position, t.rotation)); n++;
                }
                if (n > 0) Mod.Diagnostics?.Record("world", "tornado-snapshot", $"count={n}; peer={ctx.Peer?.PlayerId}");
            });
        }

        static void Reset()
        {
            foreach (var m in Mirrors.Values) Drop(m.Go);
            Mirrors.Clear(); Owned.Clear(); Pending.Clear(); _lastId = 0; _strikeDepth = 0;
        }

        static void Drop(GameObject go) { try { if (go != null) UnityEngine.Object.Destroy(go); } catch { } }

        static TornadoSpawn Spawned(int id, byte kind, string source, Vector3 p, Quaternion r)
            => new TornadoSpawn { Kind = kind, TornadoId = id, Source = source ?? "", Position = new Vec3(p.x, p.y, p.z), Rotation = new Quat(r.x, r.y, r.z, r.w) };

        static Quaternion Rot(Quat q) => q.X == 0 && q.Y == 0 && q.Z == 0 && q.W == 0 ? Quaternion.identity : new Quaternion(q.X, q.Y, q.Z, q.W);
        static Vector3 Pos(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        static bool IsStrikePrefab(GameObject prefab)
        {
            if (prefab == null) return false;
            var key = prefab.Pointer;
            if (!StrikePrefabs.TryGetValue(key, out var yes)) StrikePrefabs[key] = yes = prefab.GetComponent<GameStrike>() != null;
            return yes;
        }

        // ------------------------------------------------------------------ host side
        static void AnnounceStrike(SpawnTemporaryObjectActivity act, GameObject made)
        {
            var tr = made.transform; var p = tr.position; var r = tr.rotation;
            string source = act.Prefab != null ? act.Prefab.name : "";
            Mod.Node.SendToAll(new Lycoreia.Net.Messages.LightningStrike { Source = source, Position = new Vec3(p.x, p.y, p.z), Rotation = new Quat(r.x, r.y, r.z, r.w) });
            Mod.Diagnostics?.Record("world", "lightning-announced", $"prefab={source}; at=({p.x:0.0},{p.y:0.0},{p.z:0.0})");
        }

        static void AnnounceTornado(GameObject go, byte kind, string source)
        {
            if (go == null) return;
            int id = _lastId = TornadoMotion.NextId(_lastId);
            var t = go.transform; var p = t.position; var r = t.rotation;
            Owned[id] = new Hosted { Go = go, Kind = kind, Source = source ?? "", SentPos = p, SentRot = r, NextCheck = Now + TornadoMotion.MoveEvery };
            Mod.Node.SendToAll(Spawned(id, kind, source, p, r));
            Mod.Diagnostics?.Record("world", "tornado-announced", $"id={id}; kind={kind}; source={source}; at=({p.x:0.0},{p.y:0.0},{p.z:0.0})");
        }

        static HashSet<IntPtr> VortexSet()
        {
            var set = new HashSet<IntPtr>();
            foreach (var v in UnityEngine.Object.FindObjectsOfType<ActorVortexer>()) if (v != null) set.Add(v.Pointer);
            return set;
        }

        static GameObject NewVortex(HashSet<IntPtr> before)
        {
            foreach (var v in UnityEngine.Object.FindObjectsOfType<ActorVortexer>()) if (v != null && !before.Contains(v.Pointer)) return v.gameObject;
            return null;
        }

        // ------------------------------------------------------------------ guest side
        static void ApplyStrike(Lycoreia.Net.Messages.LightningStrike m)
        {
            try
            {
                SpawnTemporaryObjectActivity act = null;
                foreach (var a in Resources.FindObjectsOfTypeAll<SpawnTemporaryObjectActivity>())
                    if (a != null && a.Prefab != null && a.Prefab.name == m.Source && IsStrikePrefab(a.Prefab)) { act = a; break; }
                if (act == null) { Rl.Warn("strike-prefab", "lightning strike from the host: no activity with prefab " + m.Source); return; }
                SpawnBypassed(() => act.Spawn(Pos(m.Position), Rot(m.Rotation)));
                Mod.Diagnostics?.Record("world", "lightning-applied", $"prefab={m.Source}");
            }
            catch (Exception e) { Rl.Warn("strike-apply", "lightning strike apply failed: " + e.Message); }
        }

        static T SpawnBypassed<T>(Func<T> spawn) { _bypass = true; try { return spawn(); } finally { _bypass = false; } }
        static void SpawnBypassed(Action spawn) { _bypass = true; try { spawn(); } finally { _bypass = false; } }

        /// <summary>False when the tornado could not be built yet (scene or weather assets not up): the caller retries.</summary>
        static bool ApplyTornado(TornadoSpawn m, bool queueOnFailure)
        {
            try
            {
                switch (m.Kind)
                {
                    case 0: case 1:
                        if (Mirrors.TryGetValue(m.TornadoId, out var have) && have.Go != null) return true;
                        var go = m.Kind == 0 ? SpawnFromActivity(m) : SpawnFromSpawner(m);
                        if (go == null) { if (queueOnFailure) Pending.Add((m, Now + PendingSeconds)); return false; }
                        Mirrors[m.TornadoId] = new Mirror { Go = go, Pos = Pos(m.Position), Rot = Rot(m.Rotation) };
                        Quiet(go);
                        Mod.Diagnostics?.Record("world", "tornado-applied", $"id={m.TornadoId}; kind={m.Kind}; source={m.Source}");
                        return true;
                    case 2:
                        if (Mirrors.TryGetValue(m.TornadoId, out var mir)) { mir.Pos = Pos(m.Position); mir.Rot = Rot(m.Rotation); }
                        return true;
                    case 3:
                        Pending.RemoveAll(p => p.msg.TornadoId == m.TornadoId);
                        if (Mirrors.TryGetValue(m.TornadoId, out var end)) { Mirrors.Remove(m.TornadoId); Finish(end.Go); }
                        return true;
                }
            }
            catch (Exception e) { Rl.Warn("tornado-apply", "tornado apply failed: " + e.Message); }
            return true;
        }

        static GameObject SpawnFromActivity(TornadoSpawn m)
        {
            foreach (var a in Resources.FindObjectsOfTypeAll<SpawnTornadoActivity>())
                if (a != null && a.Prefab != null && a.Prefab.name == m.Source) return SpawnBypassed(() => a.Spawn(Pos(m.Position), Rot(m.Rotation)));
            return null;
        }

        static GameObject SpawnFromSpawner(TornadoSpawn m)
        {
            StaticTornadoSpawner best = null; float bestSq = 25f; var at = Pos(m.Position);
            foreach (var s in UnityEngine.Object.FindObjectsOfType<StaticTornadoSpawner>())
            {
                if (s == null) continue;
                float d = (s.transform.position - at).sqrMagnitude; if (d < bestSq) { bestSq = d; best = s; }
            }
            if (best == null) return null;
            var before = VortexSet();
            SpawnBypassed(() => best.Spawn(at, Rot(m.Rotation)));
            return NewVortex(before);
        }

        /// <summary>The copy follows the host: no wandering of its own, no end of its own. Its slime spawner stays on: the spawn leader rule
        /// (PeriodicSpawnerLeaderHook) picks the one seat that spawns, which may be this one when the host is far from the tornado.</summary>
        static void Quiet(GameObject go)
        {
            var mover = go.GetComponent<SlimenadoMoveSpiral>(); if (mover != null) mover.enabled = false;
            var vortex = go.GetComponent<ActorVortexer>(); if (vortex != null) vortex.SetFadeAtGameTime(double.MaxValue);
        }

        static void Finish(GameObject go)
        {
            if (go == null) return;
            try { var vortex = go.GetComponent<ActorVortexer>(); if (vortex != null) { vortex.StartFade(); return; } } catch { }
            Drop(go);
        }

        // ------------------------------------------------------------------ pump
        public sealed class SyncPump : IFramePump
        {
            public string Name => "storm-sync";
            public void Pump()
            {
                if (!Net) return;
                double now = Now;
                if (Mod.IsHost) PumpHost(now); else PumpGuest(now);
            }

            static void PumpHost(double now)
            {
                if (Owned.Count == 0) return;
                List<int> ended = null;
                foreach (var kv in Owned)
                {
                    var h = kv.Value;
                    if (h.Go == null) { (ended ??= new List<int>()).Add(kv.Key); continue; }
                    if (now < h.NextCheck) continue; h.NextCheck = now + TornadoMotion.MoveEvery;
                    var t = h.Go.transform; var p = t.position; var r = t.rotation;
                    if (!TornadoMotion.WorthSending((p - h.SentPos).sqrMagnitude, Quaternion.Angle(r, h.SentRot))) continue;
                    h.SentPos = p; h.SentRot = r;
                    Mod.Node.SendToAll(Spawned(kv.Key, 2, null, p, r), Delivery.Unreliable);
                }
                if (ended == null) return;
                foreach (var id in ended)
                {
                    Owned.Remove(id);
                    Mod.Node.SendToAll(new TornadoSpawn { Kind = 3, TornadoId = id, Source = "" });
                    Mod.Diagnostics?.Record("world", "tornado-ended", $"id={id}");
                }
            }

            static void PumpGuest(double now)
            {
                for (int i = Pending.Count - 1; i >= 0; i--)
                {
                    var (msg, until) = Pending[i];
                    if (now > until) { Pending.RemoveAt(i); continue; }
                    if (ApplyTornado(msg, false)) Pending.RemoveAt(i);
                }
                if (Mirrors.Count == 0) return;
                float k = TornadoMotion.Blend(Time.unscaledDeltaTime); List<int> gone = null;
                foreach (var kv in Mirrors)
                {
                    var m = kv.Value;
                    if (m.Go == null) { (gone ??= new List<int>()).Add(kv.Key); continue; }
                    var t = m.Go.transform;
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, m.Pos, k), Quaternion.Slerp(t.rotation, m.Rot, k));
                }
                if (gone != null) foreach (var id in gone) Mirrors.Remove(id);
            }
        }

        // ------------------------------------------------------------------ hooks
        [HarmonyPatch(typeof(SpawnTemporaryObjectActivity), nameof(SpawnTemporaryObjectActivity.Spawn))]
        static class TemporaryObjectHook
        {
            static bool Prefix(SpawnTemporaryObjectActivity __instance, ref GameObject __result)
            {
                try
                {
                    if (!Net || !Mod.IsGuest || _bypass || !IsStrikePrefab(__instance.Prefab)) return true;
                    __result = null; return false;                                                  // the host rolls the strikes
                }
                catch (Exception e) { HookGuard.Fail("SpawnTemporaryObjectActivity.Spawn", e); return true; }
            }

            static void Postfix(SpawnTemporaryObjectActivity __instance, GameObject __result)
            {
                try { if (Net && Mod.IsHost && __result != null && IsStrikePrefab(__instance.Prefab)) AnnounceStrike(__instance, __result); }
                catch (Exception e) { HookGuard.Fail("SpawnTemporaryObjectActivity.Spawn.post", e); }
            }
        }

        [HarmonyPatch(typeof(SpawnTornadoActivity), nameof(SpawnTornadoActivity.Spawn))]
        static class TornadoActivityHook
        {
            static bool Prefix(ref GameObject __result)
            {
                try { if (!Net || !Mod.IsGuest || _bypass) return true; __result = null; return false; }
                catch (Exception e) { HookGuard.Fail("SpawnTornadoActivity.Spawn", e); return true; }
            }

            static void Postfix(SpawnTornadoActivity __instance, GameObject __result)
            {
                try { if (Net && Mod.IsHost && __result != null) AnnounceTornado(__result, 0, __instance.Prefab != null ? __instance.Prefab.name : ""); }
                catch (Exception e) { HookGuard.Fail("SpawnTornadoActivity.Spawn.post", e); }
            }
        }

        [HarmonyPatch(typeof(StaticTornadoSpawner), nameof(StaticTornadoSpawner.Spawn))]
        static class StaticTornadoHook
        {
            static bool Prefix(out HashSet<IntPtr> __state)
            {
                __state = null;
                try
                {
                    if (!Net || _bypass) return true;
                    if (Mod.IsGuest) return false;
                    __state = VortexSet(); return true;
                }
                catch (Exception e) { HookGuard.Fail("StaticTornadoSpawner.Spawn", e); return true; }
            }

            static void Postfix(HashSet<IntPtr> __state)
            {
                try { if (__state != null && Net && Mod.IsHost) AnnounceTornado(NewVortex(__state), 1, ""); }
                catch (Exception e) { HookGuard.Fail("StaticTornadoSpawner.Spawn.post", e); }
            }
        }

        /// <summary>A guest never counts down to a static tornado of its own.</summary>
        [HarmonyPatch(typeof(StaticTornadoSpawner), nameof(StaticTornadoSpawner.Update))]
        static class StaticTornadoUpdateHook
        {
            static bool Prefix() { try { return !(Net && Mod.IsGuest); } catch (Exception e) { HookGuard.Fail("StaticTornadoSpawner.Update", e); return true; } }
        }

        // The strike's resource motes are actors the host creates and publishes: the guest's copy of the strike must not make its own.
        [HarmonyPatch(typeof(GameStrike), nameof(GameStrike.Update))]
        static class StrikeUpdateHook
        {
            static void Prefix() { if (Net && Mod.IsGuest) _strikeDepth++; }
            static Exception Finalizer(Exception __exception) { if (_strikeDepth > 0) _strikeDepth--; return __exception; }
        }

        [HarmonyPatch(typeof(InstantiationHelpers), nameof(InstantiationHelpers.InstantiateActor))]
        static class StrikeMoteHook
        {
            static bool Prefix(ref GameObject __result)
            {
                try { if (_strikeDepth > 0 && Net && Mod.IsGuest) { __result = null; return false; } return true; }
                catch (Exception e) { HookGuard.Fail("InstantiateActor.strike", e); return true; }
            }
        }
    }
}

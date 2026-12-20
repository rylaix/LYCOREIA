// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Regions;
using Lycoreia.Actors;
using UnityEngine;

namespace Lycoreia.Game
{
    /// <summary>Owner/replica body mode that survives region hibernation (see <see cref="BodyModeRule"/>).</summary>
    public static class BodyMode
    {
        /// <summary>Sets the body's kinematic flag, or the hibernation cache the game will restore on wake.</summary>
        public static void Set(GameObject go, Rigidbody body, bool kinematic)
        {
            if (go == null) return;
            RegionMember rm = null; bool hib = false;
            try { rm = ActorParts.Of(go).Region; hib = rm != null && rm._hibernating; } catch { }
            var (writeBody, writeCache) = BodyModeRule.Plan(rm != null, hib);
            if (writeCache) { try { rm._hibernatingIsKinematic = kinematic; } catch { } }
            if (writeBody && body != null) body.isKinematic = kinematic;
        }

        public static bool IsHibernating(GameObject go)
        {
            try { var rm = go != null ? ActorParts.Of(go).Region : null; return rm != null && rm._hibernating; } catch { return false; }
        }

        /// <summary>The game holds this body kinematic on purpose: captive or held in a vacuum, or hanging on a plant joint.</summary>
        public static bool NativeHold(GameObject go)
        {
            if (go == null) return false;
            ActorParts parts; try { parts = ActorParts.Of(go); } catch { return false; }
            try { var v = parts.Vac; if (v != null && (v._held || v._captiveToJoint != null)) return true; } catch { }
            try { var rc = parts.Cycle; if (rc != null && rc._joint != null && rc._joint.Joint != null) return true; } catch { }
            return false;
        }
    }

    /// <summary>
    /// The components of an actor object that the pumps read many times a second (owner samples at 20 Hz, produce sweep, census,
    /// interest pass). Each interop GetComponent allocates a wrapper with a GC handle; on a world with ~700 live actors that was tens of
    /// thousands per second (2026-12-18, gc0 in performance/slow-frame-work). Cached per GameObject; the entry holds the GameObject
    /// wrapper, so its pointer cannot be reused while cached. Looked up again after 10 s, dropped once the object is destroyed.
    /// </summary>
    public sealed class ActorParts
    {
        public Rigidbody Body; public RegionMember Region; public Vacuumable Vac; public ResourceCycle Cycle;
        GameObject _go; double _at = double.NegativeInfinity;
        const double RefreshSeconds = 10, PruneEvery = 10; const int Cap = 8192;
        static readonly Dictionary<IntPtr, ActorParts> Cache = new Dictionary<IntPtr, ActorParts>();
        static readonly List<IntPtr> Dead = new List<IntPtr>();
        static double _nextPrune;

        /// <summary>The cached parts of a live object (callers check it for null first). Components can be destroyed since the lookup:
        /// compare them with null before use, as with GetComponent.</summary>
        public static ActorParts Of(GameObject go)
        {
            double now = Time.unscaledTimeAsDouble;
            if (now >= _nextPrune) Prune(now);
            var ptr = go.Pointer;
            if (!Cache.TryGetValue(ptr, out var p)) { if (Cache.Count >= Cap) Cache.Clear(); Cache[ptr] = p = new ActorParts { _go = go }; }
            if (now - p._at >= RefreshSeconds)
            {
                p._at = now;
                p.Body = go.GetComponent<Rigidbody>(); p.Region = go.GetComponent<RegionMember>();
                p.Vac = go.GetComponent<Vacuumable>(); p.Cycle = go.GetComponent<ResourceCycle>();
            }
            return p;
        }

        public static void Clear() => Cache.Clear();

        static void Prune(double now)
        {
            _nextPrune = now + PruneEvery; Dead.Clear();
            foreach (var kv in Cache) if (kv.Value._go == null) Dead.Add(kv.Key);
            foreach (var k in Dead) Cache.Remove(k);
            Dead.Clear();
        }
    }
}

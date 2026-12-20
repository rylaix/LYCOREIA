// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lycoreia.Game
{
    static class SceneObjectCache
    {
        static readonly Dictionary<(Type, bool), object> Objects = new();
        static readonly Dictionary<(Type, bool), double> TakenAt = new();
        static readonly Dictionary<Type, (UnityEngine.Object obj, double retryAt)> Singles = new();
        public static void Invalidate() { Objects.Clear(); TakenAt.Clear(); Singles.Clear(); Avatars.AnimatorBindings.Clear(); }
        public static void Invalidate<T>() where T : UnityEngine.Object
        { Objects.Remove((typeof(T), false)); Objects.Remove((typeof(T), true)); Singles.Remove(typeof(T)); }
        /// <summary>Every loaded scene object of T, scanned again after a scene load or once the list is older than <paramref name="maxAgeSeconds"/>.
        /// Entries can be destroyed since the scan: check them before use.</summary>
        public static T[] All<T>(bool inactive = false, double maxAgeSeconds = double.PositiveInfinity) where T : UnityEngine.Object
        {
            var key = (typeof(T), inactive); double now = Time.unscaledTimeAsDouble;
            if (!Objects.TryGetValue(key, out var cached) || (TakenAt.TryGetValue(key, out var at) && now - at >= maxAgeSeconds))
            {
                T[] found = UnityEngine.Object.FindObjectsOfType<T>(inactive);
                Objects[key] = cached = found; TakenAt[key] = now;
            }
            return (T[])cached;
        }
        /// <summary>One loaded scene object of T (a scene director). Looked up again after a scene load or when the cached one was destroyed;
        /// while none exists, at most every <paramref name="retrySeconds"/>.</summary>
        public static T One<T>(double retrySeconds = 5) where T : UnityEngine.Object
        {
            double now = Time.unscaledTimeAsDouble;
            if (Singles.TryGetValue(typeof(T), out var c))
            {
                if (c.obj is null) { if (now < c.retryAt) return null; }
                else if (c.obj != null) return (T)c.obj;                          // Unity null: destroyed with its scene, look again
            }
            T found = null;
            try { found = UnityEngine.Object.FindObjectOfType<T>(); } catch { }
            Singles[typeof(T)] = (found, now + retrySeconds);
            return found;
        }
    }
}

// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using Lycoreia.Actors;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    static class ReplicaSpawnGuard
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);

        /// <summary>True (with the source) when the spawn in progress is made by a replica's behaviour.</summary>
        internal static bool Inside(out string source)
        {
            source = null;
            if (!ReplicaSpawnRules.ShouldDrop(SlimeBehaviourSync.InReplicaAction, SlimeBehaviourSync.Driving)) return false;
            source = SlimeBehaviourSync.ReplicaSource();
            return true;
        }

        internal static void Note(string source, string type)
        {
            try { if (Rl.ShouldEmit("replica-spawn:" + source, out int dropped)) Mod.Diagnostics?.Record("actors", "spawn-from-replica-behaviour", $"source={source}; type={type}; suppressed={dropped}"); }
            catch { }
        }
    }
}

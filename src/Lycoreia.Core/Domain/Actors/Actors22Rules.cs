// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;

namespace Lycoreia.Actors
{
    public enum GrowthPhase : byte { Growing, Bursting, Burst, Cleared }

    /// <summary>Tarr growth (Grey Labyrinth): the host simulates it, guests follow its eaten count.</summary>
    public static class TarrGrowthRules
    {
        /// <summary>Eaten count the native code leaves after the explosion (ImmediateReachedTarget with damage).</summary>
        public const double BurstCode = -1;
        /// <summary>Sent when the growth was cleared without an explosion (ImmediateReachedTarget without damage).</summary>
        public const double ClearedCode = -2;
        public const double MinSendSeconds = 0.5, RefreshSeconds = 10;
        /// <summary>A guest pushes its own growth and spawn timers this far away so the native Update never fires them.</summary>
        public const double FarFuture = double.MaxValue / 4;

        public static bool MaySimulate(bool isHost) => isHost;

        /// <summary>FNV-1a of the object name and its position in centimetres; the object is part of the scene, so every seat gets the same key.</summary>
        public static uint Key(string name, float x, float y, float z)
        {
            uint h = 2166136261;
            if (name != null) foreach (char ch in name) { h ^= ch; h *= 16777619; }
            foreach (int v in new[] { (int)Math.Round(x * 100.0), (int)Math.Round(y * 100.0), (int)Math.Round(z * 100.0) })
            {
                uint u = (uint)v;
                for (int i = 0; i < 4; i++) { h ^= (u >> (8 * i)) & 0xFF; h *= 16777619; }
            }
            return h;
        }

        public static GrowthPhase PhaseOf(double eaten, int explodeCount)
        {
            if (eaten <= ClearedCode) return GrowthPhase.Cleared;
            if (eaten < 0) return GrowthPhase.Burst;
            return explodeCount > 0 && eaten >= explodeCount ? GrowthPhase.Bursting : GrowthPhase.Growing;
        }

        /// <summary>Send on the first look, at once when the phase changes, at most twice a second while it grows, and a slow refresh otherwise.</summary>
        public static bool ShouldSend(bool hasSent, double lastSent, double eaten, int explodeCount, double now, double lastAt)
        {
            if (!hasSent) return true;
            if (eaten == lastSent) return now - lastAt >= RefreshSeconds;
            if (PhaseOf(eaten, explodeCount) != PhaseOf(lastSent, explodeCount)) return true;
            return now - lastAt >= MinSendSeconds;
        }

        public static bool Accept(bool known, ushort storedSeq, ushort seq) => !known || SlimeBehaviourRules.SeqNewer(seq, storedSeq);
    }

    /// <summary>Feral flag sync: the owner decides, replicas show it.</summary>
    public static class FeralRules
    {
        public const int MaxPerMessage = 64;
        public const double CheckSeconds = 0.5;

        /// <summary>The owner announces its first feral look and every change after that; a slime never seen feral stays silent.</summary>
        public static bool ShouldAnnounce(bool announcedBefore, bool lastFeral, bool feral) => announcedBefore ? lastFeral != feral : feral;

        /// <summary>A replica applies the owner's flag only when it knows one and the local slime differs.</summary>
        public static bool NeedsApply(bool hasWanted, bool wantedFeral, bool isFeral) => hasWanted && wantedFeral != isFeral;

        public static bool Valid(long actorId) => actorId > 0;
    }

    /// <summary>Spawns made while a replica's own behaviour runs (its plexer Action) belong to the owner, not to this seat.</summary>
    public static class ReplicaSpawnRules
    {
        /// <summary>The replica-action marker only counts in the frame it was set, so a missed reset can never swallow later spawns.</summary>
        public static bool ActionActive(bool markerSet, int markedFrame, int currentFrame) => markerSet && markedFrame == currentFrame;

        public static bool ShouldDrop(bool inReplicaAction, bool driving) => inReplicaAction || driving;
    }

    /// <summary>Short-lived cache of a per-object boolean (for example "this seat leads spawning here").</summary>
    public sealed class TimedFlagCache
    {
        readonly double _ttl; readonly Dictionary<int, (double at, bool value)> _map = new Dictionary<int, (double, bool)>();
        public TimedFlagCache(double ttlSeconds) { _ttl = ttlSeconds; }
        public int Count => _map.Count;
        public void Clear() => _map.Clear();
        public bool Get(int key, double now, Func<bool> compute)
        {
            if (_map.TryGetValue(key, out var e) && now - e.at < _ttl && now >= e.at) return e.value;
            if (_map.Count > 512) _map.Clear();
            bool v = compute(); _map[key] = (now, v); return v;
        }
    }
}

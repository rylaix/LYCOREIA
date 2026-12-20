// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using Lycoreia.Net.Messages;

namespace Lycoreia.World
{
    public static class RadiantStateRules
    {
        /// <summary>Order-sensitive digest of the host's radiant model; the host republishes it only when this changes.</summary>
        public static int Hash(RadiantModelState m)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + m.LastCollected.GetHashCode(); h = h * 31 + m.LastLostRespawned.GetHashCode(); h = h * 31 + (m.SanctuaryBoost ? 1 : 0);
                foreach (var e in m.Collected) { h = h * 31 + e.Type; h = h * 31 + e.Count; }
                h = h * 31 + 7;
                foreach (var e in m.Lost) { h = h * 31 + e.Type; h = h * 31 + e.Time.GetHashCode(); }
                h = h * 31 + 11;
                foreach (var e in m.Bags) { h = h * 31 + e.Type; h = h * 31 + e.Current; h = h * 31 + e.SpawnIndex; h = h * 31 + e.Size; }
                return h;
            }
        }

        /// <summary>Copies the state: received messages are pooled and may be reused once the handler returns.</summary>
        public static RadiantModelState Copy(RadiantModelState m) => new RadiantModelState
        {
            LastCollected = m.LastCollected, LastLostRespawned = m.LastLostRespawned, SanctuaryBoost = m.SanctuaryBoost,
            Collected = new List<RadiantCountEntry>(m.Collected), Lost = new List<RadiantLostEntry>(m.Lost), Bags = new List<RadiantBagEntry>(m.Bags),
        };
    }

    /// <summary>Which players stand in which area. An area counts as occupied while at least one player is in it.</summary>
    public sealed class AreaMembership
    {
        readonly Dictionary<string, HashSet<string>> _in = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        public bool Occupied(string area) => area != null && _in.TryGetValue(area, out var s) && s.Count > 0;

        /// <summary>Records a player's presence; true when the shared state of the area changed.</summary>
        public bool Set(string player, string area, bool inside)
        {
            if (player == null || area == null) return false;
            bool was = Occupied(area);
            if (inside)
            {
                if (!_in.TryGetValue(area, out var s)) _in[area] = s = new HashSet<string>(StringComparer.Ordinal);
                s.Add(player);
            }
            else if (_in.TryGetValue(area, out var s)) { s.Remove(player); if (s.Count == 0) _in.Remove(area); }
            return was != Occupied(area);
        }

        /// <summary>A player left the session: every area that only they occupied becomes free. Returns those areas.</summary>
        public List<string> Drop(string player)
        {
            var freed = new List<string>();
            if (player == null) return freed;
            foreach (var area in new List<string>(_in.Keys)) if (Set(player, area, false)) freed.Add(area);
            freed.Sort(StringComparer.Ordinal);
            return freed;
        }

        public List<string> Active() { var l = new List<string>(_in.Keys); l.Sort(StringComparer.Ordinal); return l; }
        public void Clear() => _in.Clear();
    }

    public static class AuroraWindowRules
    {
        public const byte On = 0, Transitioning = 1, Off = 2;

        /// <summary>The window and the state inside it that AuroraObject.Setup derives from its two hours. False for equal hours (the game throws).</summary>
        public static bool Normalize(float a, float b, out float start, out float end, out byte state)
        {
            if (a < b) { start = a; end = b; state = On; return true; }
            if (a > b) { start = b; end = a; state = Off; return true; }
            start = end = a; state = On; return false;
        }

        public static bool Valid(float start, float end, byte state) => float.IsFinite(start) && float.IsFinite(end) && start < end && (state == On || state == Off);
    }

    /// <summary>What a guest must do so its occupied phase sites equal the host's.</summary>
    public sealed class PhasePlan
    {
        public readonly List<(string from, string to)> Moves = new List<(string, string)>();
        public readonly List<string> Clears = new List<string>();
        public readonly List<string> Places = new List<string>();
        public bool Empty => Moves.Count == 0 && Clears.Count == 0 && Places.Count == 0;
    }

    public static class PhaseSiteRules
    {
        /// <summary>Pairs surplus local sites with missing ones (moves), clears the rest, places new objects on what is still missing.</summary>
        public static PhasePlan Plan(IEnumerable<string> occupiedNow, IEnumerable<string> desired)
        {
            var now = new HashSet<string>(occupiedNow ?? new string[0], StringComparer.Ordinal);
            var want = new HashSet<string>(desired ?? new string[0], StringComparer.Ordinal);
            var surplus = new List<string>(); foreach (var s in now) if (!want.Contains(s)) surplus.Add(s);
            var missing = new List<string>(); foreach (var s in want) if (!now.Contains(s)) missing.Add(s);
            surplus.Sort(StringComparer.Ordinal); missing.Sort(StringComparer.Ordinal);
            var plan = new PhasePlan(); int paired = Math.Min(surplus.Count, missing.Count);
            for (int i = 0; i < paired; i++) plan.Moves.Add((surplus[i], missing[i]));
            for (int i = paired; i < surplus.Count; i++) plan.Clears.Add(surplus[i]);
            for (int i = paired; i < missing.Count; i++) plan.Places.Add(missing[i]);
            return plan;
        }
    }

    public static class ShuffleBagRules
    {
        public const int MaxSize = 100_000;
        /// <summary>A bag the guest may adopt: a positive size, the draw counter inside it and the radiant draw inside it.</summary>
        public static bool Valid(int current, int spawnIndex, int size) => size > 0 && size <= MaxSize && spawnIndex >= 0 && spawnIndex < size && current >= 0 && current < size;
    }

    public static class TornadoMotion
    {
        public const double MoveEvery = 0.2;
        public const float MinMove = 0.05f, SmoothRate = 8f;

        /// <summary>The host only sends a position update when the tornado actually moved.</summary>
        public static bool WorthSending(float distSq, float angleDeg) => distSq >= MinMove * MinMove || angleDeg >= 1f;

        /// <summary>Fraction of the way to the last received position a guest's copy covers this frame.</summary>
        public static float Blend(float dt) => dt <= 0f ? 0f : Math.Min(1f, 1f - (float)Math.Exp(-SmoothRate * dt));

        /// <summary>Next host-side tornado id: positive and never zero.</summary>
        public static int NextId(int last) => last >= int.MaxValue - 1 ? 1 : last + 1;
    }
}

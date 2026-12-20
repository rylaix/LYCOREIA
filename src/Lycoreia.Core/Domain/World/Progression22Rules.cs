// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;

namespace Lycoreia.World
{
    /// <summary>Tarr, feral and damage values of a game; the three per-save switches that change what the simulation does.</summary>
    public readonly struct GameSettingsValues
    {
        public readonly bool Tarr, Feral; public readonly float Damage;
        public GameSettingsValues(bool tarr, bool feral, float damage) { Tarr = tarr; Feral = feral; Damage = damage; }
        public bool Same(GameSettingsValues o) => Tarr == o.Tarr && Feral == o.Feral && Math.Abs(Damage - o.Damage) < 0.0001f;
    }

    /// <summary>Host values a guest has to follow while connected, and the guest's own values to put back afterwards.</summary>
    public sealed class GameSettingsMirror
    {
        public bool HostKnown { get; private set; }
        public GameSettingsValues Host { get; private set; }
        public bool HasOriginal { get; private set; }
        public GameSettingsValues Original { get; private set; }

        public static bool Valid(float damage) => !float.IsNaN(damage) && !float.IsInfinity(damage) && damage >= 0f && damage <= 100f;
        public bool SetHost(GameSettingsValues v) { if (!Valid(v.Damage)) return false; Host = v; HostKnown = true; return true; }
        /// <summary>Keeps the first values seen while joined; later reads would be our own overrides.</summary>
        public void RememberOriginal(GameSettingsValues v) { if (HasOriginal) return; Original = v; HasOriginal = true; }
        /// <summary>The seat has to write the host's values now.</summary>
        public bool NeedsWrite(GameSettingsValues current) => HostKnown && !Host.Same(current);
        public void Reset() { HostKnown = false; HasOriginal = false; }
        public void ForgetHost() { HostKnown = false; }
    }

    /// <summary>The last progress value each seat has published per reward cost item, so repeated sets of the same value stay silent.</summary>
    public sealed class RewardProgressLedger
    {
        public const int MaxCount = 100_000;
        readonly Dictionary<(string reward, string item), int> _known = new Dictionary<(string, string), int>();
        public static bool Valid(string reward, string item, int count) =>
            !string.IsNullOrEmpty(reward) && reward.Length <= 128 && !string.IsNullOrEmpty(item) && item.Length <= 128 && count >= 0 && count <= MaxCount;
        /// <summary>True when the value differs from the last one noted (an item never noted counts as different).</summary>
        public bool Note(string reward, string item, int count)
        {
            if (_known.TryGetValue((reward, item), out var cur) && cur == count) return false;
            _known[(reward, item)] = count; return true;
        }
        public void NoteCleared(string reward)
        {
            var drop = new List<(string, string)>();
            foreach (var k in _known.Keys) if (k.reward == reward) drop.Add(k);
            foreach (var k in drop) _known.Remove(k);
        }
        public int Count => _known.Count;
        public void Clear() => _known.Clear();
    }

    /// <summary>Event keys learned at run time: raised by game code that holds world progress, so every seat has to see them.</summary>
    public sealed class SharedEventKeys
    {
        readonly HashSet<string> _learned = new HashSet<string>(StringComparer.Ordinal);
        public bool Learn(string key) => !string.IsNullOrEmpty(key) && key.Length <= 256 && _learned.Add(key);
        public bool Contains(string key) => key != null && _learned.Contains(key);
        public int Count => _learned.Count;
        /// <summary>A raise travels when its key is on the fixed list, was learned earlier, or comes from a raiser that holds shared progress.</summary>
        public static bool ShouldPublish(bool fixedList, bool learned, bool sharedRaiser) => fixedList || learned || sharedRaiser;
    }

    public static class RanchPaletteRules
    {
        public static bool Valid(string target, string palette) => !string.IsNullOrEmpty(target) && target.Length <= 128 && !string.IsNullOrEmpty(palette) && palette.Length <= 128;
        /// <summary>Vac palettes belong to the player (NetworkVacPaletteManager); every other target is a ranch-wide look.</summary>
        public static bool IsShared(bool vacTarget) => !vacTarget;
    }

    /// <summary>Reference ids already discovered or known, to keep a relay from echoing.</summary>
    public sealed class DiscoveryLedger
    {
        readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        public static bool Valid(string id) => !string.IsNullOrEmpty(id) && id.Length <= 128;
        public bool Add(string id) => Valid(id) && _seen.Add(id);
        public bool Has(string id) => id != null && _seen.Contains(id);
        public int Count => _seen.Count;
        public void Clear() => _seen.Clear();
    }
}

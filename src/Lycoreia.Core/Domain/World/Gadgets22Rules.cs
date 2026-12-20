// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;

namespace Lycoreia.World
{
    public static class GadgetTriggerRules
    {
        /// <summary>True when this seat runs the native gadget trigger or timer. Single player always does; online only the host.</summary>
        public static bool MayAct(bool networkActive, bool isHost) => !networkActive || isHost;
    }

    /// <summary>Wire keys of the storages the gadget replicator mirrors.</summary>
    public static class AmmoKeys
    {
        public static string Gadget(long id) => "g:" + id;
        public static string Canister(string id) => "s:" + id;
        public static bool IsGadget(string key, out long id)
        {
            id = 0; return key != null && key.Length > 2 && key[0] == 'g' && key[1] == ':' && long.TryParse(key.Substring(2), out id) && id > 0;
        }
        public static bool IsCanister(string key, out string id)
        {
            id = null; if (key == null || key.Length <= 2 || key[0] != 's' || key[1] != ':') return false; id = key.Substring(2); return true;
        }
    }

    /// <summary>One decorizer count change of a guest relative to the host state it last applied.</summary>
    public struct DecorizerChange { public int Type, Delta; }

    public static class DecorizerLedger
    {
        /// <summary>Guest: the per-type count changes since the baseline.</summary>
        public static List<DecorizerChange> Diff(IReadOnlyDictionary<int, int> baseline, IReadOnlyDictionary<int, int> current)
        {
            var list = new List<DecorizerChange>();
            foreach (var kv in current) { baseline.TryGetValue(kv.Key, out int b); if (kv.Value != b) list.Add(new DecorizerChange { Type = kv.Key, Delta = kv.Value - b }); }
            foreach (var kv in baseline) if (!current.ContainsKey(kv.Key) && kv.Value != 0) list.Add(new DecorizerChange { Type = kv.Key, Delta = -kv.Value });
            return list;
        }

        /// <summary>Guest: settings (key to selected type id) that differ from the baseline.</summary>
        public static List<KeyValuePair<string, int>> SettingDiff(IReadOnlyDictionary<string, int> baseline, IReadOnlyDictionary<string, int> current)
        {
            var list = new List<KeyValuePair<string, int>>();
            foreach (var kv in current) if (!baseline.TryGetValue(kv.Key, out int b) || b != kv.Value) list.Add(kv);
            return list;
        }

        /// <summary>Host: how many items a guest's change can really add or remove (never below zero).</summary>
        public static int Clamp(int have, int delta) => delta >= 0 ? delta : -Math.Min(have, -delta);

        public static bool Same(IReadOnlyDictionary<int, int> a, IReadOnlyDictionary<int, int> b, IReadOnlyDictionary<string, int> sa, IReadOnlyDictionary<string, int> sb)
        {
            if (a == null || b == null || sa == null || sb == null || a.Count != b.Count || sa.Count != sb.Count) return false;
            foreach (var kv in a) if (!b.TryGetValue(kv.Key, out int v) || v != kv.Value) return false;
            foreach (var kv in sa) if (!sb.TryGetValue(kv.Key, out int v) || v != kv.Value) return false;
            return true;
        }

        public static bool Valid(int type, int delta) => type > 0 && delta != 0 && Math.Abs((long)delta) <= 100000;
    }

    /// <summary>Bait, snared gordo and eaten counts of one snare (type ids, 0 = none).</summary>
    public struct SnareValues : IEquatable<SnareValues>
    {
        public int Bait, Gordo, Eaten, Target; public int[] Fashions;
        public bool Equals(SnareValues o)
        {
            if (Bait != o.Bait || Gordo != o.Gordo || Eaten != o.Eaten || Target != o.Target) return false;
            var a = Fashions ?? Array.Empty<int>(); var b = o.Fashions ?? Array.Empty<int>();
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        public override string ToString() => $"bait={Bait}; gordo={Gordo}; eaten={Eaten}/{Target}";
    }

    [Flags] public enum SnareParts { None = 0, Gordo = 1, Bait = 2, Counts = 4, Fashions = 8 }

    public static class SnareRules
    {
        /// <summary>Native snare completion includes reward spawning and destruction, so it remains on the host.</summary>
        public static bool MayRunNativeBurstCoroutine(bool networkActive, bool isHost, bool hostSharesScene, bool hasSnareModel, bool applying)
        {
            if (!networkActive || applying) return true;
            return hasSnareModel && isHost;
        }

        /// <summary>What a guest has to change to match the host's snare. A baited snare takes no gordo and a gordo clears the bait, so the bait is only written while no gordo is snared.</summary>
        public static SnareParts Plan(in SnareValues have, in SnareValues want)
        {
            var p = SnareParts.None;
            if (have.Gordo != want.Gordo) p |= SnareParts.Gordo;
            else if (want.Gordo == 0 && have.Bait != want.Bait) p |= SnareParts.Bait;
            if (have.Eaten != want.Eaten || have.Target != want.Target) p |= SnareParts.Counts;
            var a = have.Fashions ?? Array.Empty<int>(); var b = want.Fashions ?? Array.Empty<int>(); bool same = a.Length == b.Length;
            for (int i = 0; same && i < a.Length; i++) same = a[i] == b[i];
            if (!same) p |= SnareParts.Fashions;
            return p;
        }
    }

    public static class GadgetTimerRules
    {
        public const byte Echo = 0, Sprinkle = 1, DecoSpawner = 2;

        /// <summary>Tolerance of a world-time value before it is worth sending again (seconds).</summary>
        public const double Epsilon = 0.5;

        public static bool Differs(double a, double b) => !(Math.Abs(a - b) < Epsilon) && !(double.IsNaN(a) && double.IsNaN(b));
        public static bool Valid(byte kind, string key) => kind <= DecoSpawner && (kind == DecoSpawner || !string.IsNullOrEmpty(key));
        public static string Key(byte kind, string key) => kind + "|" + (key ?? "");
    }

    public static class StackRules
    {
        public static bool Valid(long parent, long child) => parent > 0 && child > 0 && parent != child;
    }
}

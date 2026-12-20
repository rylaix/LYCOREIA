// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;

namespace Lycoreia.Tests
{
    static class Actors22Tests
    {
        static byte[] Write(Msg m) { var w = new NetWriter(); m.Describe(new Codec(w)); return w.Span.ToArray(); }

        public static void Register()
        {
            T.Test("actors22/tarr growth key is stable and position sensitive", () =>
            {
                T.Eq(TarrGrowthRules.Key("TarrGrowth", 10.5f, 2f, -30.25f), TarrGrowthRules.Key("TarrGrowth", 10.5f, 2f, -30.25f));
                T.True(TarrGrowthRules.Key("TarrGrowth", 10.5f, 2f, -30.25f) != TarrGrowthRules.Key("TarrGrowth", 10.5f, 2f, -30.5f), "position");
                T.True(TarrGrowthRules.Key("TarrGrowth", 1f, 2f, 3f) != TarrGrowthRules.Key("TarrGrowthB", 1f, 2f, 3f), "name");
                T.Eq(TarrGrowthRules.Key("A", 1.001f, 0f, 0f), TarrGrowthRules.Key("A", 1.004f, 0f, 0f), "sub-centimetre noise");
            });
            T.Test("actors22/tarr growth phases and host-only simulation", () =>
            {
                T.True(TarrGrowthRules.MaySimulate(true)); T.False(TarrGrowthRules.MaySimulate(false));
                T.Eq(GrowthPhase.Growing, TarrGrowthRules.PhaseOf(0, 50));
                T.Eq(GrowthPhase.Growing, TarrGrowthRules.PhaseOf(49.9, 50));
                T.Eq(GrowthPhase.Bursting, TarrGrowthRules.PhaseOf(50, 50));
                T.Eq(GrowthPhase.Burst, TarrGrowthRules.PhaseOf(TarrGrowthRules.BurstCode, 50));
                T.Eq(GrowthPhase.Cleared, TarrGrowthRules.PhaseOf(TarrGrowthRules.ClearedCode, 50));
                T.Eq(GrowthPhase.Growing, TarrGrowthRules.PhaseOf(5, 0), "no explode count never bursts");
            });
            T.Test("actors22/tarr growth send cadence", () =>
            {
                T.True(TarrGrowthRules.ShouldSend(false, 0, 3, 50, 100, 0), "first look");
                T.False(TarrGrowthRules.ShouldSend(true, 3, 3, 50, 101, 100), "unchanged, not refresh time");
                T.True(TarrGrowthRules.ShouldSend(true, 3, 3, 50, 111, 100), "refresh");
                T.False(TarrGrowthRules.ShouldSend(true, 3, 4, 50, 100.2, 100), "growth is limited to twice a second");
                T.True(TarrGrowthRules.ShouldSend(true, 3, 4, 50, 100.6, 100));
                T.True(TarrGrowthRules.ShouldSend(true, 49, 50, 50, 100.01, 100), "reaching the explode count is sent at once");
                T.True(TarrGrowthRules.ShouldSend(true, 50, TarrGrowthRules.BurstCode, 50, 100.01, 100), "burst is sent at once");
            });
            T.Test("actors22/tarr growth state ordering", () =>
            {
                T.True(TarrGrowthRules.Accept(false, 0, 1));
                T.True(TarrGrowthRules.Accept(true, 5, 6));
                T.False(TarrGrowthRules.Accept(true, 5, 5));
                T.False(TarrGrowthRules.Accept(true, 5, 4));
                T.True(TarrGrowthRules.Accept(true, 65535, 2), "wraparound");
            });
            T.Test("actors22/feral announce and apply rules", () =>
            {
                T.False(FeralRules.ShouldAnnounce(false, false, false), "a slime never seen feral stays silent");
                T.True(FeralRules.ShouldAnnounce(false, false, true), "first feral look");
                T.False(FeralRules.ShouldAnnounce(true, true, true));
                T.True(FeralRules.ShouldAnnounce(true, true, false), "cured");
                T.True(FeralRules.ShouldAnnounce(true, false, true), "feral again");
                T.True(FeralRules.NeedsApply(true, true, false));
                T.True(FeralRules.NeedsApply(true, false, true));
                T.False(FeralRules.NeedsApply(true, true, true));
                T.False(FeralRules.NeedsApply(false, true, false), "no owner state yet: leave the slime alone");
                T.True(FeralRules.Valid(5)); T.False(FeralRules.Valid(0));
            });
            T.Test("actors22/replica spawn marker expires with its frame", () =>
            {
                T.True(ReplicaSpawnRules.ActionActive(true, 10, 10));
                T.False(ReplicaSpawnRules.ActionActive(true, 10, 11), "a marker left by a native error does not outlive the frame");
                T.False(ReplicaSpawnRules.ActionActive(false, 10, 10));
                T.True(ReplicaSpawnRules.ShouldDrop(true, false)); T.True(ReplicaSpawnRules.ShouldDrop(false, true));
                T.False(ReplicaSpawnRules.ShouldDrop(false, false), "player and owned spawns are never dropped");
            });
            T.Test("actors22/timed flag cache", () =>
            {
                var cache = new TimedFlagCache(1.0); int calls = 0; bool v = true;
                bool Get(double now) => cache.Get(7, now, () => { calls++; return v; });
                T.True(Get(10)); v = false;
                T.True(Get(10.5), "still cached"); T.Eq(1, calls);
                T.False(Get(11.1), "expired"); T.Eq(2, calls);
                T.False(Get(5), "a clock that went backwards recomputes"); T.Eq(3, calls);
            });
            T.Test("actors22/messages round trip", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                T.Eq((ushort)290, reg.Get(typeof(TarrGrowthState)).Id);
                T.Eq((ushort)291, reg.Get(typeof(FeralStates)).Id);
                var t = new TarrGrowthState { Key = 0xDEADBEEF, Seq = 65530, Eaten = 41.25 };
                var tb = Write(t); var t2 = new TarrGrowthState(); t2.Describe(new Codec(NetReader.Rent(tb, 0, tb.Length)));
                T.Eq(t.Key, t2.Key); T.Eq(t.Seq, t2.Seq); T.Eq(t.Eaten, t2.Eaten);
                var f = new FeralStates();
                for (int i = 0; i < FeralRules.MaxPerMessage; i++) f.States.Add(new FeralState { ActorId = 200_000_000L + i, Seq = (ushort)(65000 + i), Feral = i % 2 == 0 });
                var fb = Write(f); T.True(fb.Length < 1100, "a full batch fits one datagram: " + fb.Length);
                var f2 = new FeralStates(); f2.Describe(new Codec(NetReader.Rent(fb, 0, fb.Length)));
                T.Eq(f.States.Count, f2.States.Count);
                for (int i = 0; i < f.States.Count; i++) { T.Eq(f.States[i].ActorId, f2.States[i].ActorId); T.Eq(f.States[i].Seq, f2.States[i].Seq); T.Eq(f.States[i].Feral, f2.States[i].Feral); }
            });
        }
    }
}

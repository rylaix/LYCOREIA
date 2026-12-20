// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;

namespace Lycoreia.Tests
{
    static class Events22Tests
    {
        static T RoundTrip<T>(T m) where T : Msg, new()
        {
            var w = new NetWriter(); m.Describe(new Codec(w)); var bytes = w.Span.ToArray();
            var back = new T(); back.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length)));
            return back;
        }

        public static void Register()
        {
            T.Test("events22/area is occupied while any player is in it", () =>
            {
                var a = new AreaMembership();
                T.True(a.Set("host", "ruins", true), "first player occupies it");
                T.False(a.Set("guest", "ruins", true), "a second player changes nothing");
                T.False(a.Set("host", "ruins", false), "the guest is still inside");
                T.True(a.Occupied("ruins"));
                T.True(a.Set("guest", "ruins", false), "the last one leaves");
                T.False(a.Occupied("ruins"));
                T.False(a.Set("guest", "ruins", false), "leaving twice changes nothing");
            });
            T.Test("events22/a player that leaves the session frees only their own areas", () =>
            {
                var a = new AreaMembership();
                a.Set("host", "cave", true); a.Set("guest", "cave", true); a.Set("guest", "lake", true);
                var freed = a.Drop("guest");
                T.Eq(1, freed.Count); T.Eq("lake", freed[0]);
                T.True(a.Occupied("cave")); T.False(a.Occupied("lake"));
                T.Eq(0, a.Drop("nobody").Count);
                T.Eq(1, a.Active().Count);
            });
            T.Test("events22/aurora window follows AuroraObject.Setup", () =>
            {
                T.True(AuroraWindowRules.Normalize(20f, 30f, out var s, out var e, out var st));
                T.Eq(20f, s); T.Eq(30f, e); T.Eq(AuroraWindowRules.On, st);
                T.True(AuroraWindowRules.Normalize(30f, 20f, out s, out e, out st));
                T.Eq(20f, s); T.Eq(30f, e); T.Eq(AuroraWindowRules.Off, st);
                T.False(AuroraWindowRules.Normalize(5f, 5f, out _, out _, out _), "equal hours are refused by the game");
                T.True(AuroraWindowRules.Valid(1f, 2f, AuroraWindowRules.Off));
                T.False(AuroraWindowRules.Valid(2f, 1f, AuroraWindowRules.On));
                T.False(AuroraWindowRules.Valid(1f, 2f, AuroraWindowRules.Transitioning), "a window is stored as ON or OFF");
                T.False(AuroraWindowRules.Valid(float.NaN, 2f, AuroraWindowRules.On));
            });
            T.Test("events22/phase site plan pairs surplus with missing sites", () =>
            {
                var plan = PhaseSiteRules.Plan(new[] { "b", "a", "c" }, new[] { "c", "x", "y", "z" });
                T.Eq(2, plan.Moves.Count); T.Eq(("a", "x"), plan.Moves[0]); T.Eq(("b", "y"), plan.Moves[1]);
                T.Eq(0, plan.Clears.Count); T.Eq(1, plan.Places.Count); T.Eq("z", plan.Places[0]);
                var shrink = PhaseSiteRules.Plan(new[] { "a", "b", "c" }, new[] { "b" });
                T.Eq(0, shrink.Moves.Count); T.Eq(2, shrink.Clears.Count);
                T.True(PhaseSiteRules.Plan(new[] { "a" }, new[] { "a" }).Empty, "equal sets need nothing");
                T.True(PhaseSiteRules.Plan(null, null).Empty);
            });
            T.Test("events22/shuffle bag state checks", () =>
            {
                T.True(ShuffleBagRules.Valid(0, 0, 5)); T.True(ShuffleBagRules.Valid(4, 4, 5));
                T.False(ShuffleBagRules.Valid(5, 0, 5), "draw counter past the bag");
                T.False(ShuffleBagRules.Valid(0, 5, 5), "radiant draw past the bag");
                T.False(ShuffleBagRules.Valid(0, 0, 0), "empty bag"); T.False(ShuffleBagRules.Valid(-1, 0, 5));
                T.False(ShuffleBagRules.Valid(0, 0, ShuffleBagRules.MaxSize + 1));
            });
            T.Test("events22/tornado motion", () =>
            {
                T.False(TornadoMotion.WorthSending(0.001f, 0.2f)); T.True(TornadoMotion.WorthSending(1f, 0f)); T.True(TornadoMotion.WorthSending(0f, 5f));
                T.Eq(0f, TornadoMotion.Blend(0f)); T.True(TornadoMotion.Blend(0.016f) > 0f && TornadoMotion.Blend(0.016f) < TornadoMotion.Blend(0.1f));
                T.True(TornadoMotion.Blend(100f) <= 1f);
                T.Eq(1, TornadoMotion.NextId(0)); T.Eq(8, TornadoMotion.NextId(7)); T.Eq(1, TornadoMotion.NextId(int.MaxValue - 1));
            });
            T.Test("events22/radiant model digest changes with every field", () =>
            {
                var m = new RadiantModelState { LastCollected = 5, SanctuaryBoost = true };
                m.Collected.Add(new RadiantCountEntry { Type = 3, Count = 2 }); m.Lost.Add(new RadiantLostEntry { Type = 3, Time = 9 }); m.Bags.Add(new RadiantBagEntry { Type = 3, Current = 1, SpawnIndex = 2, Size = 6 });
                int h = RadiantStateRules.Hash(m);
                T.Eq(h, RadiantStateRules.Hash(RadiantStateRules.Copy(m)), "a copy digests the same");
                var c = RadiantStateRules.Copy(m); c.Bags[0] = new RadiantBagEntry { Type = 3, Current = 2, SpawnIndex = 2, Size = 6 };
                T.True(h != RadiantStateRules.Hash(c), "bag position");
                c = RadiantStateRules.Copy(m); c.Lost.Clear(); T.True(h != RadiantStateRules.Hash(c), "lost queue");
                c = RadiantStateRules.Copy(m); c.Collected[0] = new RadiantCountEntry { Type = 3, Count = 3 }; T.True(h != RadiantStateRules.Hash(c), "collected count");
                c = RadiantStateRules.Copy(m); c.LastCollected = 6; T.True(h != RadiantStateRules.Hash(c), "last collected time");
            });
            T.Test("events22/messages round trip", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                foreach (var t in new[] { typeof(RadiantEvent), typeof(RadiantModelState), typeof(CaretakerPick), typeof(PhaseSiteMove), typeof(PhaseSiteState), typeof(AuroraWindows), typeof(AreaPresence), typeof(AreaStates) })
                    T.True(reg.Get(t).Id >= 300 && reg.Get(t).Id <= 319, t.Name + " id in the 2.2 range");
                var ev = RoundTrip(new RadiantEvent { Kind = RadiantEventKind.Lost, Type = 12, Time = 99.5, IsLargo = true, Count = 3, Current = 1, SpawnIndex = 2, Size = 7 });
                T.Eq(RadiantEventKind.Lost, ev.Kind); T.Eq(12, ev.Type); T.Eq(99.5, ev.Time); T.True(ev.IsLargo); T.Eq(3, ev.Count); T.Eq(7, ev.Size);
                var st = new RadiantModelState { LastCollected = 1.5, LastLostRespawned = 2.5, SanctuaryBoost = true };
                st.Collected.Add(new RadiantCountEntry { Type = 4, Count = 9 }); st.Lost.Add(new RadiantLostEntry { Type = 5, Time = 3 }); st.Bags.Add(new RadiantBagEntry { Type = 6, Current = 1, SpawnIndex = 2, Size = 3 });
                var sb = RoundTrip(st);
                T.Eq(RadiantStateRules.Hash(st), RadiantStateRules.Hash(sb)); T.True(sb.SanctuaryBoost);
                var cp = new CaretakerPick { SpawnerId = "s1", PoseId = "p1", ModelSpawnerId = "ms", ModelPoseId = "mp", ExpireTime = 12.25, FirstSpawn = true };
                cp.PoseCounts.Add(new IdCount { Id = "p1", Count = 2 });
                var cb = RoundTrip(cp);
                T.Eq("s1", cb.SpawnerId); T.Eq("mp", cb.ModelPoseId); T.Eq(12.25, cb.ExpireTime); T.True(cb.FirstSpawn); T.False(cb.SecondSpawn); T.Eq(1, cb.PoseCounts.Count);
                var au = new AuroraWindows(); au.Windows.Add(new AuroraWindow { Group = 1, Index = 2, Start = 3.5f, End = 4.5f, State = 2 });
                var ab = RoundTrip(au); T.Eq(1, ab.Windows.Count); T.Eq(2, ab.Windows[0].Index); T.Eq(4.5f, ab.Windows[0].End); T.Eq((byte)2, ab.Windows[0].State);
                var torn = RoundTrip(new TornadoSpawn { Kind = 1, TornadoId = 77, Source = "Tornado", Position = new Vec3(1, 2, 3), Rotation = new Quat(0, 0, 0, 1) });
                T.Eq((byte)1, torn.Kind); T.Eq(77, torn.TornadoId); T.Eq("Tornado", torn.Source); T.Eq(3f, torn.Position.Z);
                var ls = RoundTrip(new LightningStrike { Source = "LightningStrike", Position = new Vec3(4, 5, 6), Rotation = new Quat(0, 0, 0, 1) });
                T.Eq("LightningStrike", ls.Source); T.Eq(5f, ls.Position.Y);
                var ar = RoundTrip(new AreaStates { Full = true, Areas = { new IdFlag { Id = "area", Flag = true } } });
                T.True(ar.Full); T.Eq("area", ar.Areas[0].Id); T.True(ar.Areas[0].Flag);
                T.Eq("x", RoundTrip(new PhaseSiteMove { Source = "x", Target = "y" }).Source);
                T.Eq(2, RoundTrip(new PhaseSiteState { Occupied = { "a", "b" } }).Occupied.Count);
                T.True(RoundTrip(new AreaPresence { Area = "q", Inside = true }).Inside);
            });
        }
    }
}

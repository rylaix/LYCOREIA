// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;

namespace Lycoreia.Tests
{
    static class Gadgets22Tests
    {
        public static void Register()
        {
            T.Test("gadgets22/trigger gadgets run on the host only online", () =>
            {
                T.True(GadgetTriggerRules.MayAct(false, false), "single player");
                T.True(GadgetTriggerRules.MayAct(true, true), "host");
                T.False(GadgetTriggerRules.MayAct(true, false), "guest");
            });
            T.Test("gadgets22/storage keys", () =>
            {
                T.Eq("g:42", AmmoKeys.Gadget(42));
                T.True(AmmoKeys.IsGadget("g:42", out long id) && id == 42);
                T.False(AmmoKeys.IsGadget("g:0", out _)); T.False(AmmoKeys.IsGadget("g:x", out _)); T.False(AmmoKeys.IsGadget("s:5", out _)); T.False(AmmoKeys.IsGadget(null, out _));
                T.True(AmmoKeys.IsCanister(AmmoKeys.Canister("canister-3"), out var cid) && cid == "canister-3");
                T.False(AmmoKeys.IsCanister("g:1", out _)); T.False(AmmoKeys.IsCanister("s:", out _));
            });
            T.Test("gadgets22/decorizer diff lists deposits and removals", () =>
            {
                var baseline = new Dictionary<int, int> { [1] = 3, [2] = 1 };
                var current = new Dictionary<int, int> { [1] = 5, [3] = 2 };
                var d = DecorizerLedger.Diff(baseline, current);
                T.Eq(3, d.Count);
                T.True(d.Exists(x => x.Type == 1 && x.Delta == 2), "more of type 1");
                T.True(d.Exists(x => x.Type == 3 && x.Delta == 2), "new type 3");
                T.True(d.Exists(x => x.Type == 2 && x.Delta == -1), "type 2 removed");
                T.Eq(0, DecorizerLedger.Diff(baseline, new Dictionary<int, int>(baseline)).Count);
            });
            T.Test("gadgets22/decorizer settings and host clamp", () =>
            {
                var b = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }; var c = new Dictionary<string, int> { ["a"] = 1, ["b"] = 9, ["c"] = 4 };
                var d = DecorizerLedger.SettingDiff(b, c);
                T.Eq(2, d.Count); T.True(d.Exists(x => x.Key == "b" && x.Value == 9) && d.Exists(x => x.Key == "c" && x.Value == 4));
                T.Eq(3, DecorizerLedger.Clamp(10, 3)); T.Eq(-2, DecorizerLedger.Clamp(2, -5)); T.Eq(0, DecorizerLedger.Clamp(0, -1));
                T.True(DecorizerLedger.Valid(1, -4)); T.False(DecorizerLedger.Valid(0, 1)); T.False(DecorizerLedger.Valid(1, 0)); T.False(DecorizerLedger.Valid(1, 1_000_000));
                T.True(DecorizerLedger.Same(new Dictionary<int, int> { [1] = 2 }, new Dictionary<int, int> { [1] = 2 }, b, new Dictionary<string, int>(b)));
                T.False(DecorizerLedger.Same(new Dictionary<int, int> { [1] = 2 }, new Dictionary<int, int> { [1] = 3 }, b, b));
                T.False(DecorizerLedger.Same(null, new Dictionary<int, int>(), b, b));
            });
            T.Test("gadgets22/snare plan writes only what differs", () =>
            {
                T.True(SnareRules.MayRunNativeBurstCoroutine(false, false, false, false, false), "single player native completion");
                T.True(SnareRules.MayRunNativeBurstCoroutine(true, true, true, true, false), "host completes shared snare gordo");
                T.False(SnareRules.MayRunNativeBurstCoroutine(true, false, true, true, false), "guest leaves shared completion to host");
                T.False(SnareRules.MayRunNativeBurstCoroutine(true, false, false, true, false), "guest cannot run host reward and destroy side effects");
                T.False(SnareRules.MayRunNativeBurstCoroutine(true, false, false, false, false), "regular gordo completion stays in the host ledger");
                T.True(SnareRules.MayRunNativeBurstCoroutine(true, false, true, false, true), "replicated completion can enter native apply");
                var none = new SnareValues { Fashions = new int[0] };
                T.Eq(SnareParts.None, SnareRules.Plan(none, none));
                var baited = new SnareValues { Bait = 7, Fashions = new int[0] };
                T.Eq(SnareParts.Bait, SnareRules.Plan(none, baited));
                var snared = new SnareValues { Gordo = 9, Eaten = 1, Target = 5, Fashions = new[] { 3 } };
                var p = SnareRules.Plan(baited, snared);
                T.True((p & SnareParts.Gordo) != 0 && (p & SnareParts.Counts) != 0 && (p & SnareParts.Fashions) != 0, "gordo, counts and fashions");
                T.True((p & SnareParts.Bait) == 0, "the bait follows the gordo, it is not written separately");
                T.True(snared.Equals(new SnareValues { Gordo = 9, Eaten = 1, Target = 5, Fashions = new[] { 3 } }));
                T.False(snared.Equals(new SnareValues { Gordo = 9, Eaten = 1, Target = 5, Fashions = new[] { 4 } }));
            });
            T.Test("gadgets22/snare transform has a distinct host-authoritative wire message", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                T.Eq(327, reg.Get(typeof(SnareTransformState)).Id);
                var m = new SnareTransformState { GadgetId = 987, X = 15.5f, Y = 270, Z = 0 };
                var w = new NetWriter(); m.Describe(new Codec(w)); var bytes = w.Span.ToArray();
                var back = new SnareTransformState(); back.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length)));
                T.Eq(987L, back.GadgetId); T.Eq(15.5f, back.X); T.Eq(270f, back.Y); T.Eq(0f, back.Z);
            });
            T.Test("gadgets22/timer values and stack pairs", () =>
            {
                T.False(GadgetTimerRules.Differs(100, 100.2)); T.True(GadgetTimerRules.Differs(100, 101));
                T.False(GadgetTimerRules.Differs(double.NaN, double.NaN));
                T.True(GadgetTimerRules.Valid(GadgetTimerRules.Echo, "12")); T.False(GadgetTimerRules.Valid(GadgetTimerRules.Sprinkle, ""));
                T.True(GadgetTimerRules.Valid(GadgetTimerRules.DecoSpawner, "")); T.False(GadgetTimerRules.Valid(9, "x"));
                T.True(StackRules.Valid(1, 2)); T.False(StackRules.Valid(3, 3)); T.False(StackRules.Valid(0, 2));
            });
            T.Test("gadgets22/message ids stay in 320-339 and a full storage fits a datagram", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                foreach (var t in new[] { typeof(AmmoContainerState), typeof(AmmoContainerDelta), typeof(DecorizerState), typeof(DecorizerDelta), typeof(SnareState), typeof(GadgetTimerStates), typeof(GadgetStack), typeof(SnareTransformState) })
                { var id = reg.Get(t).Id; T.True(id >= 320 && id <= 339, t.Name + " id " + id); }
                var m = new AmmoContainerState { Key = AmmoKeys.Gadget(123456789012L) };
                for (int i = 0; i < 16; i++) m.Slots.Add(new SiloSlotWire { Type = 400 + i, Count = 200 });
                var w = new NetWriter(); m.Describe(new Codec(w)); var bytes = w.Span.ToArray();
                T.True(bytes.Length < 200, "size " + bytes.Length);
                var back = new AmmoContainerState(); back.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length)));
                T.Eq(m.Key, back.Key); T.Eq(16, back.Slots.Count); T.Eq(415, back.Slots[15].Type);
                var d = new DecorizerDelta { HasSetting = true, Key = "pedestal", Selected = 12, Type = 0, Delta = 0 };
                w = new NetWriter(); d.Describe(new Codec(w)); bytes = w.Span.ToArray();
                var db = new DecorizerDelta(); db.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length)));
                T.True(db.HasSetting); T.Eq("pedestal", db.Key); T.Eq(12, db.Selected);
            });
        }
    }
}

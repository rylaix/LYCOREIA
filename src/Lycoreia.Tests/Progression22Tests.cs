// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.World;

namespace Lycoreia.Tests
{
    static class Progression22Tests
    {
        static T RoundTrip<T>(T m) where T : Msg, new()
        {
            var w = new NetWriter(); m.Describe(new Codec(w)); var bytes = w.Span.ToArray();
            var back = new T(); back.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length))); return back;
        }

        public static void Register()
        {
            T.Test("progression22/game settings compare and validate", () =>
            {
                var a = new GameSettingsValues(true, false, 1f);
                T.True(a.Same(new GameSettingsValues(true, false, 1.00001f)), "float noise is not a change");
                T.False(a.Same(new GameSettingsValues(false, false, 1f)));
                T.False(a.Same(new GameSettingsValues(true, true, 1f)));
                T.False(a.Same(new GameSettingsValues(true, false, 2f)));
                T.True(GameSettingsMirror.Valid(0f) && GameSettingsMirror.Valid(10f));
                T.False(GameSettingsMirror.Valid(-1f)); T.False(GameSettingsMirror.Valid(float.NaN)); T.False(GameSettingsMirror.Valid(float.PositiveInfinity)); T.False(GameSettingsMirror.Valid(500f));
            });
            T.Test("progression22/guest follows the host and gets its own values back", () =>
            {
                var m = new GameSettingsMirror(); var own = new GameSettingsValues(false, true, 0.5f);
                T.False(m.NeedsWrite(own), "nothing to write before the host spoke");
                T.True(m.SetHost(new GameSettingsValues(true, true, 1f)));
                T.True(m.NeedsWrite(own));
                m.RememberOriginal(own); m.RememberOriginal(new GameSettingsValues(true, true, 1f));
                T.True(m.Original.Same(own), "the first value read is kept, never our own override");
                T.False(m.NeedsWrite(new GameSettingsValues(true, true, 1f)), "already equal");
                T.False(m.SetHost(new GameSettingsValues(true, true, float.NaN)), "invalid damage is refused");
                T.True(m.Host.Same(new GameSettingsValues(true, true, 1f)), "refusal keeps the last host values");
                m.Reset(); T.False(m.HostKnown); T.False(m.HasOriginal);
            });
            T.Test("progression22/reward ledger sends only changes", () =>
            {
                var l = new RewardProgressLedger();
                T.True(l.Note("track", "plort", 1), "first value");
                T.False(l.Note("track", "plort", 1), "same value again (the cost view model sets it twice)");
                T.True(l.Note("track", "plort", 2));
                T.True(l.Note("track", "other", 0), "a never-seen item counts as new even at zero");
                l.NoteCleared("track"); T.Eq(0, l.Count);
                T.True(l.Note("track", "plort", 2), "after a clear the same count is news again");
                T.True(RewardProgressLedger.Valid("track", "plort", 0)); T.False(RewardProgressLedger.Valid("", "plort", 0));
                T.False(RewardProgressLedger.Valid("track", "plort", -1)); T.False(RewardProgressLedger.Valid("track", "plort", RewardProgressLedger.MaxCount + 1));
            });
            T.Test("progression22/event keys travel from the list, after being learned, or from a shared raiser", () =>
            {
                T.True(SharedEventKeys.ShouldPublish(true, false, false));
                T.True(SharedEventKeys.ShouldPublish(false, true, false));
                T.True(SharedEventKeys.ShouldPublish(false, false, true));
                T.False(SharedEventKeys.ShouldPublish(false, false, false), "a per-player raise stays local");
                var k = new SharedEventKeys();
                T.True(k.Learn("conversationPlayed")); T.False(k.Learn("conversationPlayed"), "learned once"); T.True(k.Contains("conversationPlayed"));
                T.False(k.Learn("")); T.False(k.Learn(null)); T.False(k.Contains("jumped"));
            });
            T.Test("progression22/ranch palettes skip the vac target and bad ids", () =>
            {
                T.False(RanchPaletteRules.IsShared(true)); T.True(RanchPaletteRules.IsShared(false));
                T.True(RanchPaletteRules.Valid("house", "autumn")); T.False(RanchPaletteRules.Valid("", "autumn")); T.False(RanchPaletteRules.Valid("house", null));
            });
            T.Test("progression22/discovery ledger", () =>
            {
                var d = new DiscoveryLedger();
                T.True(d.Add("pink")); T.False(d.Add("pink")); T.True(d.Has("pink")); T.False(d.Add("")); T.Eq(1, d.Count);
                d.Clear(); T.False(d.Has("pink"));
            });
            T.Test("progression22/messages use ids 340-347 and round trip", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                T.Eq((ushort)340, reg.Get(typeof(GameSettingsState)).Id); T.Eq((ushort)341, reg.Get(typeof(RewardProgressChange)).Id);
                T.Eq((ushort)342, reg.Get(typeof(InitialRewardProgress)).Id); T.Eq((ushort)343, reg.Get(typeof(RewardGranted)).Id);
                T.Eq((ushort)344, reg.Get(typeof(SecretStyleDiscovered)).Id); T.Eq((ushort)345, reg.Get(typeof(InitialSecretStyles)).Id);
                T.Eq((ushort)346, reg.Get(typeof(RanchPaletteChange)).Id); T.Eq((ushort)347, reg.Get(typeof(InitialRanchPalettes)).Id);
                var s = RoundTrip(new GameSettingsState { Tarr = true, Feral = false, Damage = 0.25f });
                T.True(s.Tarr); T.False(s.Feral); T.Eq(0.25f, s.Damage);
                var p = RoundTrip(new RewardProgressChange { P = new RewardItemProgress { RewardId = "track1", ItemRef = "PlortPink", Count = 7 }, Clear = true });
                T.Eq("track1", p.P.RewardId); T.Eq("PlortPink", p.P.ItemRef); T.Eq(7, p.P.Count); T.True(p.Clear);
                var ir = new InitialRewardProgress(); ir.Items.Add(new RewardItemProgress { RewardId = "a", ItemRef = "b", Count = 3 }); ir.Items.Add(new RewardItemProgress { RewardId = "c", ItemRef = "d", Count = 0 });
                var irb = RoundTrip(ir); T.Eq(2, irb.Items.Count); T.Eq("d", irb.Items[1].ItemRef);
                T.Eq("track1", RoundTrip(new RewardGranted { RewardId = "track1" }).RewardId);
                T.Eq("SlimePink", RoundTrip(new SecretStyleDiscovered { SlimeRef = "SlimePink" }).SlimeRef);
                var ss = new InitialSecretStyles(); ss.Slimes.Add("x"); ss.Slimes.Add("y"); T.Eq(2, RoundTrip(ss).Slimes.Count);
                var rp = RoundTrip(new RanchPaletteChange { Choice = new RanchPaletteChoice { TargetRef = "house", PaletteRef = "autumn" } });
                T.Eq("house", rp.Choice.TargetRef); T.Eq("autumn", rp.Choice.PaletteRef);
                var ip = new InitialRanchPalettes(); ip.Items.Add(new RanchPaletteChoice { TargetRef = "t", PaletteRef = "p" }); T.Eq("p", RoundTrip(ip).Items[0].PaletteRef);
            });
        }
    }
}

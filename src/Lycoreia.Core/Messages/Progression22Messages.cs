// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Net;

namespace Lycoreia.Net.Messages
{
    /// <summary>The host's per-save gameplay switches. Sent in the join snapshot and again whenever the host changes one.</summary>
    [Msg(340, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.Important)]
    public sealed class GameSettingsState : Msg
    {
        public bool Tarr, Feral; public float Damage = 1f;
        public override void Describe(Codec c) { c.Flag(ref Tarr); c.Flag(ref Feral); c.F32(ref Damage); }
    }

    /// <summary>One cost item of a rewards kiosk track (reference ids, absolute count).</summary>
    public struct RewardItemProgress : IWire
    {
        public string RewardId, ItemRef; public int Count;
        public void Describe(Codec c) { c.Str(ref RewardId, 128); c.Str(ref ItemRef, 128); c.Var(ref Count); }
    }

    /// <summary>A progress change at the rewards kiosk: the absolute count of one cost item, or (Clear) the whole track's progress dropped.</summary>
    [Msg(341, Direction.Both, Delivery.ReliableOrdered, Lane.Economy)]
    public sealed class RewardProgressChange : Msg
    {
        public RewardItemProgress P; public bool Clear;
        public override void Describe(Codec c) { P.Describe(c); c.Flag(ref Clear); }
    }

    [Msg(342, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.Snapshot)]
    public sealed class InitialRewardProgress : ListMsg<RewardItemProgress> { }

    /// <summary>The host granted the track's current reward: guests move that track on without dispensing anything.</summary>
    [Msg(343, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.Economy)]
    public sealed class RewardGranted : Msg
    {
        public string RewardId = "";
        public override void Describe(Codec c) { c.Str(ref RewardId, 128); }
    }

    /// <summary>A secret slime style was discovered (slime definition reference id).</summary>
    [Msg(344, Direction.Both)]
    public sealed class SecretStyleDiscovered : Msg
    {
        public string SlimeRef = "";
        public override void Describe(Codec c) { c.Str(ref SlimeRef, 128); }
    }

    [Msg(345, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.Snapshot)]
    public sealed class InitialSecretStyles : Msg
    {
        public List<string> Slimes = new List<string>();
        public override void Describe(Codec c) { c.List(ref Slimes, Items.Str); }
    }

    public struct RanchPaletteChoice : IWire
    {
        public string TargetRef, PaletteRef;
        public void Describe(Codec c) { c.Str(ref TargetRef, 128); c.Str(ref PaletteRef, 128); }
    }

    /// <summary>The palette applied to one ranch target (house, plots, ...). Vac palettes are per player and never travel here.</summary>
    [Msg(346, Direction.Both)]
    public sealed class RanchPaletteChange : Msg
    {
        public RanchPaletteChoice Choice;
        public override void Describe(Codec c) { Choice.Describe(c); }
    }

    [Msg(347, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.Snapshot)]
    public sealed class InitialRanchPalettes : ListMsg<RanchPaletteChoice> { }
}

// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;

namespace Lycoreia.Net.Messages
{
    /// <summary>One host timer value of a gadget or director model (Kind: 0 echo net, 1 sprinkle canister, 2 deco spawner).</summary>
    public struct GadgetTimerEntry : IWire
    {
        public byte Kind; public string Key; public double A, B, C; public int N;
        public void Describe(Codec c) { c.U8(ref Kind); c.Str(ref Key, 256); c.F64(ref A); c.F64(ref B); c.F64(ref C); c.Var(ref N); }
    }

    /// <summary>The host's whole content of one gadget or canister storage (key "g:" + gadget id or "s:" + canister id); absolute.</summary>
    [Msg(320, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class AmmoContainerState : Msg
    {
        public string Key; public List<SiloSlotWire> Slots = new List<SiloSlotWire>();
        public override void Describe(Codec c) { c.Str(ref Key, 256); c.List(ref Slots, Items.Of<SiloSlotWire>(), 2); }
    }

    /// <summary>A guest changed one slot of a gadget storage locally; the host applies it and answers with AmmoContainerState.</summary>
    [Msg(321, Direction.GuestToHost, Delivery.ReliableOrdered, Lane.World)]
    public sealed class AmmoContainerDelta : Msg
    {
        public string Key; public int Slot, Type, Delta;
        public override void Describe(Codec c) { c.Str(ref Key, 256); c.Var(ref Slot); c.Var(ref Type); c.Var(ref Delta); }
    }

    /// <summary>The host's decorizer: stored counts (A = type id, B = count) and the selected type per setting key.</summary>
    [Msg(322, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class DecorizerState : Msg
    {
        public List<IntPair> Counts = new List<IntPair>(); public List<IdState> Settings = new List<IdState>();
        public override void Describe(Codec c) { c.List(ref Counts, Items.Of<IntPair>(), 2); c.List(ref Settings, Items.Of<IdState>(), 2); }
    }

    /// <summary>A guest deposited (Delta &gt; 0) or took out (Delta &lt; 0) decorizer items, or changed a setting (HasSetting).</summary>
    [Msg(323, Direction.GuestToHost, Delivery.ReliableOrdered, Lane.World)]
    public sealed class DecorizerDelta : Msg
    {
        public int Type, Delta, Selected; public string Key; public bool HasSetting;
        public override void Describe(Codec c) { c.Var(ref Type); c.Var(ref Delta); c.Bool(ref HasSetting); c.Var(ref Selected); c.Str(ref Key, 256); }
    }

    /// <summary>The host's snare: bait, snared gordo and its eaten counts. Type ids are 0 for none.</summary>
    [Msg(324, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class SnareState : Msg
    {
        public long GadgetId; public int Bait, Gordo, Eaten, Target; public List<IntPair> Fashions = new List<IntPair>();
        public override void Describe(Codec c) { c.Var(ref GadgetId); c.Var(ref Bait); c.Var(ref Gordo); c.Var(ref Eaten); c.Var(ref Target); c.List(ref Fashions, Items.Of<IntPair>(), 2); }
    }

    /// <summary>The host's current rotation of a snare gadget.</summary>
    [Msg(327, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class SnareTransformState : Msg
    {
        public long GadgetId; public float X, Y, Z;
        public override void Describe(Codec c) { c.Var(ref GadgetId); c.F32(ref X); c.F32(ref Y); c.F32(ref Z); }
    }

    /// <summary>Host timer values of the echo nets, sprinkle canisters and the sanctuary deco spawner.</summary>
    [Msg(325, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class GadgetTimerStates : Msg
    {
        public List<GadgetTimerEntry> Entries = new List<GadgetTimerEntry>();
        public override void Describe(Codec c) { c.List(ref Entries, Items.Of<GadgetTimerEntry>(), 4); }
    }

    /// <summary>A gadget was stacked on another one (the host relays a guest's message to the other guests).</summary>
    [Msg(326, Direction.Both, Delivery.ReliableOrdered, Lane.World)]
    public sealed class GadgetStack : Msg
    {
        public long Parent, Child;
        public override void Describe(Codec c) { c.Var(ref Parent); c.Var(ref Child); }
    }
}

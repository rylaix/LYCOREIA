// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;

namespace Lycoreia.Net.Messages
{
    /// <summary>
    /// Host -> guests: growth progress of one Grey Labyrinth Tarr growth. Only the host simulates it (timers, eating, spawns); guests show
    /// the scale and boss bar from this value. Eaten is the controller's eaten count; -1 = burst (explosion ran), -2 = cleared without
    /// an explosion. Key is a hash of the object's name and position, identical on every seat.
    /// </summary>
    [Msg(290, Direction.HostToGuest, Delivery.Reliable, Lane.ActorUpdate)]
    public sealed class TarrGrowthState : Msg
    {
        public uint Key; public ushort Seq; public double Eaten;
        public override void Describe(Codec c) { c.U32(ref Key); c.U16(ref Seq); c.F64(ref Eaten); }
    }

    /// <summary>One slime's feral flag on its owner, Seq counted per actor by the owner.</summary>
    public struct FeralState : IWire
    {
        public long ActorId; public ushort Seq; public bool Feral;
        public void Describe(Codec c) { c.Var(ref ActorId); c.U16(ref Seq); c.Bool(ref Feral); }
    }

    /// <summary>Owner -> host -> others: feral flag changes. Replicas show the owner's state; only the owner runs the feral rules.</summary>
    [Msg(291, Direction.Both, Delivery.Reliable, Lane.ActorUpdate)]
    public sealed class FeralStates : Msg
    {
        public List<FeralState> States = new List<FeralState>();
        public override void Describe(Codec c) { c.List(ref States, Items.Of<FeralState>(), 4); }
    }
}

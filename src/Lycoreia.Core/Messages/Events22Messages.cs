// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;

namespace Lycoreia.Net.Messages
{
    // ---------- radiant slimes (300-301)
    /// <summary>Guest -> host: something the guest's native radiant director did that the host's model has to learn about.</summary>
    public enum RadiantEventKind : byte { Collected = 0, Lost = 1, Dequeued = 2, Bag = 3 }

    [Msg(300, Direction.GuestToHost, Delivery.ReliableOrdered, Lane.World)]
    public sealed class RadiantEvent : Msg
    {
        /// <summary>Type: actor type id of the radiant base slime. Collected: Time. Lost: Time, IsLargo, Count. Bag: Current, SpawnIndex, Size.</summary>
        public RadiantEventKind Kind; public int Type; public double Time; public bool IsLargo; public int Count; public int Current, SpawnIndex, Size;
        public override void Describe(Codec c)
        {
            c.EnumByte(ref Kind); c.Var(ref Type); c.F64(ref Time); c.Flag(ref IsLargo); c.Var(ref Count);
            c.Var(ref Current); c.Var(ref SpawnIndex); c.Var(ref Size);
        }
    }

    public struct RadiantLostEntry : IWire { public int Type; public double Time; public void Describe(Codec c) { c.Var(ref Type); c.F64(ref Time); } }
    public struct RadiantBagEntry : IWire
    {
        public int Type, Current, SpawnIndex, Size;
        public void Describe(Codec c) { c.Var(ref Type); c.Var(ref Current); c.Var(ref SpawnIndex); c.Var(ref Size); }
    }
    public struct RadiantCountEntry : IWire { public int Type, Count; public void Describe(Codec c) { c.Var(ref Type); c.Var(ref Count); } }

    /// <summary>Host -> guests: the host's whole radiant model (collected counts, lost queue, shuffle bags). Also the join snapshot.</summary>
    [Msg(301, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class RadiantModelState : Msg
    {
        public double LastCollected, LastLostRespawned; public bool SanctuaryBoost;
        public List<RadiantCountEntry> Collected = new List<RadiantCountEntry>();
        public List<RadiantLostEntry> Lost = new List<RadiantLostEntry>();
        public List<RadiantBagEntry> Bags = new List<RadiantBagEntry>();
        public override void Describe(Codec c)
        {
            c.F64(ref LastCollected); c.F64(ref LastLostRespawned); c.Flag(ref SanctuaryBoost);
            c.List(ref Collected, Items.Of<RadiantCountEntry>(), 2);
            c.List(ref Lost, Items.Of<RadiantLostEntry>(), 9);
            c.List(ref Bags, Items.Of<RadiantBagEntry>(), 4);
        }
    }

    // ---------- caretaker (302)
    /// <summary>Host -> guests: where the caretaker stands now and in which pose, plus the model fields the game keeps for it.</summary>
    [Msg(302, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class CaretakerPick : Msg
    {
        public string SpawnerId, PoseId, ModelSpawnerId, ModelPoseId; public double ExpireTime; public bool FirstSpawn, SecondSpawn;
        public List<IdCount> PoseCounts = new List<IdCount>();
        public override void Describe(Codec c)
        {
            c.Str(ref SpawnerId, 256); c.Str(ref PoseId, 256); c.Str(ref ModelSpawnerId, 256); c.Str(ref ModelPoseId, 256);
            c.F64(ref ExpireTime); c.Flag(ref FirstSpawn); c.Flag(ref SecondSpawn);
            c.List(ref PoseCounts, Items.Of<IdCount>(), 2);
        }
    }

    // ---------- phase sites (303-304)
    /// <summary>Host -> guests: a phase object moved from one site to another (PhaseSiteDirector.Phase on the guest).</summary>
    [Msg(303, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class PhaseSiteMove : Msg
    {
        public string Source, Target;
        public override void Describe(Codec c) { c.Str(ref Source, 256); c.Str(ref Target, 256); }
    }

    /// <summary>Host -> guests: every occupied phase site (join snapshot, and a refresh after a guest's scene came up).</summary>
    [Msg(304, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class PhaseSiteState : Msg
    {
        public List<string> Occupied = new List<string>();
        public override void Describe(Codec c) { c.List(ref Occupied, Items.Str, 1); }
    }

    // ---------- aurora (305)
    public struct AuroraWindow : IWire
    {
        /// <summary>Group and Index locate the object in AuroraDirector.Groups[Group].AuroraObjects[Index]; State is the AuroraState inside the window.</summary>
        public int Group, Index; public float Start, End; public byte State;
        public void Describe(Codec c) { c.Var(ref Group); c.Var(ref Index); c.F32(ref Start); c.F32(ref End); c.U8(ref State); }
    }

    /// <summary>Host -> guests: the activity windows the host's aurora director rolled (each seat rolled its own at load).</summary>
    [Msg(305, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class AuroraWindows : Msg
    {
        public List<AuroraWindow> Windows = new List<AuroraWindow>();
        public override void Describe(Codec c) { c.List(ref Windows, Items.Of<AuroraWindow>(), 11); }
    }

    // ---------- area states (306-307)
    /// <summary>Guest -> host: the guest's own player entered or left an area.</summary>
    [Msg(306, Direction.GuestToHost, Delivery.ReliableOrdered, Lane.World)]
    public sealed class AreaPresence : Msg
    {
        public string Area; public bool Inside;
        public override void Describe(Codec c) { c.Str(ref Area, 128); c.Flag(ref Inside); }
    }

    /// <summary>Host -> guests: areas whose shared state changed (an area is occupied while any player is in it). Full list as the join snapshot.</summary>
    [Msg(307, Direction.HostToGuest, Delivery.ReliableOrdered, Lane.World)]
    public sealed class AreaStates : Msg
    {
        public bool Full; public List<IdFlag> Areas = new List<IdFlag>();
        public override void Describe(Codec c) { c.Flag(ref Full); c.List(ref Areas, Items.Of<IdFlag>(), 2); }
    }
}

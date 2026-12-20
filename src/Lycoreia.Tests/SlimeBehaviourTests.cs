// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;
using Lycoreia.Actors;
using Lycoreia.Net;
using Lycoreia.Net.Messages;

namespace Lycoreia.Tests
{
    static class SlimeBehaviourTests
    {
        public static void Register()
        {
            T.Test("slime-behaviour/sequence wraps around", () =>
            {
                T.True(SlimeBehaviourRules.SeqNewer(2, 1));
                T.False(SlimeBehaviourRules.SeqNewer(1, 1), "same seq is not newer");
                T.False(SlimeBehaviourRules.SeqNewer(1, 2));
                T.True(SlimeBehaviourRules.SeqNewer(3, 65530), "after wraparound");
                T.False(SlimeBehaviourRules.SeqNewer(65530, 3));
            });
            T.Test("slime-behaviour/accept only newer states from the same owner", () =>
            {
                T.True(SlimeBehaviourRules.Accept(false, null, 0, "H", 1), "first state");
                T.False(SlimeBehaviourRules.Accept(true, "H", 5, "H", 5), "refresh of the applied state is not applied again");
                T.False(SlimeBehaviourRules.Accept(true, "H", 5, "H", 4), "stale reliable arrival");
                T.True(SlimeBehaviourRules.Accept(true, "H", 5, "H", 6));
                T.True(SlimeBehaviourRules.Accept(true, "H", 50, "G1", 1), "a new owner starts its own sequence");
            });
            T.Test("slime-behaviour/validation and class hashes", () =>
            {
                T.True(SlimeBehaviourRules.Valid(10, 3, 1234));
                T.True(SlimeBehaviourRules.Valid(10, SlimeBehaviourRules.None, 0), "no behaviour");
                T.False(SlimeBehaviourRules.Valid(10, SlimeBehaviourRules.None, 7), "no behaviour carries no class");
                T.False(SlimeBehaviourRules.Valid(0, 1, 1), "actor id required");
                T.Eq(SlimeBehaviourRules.Hash("BoomSlimeExplode"), SlimeBehaviourRules.Hash("BoomSlimeExplode"));
                T.True(SlimeBehaviourRules.Hash("BoomSlimeExplode") != SlimeBehaviourRules.Hash("SaberSlimeRoar"));
                T.Eq(2166136261u, SlimeBehaviourRules.Hash(""), "FNV-1a offset basis");
                T.True(SlimeBehaviourRules.SyncedElsewhere("DervishSlimeSpin") && SlimeBehaviourRules.SyncedElsewhere("InitiateYawn") && SlimeBehaviourRules.SyncedElsewhere("TangleSpawnBud"));
                T.False(SlimeBehaviourRules.SyncedElsewhere("BoomSlimeExplode"));
            });
            T.Test("slime-behaviour/states message round trip", () =>
            {
                var reg = MessageRegistry.FromAssembly(typeof(Msg).Assembly);
                var info = reg.Get(typeof(SlimeBehaviourStates));
                T.Eq((ushort)70, info.Id);
                var m = new SlimeBehaviourStates();
                for (int i = 0; i < SlimeBehaviourRules.MaxPerMessage; i++)
                    m.States.Add(new SlimeBehaviourState { ActorId = 100_000_000L * 2 + i, Seq = (ushort)(65530 + i), Index = (byte)(i % 3 == 0 ? SlimeBehaviourRules.None : i), TypeHash = i % 3 == 0 ? 0 : 0xDEADBEEF });
                var w = new NetWriter(); m.Describe(new Codec(w)); var bytes = w.Span.ToArray();
                T.True(bytes.Length < 1100, "a full batch fits one datagram: " + bytes.Length);
                var back = new SlimeBehaviourStates(); back.Describe(new Codec(NetReader.Rent(bytes, 0, bytes.Length)));
                T.Eq(m.States.Count, back.States.Count);
                for (int i = 0; i < m.States.Count; i++)
                {
                    T.Eq(m.States[i].ActorId, back.States[i].ActorId); T.Eq(m.States[i].Seq, back.States[i].Seq);
                    T.Eq(m.States[i].Index, back.States[i].Index); T.Eq(m.States[i].TypeHash, back.States[i].TypeHash);
                }
            });
        }
    }
}

// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;

namespace Lycoreia.Actors
{
    public static class SlimeBehaviourRules
    {
        /// <summary>Index value for "no current subbehaviour".</summary>
        public const byte None = 255;
        public const int MaxPerMessage = 48;
        /// <summary>The owner re-sends an unchanged state this often (seconds), so a lost change or a late join settles.</summary>
        public const double RefreshSeconds = 5;
        /// <summary>A replica's plexer is kept this far from its next rethink while driven; when driving stops it thinks again by itself.</summary>
        public const double HoldRethinkSeconds = 2;

        /// <summary>Per-actor sequence with wraparound: a is newer than b.</summary>
        public static bool SeqNewer(ushort a, ushort b) => (short)(a - b) > 0;

        /// <summary>Take an incoming state unless the same owner already gave us this or a newer one.</summary>
        public static bool Accept(bool known, string storedOwner, ushort storedSeq, string owner, ushort seq)
            => !known || storedOwner != owner || SeqNewer(seq, storedSeq);

        public static bool Valid(long actorId, byte index, uint hash) => actorId > 0 && (index != None || hash == 0);

        /// <summary>FNV-1a of a class name; the same on every seat.</summary>
        public static uint Hash(string s)
        {
            uint h = 2166136261;
            if (s != null) foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return h;
        }

        /// <summary>Subbehaviours with their own sync (Dervish cyclone, Sloomber yawn) or owner-only spawning (Tangle bud): a replica never selects them here.</summary>
        static readonly HashSet<string> OwnSync = new HashSet<string> { "DervishSlimeSpin", "InitiateYawn", "TangleSpawnBud" };
        public static bool SyncedElsewhere(string className) => className != null && OwnSync.Contains(className);
    }
}

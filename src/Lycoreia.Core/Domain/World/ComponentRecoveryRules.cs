// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;

namespace Lycoreia.World
{
    /// <summary>
    /// Before 2.1.1-rc4 a Treasure Pod opened by a guest paid its upgrade component into that guest's copy only, so the host save keeps
    /// an open pod and no component. Each opened pod pays one component (TreasurePodUtil.AwardPrizesDefault) and only bought
    /// upgrade levels and gadget recipes spend them. For a component no gadget uses, owned + used by upgrade levels must be at least the
    /// number of opened pods that pay it; the difference is what went missing. Other sources (comm station gifts, the shop) only add to
    /// the owned side, so the shortfall can come out too small but never too large.
    /// </summary>
    public static class ComponentRecoveryRules
    {
        public static Dictionary<string, int> Missing(IReadOnlyDictionary<string, int> openedPods, Func<string, int> owned,
            Func<string, int> usedByUpgrades, Func<string, bool> usedByGadgets)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in openedPods)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0 || usedByGadgets(kv.Key)) continue;
                int missing = kv.Value - owned(kv.Key) - usedByUpgrades(kv.Key);
                if (missing > 0) result[kv.Key] = missing;
            }
            return result;
        }
    }
}

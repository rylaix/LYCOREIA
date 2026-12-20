// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace Lycoreia.Game.Hooks
{
    public static class SharedEventScope
    {
        [ThreadStatic] static int _depth;
        public static bool Active => _depth > 0;
        internal static void Enter() { _depth++; }
        internal static void Exit() { if (_depth > 0) _depth--; }
    }

    [HarmonyPatch]
    static class SharedEventRaisers
    {
        static readonly (string type, string method)[] Raisers =
        {
            ("Il2CppMonomiPark.SlimeRancher.UI.AccessDoor.AccessDoorUIActivator", "OnInteract"),
            ("Il2CppMonomiPark.SlimeRancher.UI.AccessDoor.AccessDoorUIActivator", "OnPurchaseMenuResult"),
            ("Il2CppMonomiPark.SlimeRancher.Cutscene.CutsceneTrigger", "OnBeforeCutscene"),
            ("Il2CppMonomiPark.SlimeRancher.Drone.DroneFuelDepositor", "OnTriggerEnter"),
            ("Il2Cpp.PlortDepositor", "OnTriggerEnter"),
            ("Il2CppMonomiPark.SlimeRancher.World.BossFightController", "ResetFight"),
            ("Il2CppMonomiPark.SlimeRancher.World.BossFightController", "TarrDestroyed"),
            ("Il2CppMonomiPark.SlimeRancher.World.BossFightController", "AddPoints"),
            ("Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation.FixedConversation", "RecordPlayed"),
            ("Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation.ConversationListProvider", "RecordPlayed"),
            ("Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation.RancherDefinition", "RecordPlayed"),
        };

        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var (type, method) in Raisers)
            {
                MethodBase m = null;
                try { var t = AccessTools.TypeByName(type); m = t != null ? AccessTools.DeclaredMethod(t, method) : null; } catch { }
                if (m != null) yield return m; else Log.Warn($"shared event raiser {type}.{method} not found in this game build");
            }
        }

        static void Prefix() { SharedEventScope.Enter(); }
        static Exception Finalizer(Exception __exception) { SharedEventScope.Exit(); return __exception; }
    }
}

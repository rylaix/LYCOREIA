// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
// Game-only game binary analysis 2026-11-30: SceneLoader.EnqueueLoadSceneGroup wraps its scene-group-loaded callbacks in try/catch and
// hands the caught exception to RecordLoadStepFailure / RecordLoadStepFailurePostSceneGroupLoaded (SceneLoadErrorData.Exception),
// then HandleSceneLoadingError loads the ErrorHandling scene group. The game writes the exception nowhere we collect.
using HarmonyLib;
using System;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;

namespace Lycoreia.Game.Hooks
{
    static class SceneLoadFailure
    {
        internal static void Report(string step, Il2CppSystem.Exception ex)
        {
            try
            {
                string role = Mod.IsHost ? "host" : Mod.IsGuest ? "guest" : "offline";
                string group = null; try { group = SystemContext.Instance?.SceneLoader?.CurrentSceneGroup?.ReferenceId; } catch { }
                string type = null, message = null, trace = null;
                try { type = ex?.GetIl2CppType()?.FullName; } catch { }
                try { message = ex?.Message; } catch { }
                try { trace = ex?.ToString(); } catch { }
                Log.Warn($"game scene load failed ({step}; {role}; scene group {group ?? "?"}): {type ?? "no exception"}: {message}\n{trace}");
                Mod.Diagnostics?.Record("scene", "load-failure", $"step={step}; role={role}; group={group}; type={type}; message={message}; trace={trace}");
            }
            catch (Exception e) { HookGuard.Fail("scene-load-failure", e); }
        }
    }

    [HarmonyPatch(typeof(SceneLoader), nameof(SceneLoader.RecordLoadStepFailure))]
    static class LoadStepFailureHook { static void Prefix(SceneLoadErrorData errorParams) => SceneLoadFailure.Report("load-step", errorParams?.Exception); }

    [HarmonyPatch(typeof(SceneLoader), nameof(SceneLoader.RecordLoadStepFailurePostSceneGroupLoaded))]
    static class PostLoadStepFailureHook { static void Prefix(SceneLoadErrorData errorParams) => SceneLoadFailure.Report("post-load", errorParams?.Exception); }

    [HarmonyPatch(typeof(SceneLoader), nameof(SceneLoader.OnWorldPopulatorFail))]
    static class WorldPopulatorFailHook { static void Prefix(Il2CppSystem.Exception ex) => SceneLoadFailure.Report("world-populator", ex); }
}

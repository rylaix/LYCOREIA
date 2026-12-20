// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Player.Component;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.World
{
    /// <summary>
    /// Host only, every 10 s. Pods count only while their region is loaded; the shortfall is recomputed from the current state each
    /// pass, so a pod seen twice or a region loaded again never pays twice. Guests get the new counts through ComponentAdapter.
    /// </summary>
    static class ComponentRecovery
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 60_000);
        static double _next;
        static List<UpgradeDefinition> _upgrades;
        static HashSet<string> _gadgetComponents;

        public static void Pump(double now)
        {
            if (!Mod.IsHost || now < _next) return;
            _next = now + 10;
            try { Run(); }
            catch (Exception e) { Rl.Warn("component-recovery", "component recovery failed: " + e.Message); }
        }

        static void Run()
        {
            var player = GameState.Model?.player; var owned = player?.upgradeComponentsModel; var levels = player?.upgradeModel;
            if (owned == null || levels == null) return;
            var opened = new Dictionary<string, int>(StringComparer.Ordinal); var byId = new Dictionary<string, UpgradeComponent>(StringComparer.Ordinal);
            var models = new HashSet<IntPtr>();
            foreach (var pod in SceneObjectCache.All<TreasurePod>(true, 60))        // 2026-12-18: was FindObjectsOfTypeAll every 10 s (~30 ms)
            {
                if (!pod || !pod.gameObject.scene.IsValid()) continue;
                var model = pod._model; var component = pod.UpgradeComponent;
                if (model?.state == null || model.state.Value != TreasurePod.State.OPEN || component == null || !models.Add(model.Pointer)) continue;
                var id = component.ReferenceId; if (string.IsNullOrEmpty(id)) continue;
                opened[id] = opened.TryGetValue(id, out var n) ? n + 1 : 1; byId[id] = component;
            }
            if (opened.Count == 0) return;
            var missing = ComponentRecoveryRules.Missing(opened, id => owned.GetComponentQuantity(byId[id]), id => UsedByUpgrades(levels, id), id => GadgetComponents().Contains(id));
            if (missing.Count == 0) return;
            var names = new List<string>();
            foreach (var kv in missing)
            {
                var component = byId[kv.Key]; int given = 0;
                for (int i = 0; i < kv.Value; i++) if (owned.GainComponent(component)) given++;   // the GainComponent postfix publishes the count
                if (given == 0) continue;
                names.Add(given > 1 ? $"{Title(component)} x{given}" : Title(component));
                Log.Info($"component recovery: {kv.Key} +{given} ({opened[kv.Key]} opened pods pay it)");
                Mod.Diagnostics?.Record("world", "component-recovered", $"id={kv.Key}; given={given}; opened={opened[kv.Key]}");
            }
            if (names.Count > 0) Notices.Toast?.Invoke(Text.StatusText.ComponentsRecoveredTitle, Text.StatusText.ComponentsRecoveredBody(string.Join(", ", names)));
        }

        /// <summary>Buying level L pays _levels[L] (PlayerUpgradeFabricatableItem.get_PurchaseCost), so level L used _levels[1..L].</summary>
        static int UsedByUpgrades(UpgradeModel model, string id)
        {
            if (_upgrades == null)
            {
                var ids = new HashSet<int>(); _upgrades = new List<UpgradeDefinition>();
                foreach (var d in Resources.FindObjectsOfTypeAll<UpgradeDefinition>()) if (d != null && ids.Add(d.UniqueId)) _upgrades.Add(d);
            }
            int used = 0;
            foreach (var def in _upgrades)
            {
                int level = model.GetUpgradeLevel(def); var defs = def._levels;
                if (level <= 0 || defs == null) continue;
                for (int l = 1; l <= level && l < defs.Count; l++)
                {
                    var costs = defs[l]?._costs?.ComponentCosts; if (costs == null) continue;
                    for (int i = 0; i < costs.Count; i++) if (costs[i] != null && costs[i].ReferenceId == id) used++;
                }
            }
            return used;
        }

        /// <summary>Components a gadget recipe spends. Crafted gadgets can't be counted back, so these are never recovered.</summary>
        static HashSet<string> GadgetComponents()
        {
            if (_gadgetComponents != null) return _gadgetComponents;
            _gadgetComponents = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in Resources.FindObjectsOfTypeAll<GadgetDefinition>())
            {
                var costs = g != null ? g.CraftingCosts?.ComponentCosts : null; if (costs == null) continue;
                for (int i = 0; i < costs.Count; i++) if (costs[i] != null && !string.IsNullOrEmpty(costs[i].ReferenceId)) _gadgetComponents.Add(costs[i].ReferenceId);
            }
            if (_gadgetComponents.Count > 0) Log.Info("component recovery skips gadget components: " + string.Join(", ", _gadgetComponents));
            return _gadgetComponents;
        }

        static string Title(UpgradeComponent c)
        {
            try { var t = c.Title?.GetLocalizedString(); if (!string.IsNullOrWhiteSpace(t)) return t; } catch { }
            return c.ReferenceId;
        }
    }
}

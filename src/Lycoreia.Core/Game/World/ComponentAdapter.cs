// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Player;
using Il2CppMonomiPark.SlimeRancher.Player.Component;
using Lycoreia.Domain;
using Lycoreia.Game.Hooks;
using Lycoreia.Net;
using Lycoreia.Net.Messages;

namespace Lycoreia.Game.World
{
    /// <summary>Upgrade components are shared inventory. The host applies acquisitions and publishes absolute counts.</summary>
    public sealed class ComponentAdapter
    {
        static Dictionary<string, UpgradeComponent> _byId;
        readonly Session _session;

        ComponentAdapter(Session session, Lycoreia.Snapshot.SnapshotHost snapshots)
        {
            _session = session;
            snapshots.Register(Lycoreia.Snapshot.SnapStep.Components, ctx =>
            {
                var message = new InitialComponents();
                var model = CurrentModel();
                if (model != null)
                    foreach (var component in Components())
                    {
                        int count = model.GetComponentQuantity(component);
                        if (count > 0) message.Items[component.ReferenceId] = count;
                    }
                ctx.Send(message);
            });
            session.Node.On<InitialComponents>(Side.Guest, (c, m) => ApplySnapshot(m));
            session.Node.On<ComponentState>(Side.Guest, (c, m) => ApplyState(m.ComponentId, m.Count));
            session.Node.On<ComponentAdd>(Side.Host, (c, m) => OnRequest(c, m));
            session.ServerStarted += () => { _byId = null; };
            session.ClientJoined += () => { _byId = null; };
        }

        public static ComponentAdapter Instance { get; private set; }
        public static void Install(Session session, Lycoreia.Snapshot.SnapshotHost snapshots)
        {
            if (Instance == null) Instance = new ComponentAdapter(session, snapshots);
        }

        static UpgradeComponentsModel CurrentModel()
        {
            try { return GameState.Model?.player?.upgradeComponentsModel; }
            catch { return null; }
        }

        static IEnumerable<UpgradeComponent> Components()
        {
            if (_byId == null)
            {
                _byId = new Dictionary<string, UpgradeComponent>(StringComparer.Ordinal);
                foreach (var component in UnityEngine.Resources.FindObjectsOfTypeAll<UpgradeComponent>())
                    if (component != null && !string.IsNullOrWhiteSpace(component.ReferenceId))
                        _byId[component.ReferenceId] = component;
            }
            return _byId.Values;
        }

        static UpgradeComponent Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            Components();
            return _byId.TryGetValue(id, out var component) ? component : null;
        }

        void ApplySnapshot(InitialComponents message)
        {
            var model = CurrentModel();
            if (model == null || message?.Items == null) return;
            using (Applying.Enter())
            {
                foreach (var component in Components())
                    SetCount(model, component, message.Items.TryGetValue(component.ReferenceId, out var count) ? count : 0);
            }
            Mod.Diagnostics?.Record("world", "components-snapshot-applied", $"components={message.Items.Count}");
        }

        void ApplyState(string id, int count)
        {
            var model = CurrentModel(); var component = Find(id);
            if (model == null || component == null || count < 0 || count > 999) return;
            using (Applying.Enter()) SetCount(model, component, count);
            Mod.Diagnostics?.Record("world", "component-state-applied", $"id={id}; count={count}");
        }

        static void SetCount(UpgradeComponentsModel model, UpgradeComponent component, int target)
        {
            int current = model.GetComponentQuantity(component);
            while (current < target) { if (!model.GainComponent(component)) break; current++; }
            if (current > target) model.LoseComponent(component, current - target);
        }

        Verdict OnRequest(Ctx context, ComponentAdd message)
        {
            if (!HostAuthority.Require(context) || message == null || message.Count == 0 || Math.Abs((long)message.Count) > 99)
                return Verdict.Reject;
            var model = CurrentModel(); var component = Find(message.ComponentId);
            if (model == null || component == null) return Verdict.Reject;
            int current = model.GetComponentQuantity(component);
            int target = Math.Clamp(current + message.Count, 0, 999);
            using (Applying.Enter()) SetCount(model, component, target);
            _session.Node.SendToAll(new ComponentState { ComponentId = message.ComponentId, Count = target });
            Mod.Diagnostics?.Record("world", "component-request-applied", $"id={message.ComponentId}; delta={message.Count}; count={target}; from={context.SenderId}");
            return Verdict.Accept;
        }

        public static bool InterceptGuestGain(UpgradeComponent component, ref bool result)
        {
            if (!Mod.IsNetworkActive || !Mod.IsGuest || Applying.Active) return true;
            if (component != null && !string.IsNullOrWhiteSpace(component.ReferenceId))
                Mod.Node.SendToHost(new ComponentAdd { ComponentId = component.ReferenceId, Count = 1 });
            result = true; // Keep native multi-component rewards running while the host applies the inventory change.
            return false;
        }

        public static bool InterceptGuestLoss(UpgradeComponent component, int count)
        {
            if (!Mod.IsNetworkActive || !Mod.IsGuest || Applying.Active) return true;
            if (component != null && !string.IsNullOrWhiteSpace(component.ReferenceId) && count > 0)
                Mod.Node.SendToHost(new ComponentAdd { ComponentId = component.ReferenceId, Count = -count });
            return false;
        }

        public static void OnNativeCountChanged(UpgradeComponent component)
        {
            if (Applying.Active || !Mod.IsNetworkActive || !Mod.IsHost || component == null) return;
            var model = CurrentModel(); if (model == null || string.IsNullOrWhiteSpace(component.ReferenceId)) return;
            int count = model.GetComponentQuantity(component);
            Mod.Node.SendToAll(new ComponentState { ComponentId = component.ReferenceId, Count = count });
            Mod.Diagnostics?.Record("world", "component-state-published", $"id={component.ReferenceId}; count={count}");
        }
    }

    [HarmonyPatch(typeof(UpgradeComponentsModel), nameof(UpgradeComponentsModel.GainComponent))]
    static class UpgradeComponentGainHook
    {
        static bool Prefix(UpgradeComponent upgradeComponent, ref bool __result)
        {
            try { return ComponentAdapter.InterceptGuestGain(upgradeComponent, ref __result); }
            catch (Exception e) { HookGuard.Fail("UpgradeComponentsModel.GainComponent", e); return true; }
        }
        static void Postfix(UpgradeComponent upgradeComponent, bool __result)
        {
            try { if (__result) ComponentAdapter.OnNativeCountChanged(upgradeComponent); }
            catch (Exception e) { HookGuard.Fail("UpgradeComponentsModel.GainComponent", e); }
        }
    }

    [HarmonyPatch(typeof(UpgradeComponentsModel), nameof(UpgradeComponentsModel.LoseComponent))]
    static class UpgradeComponentLossHook
    {
        static bool Prefix(UpgradeComponent upgradeComponent, int countToRemove)
        {
            try { return ComponentAdapter.InterceptGuestLoss(upgradeComponent, countToRemove); }
            catch (Exception e) { HookGuard.Fail("UpgradeComponentsModel.LoseComponent", e); return true; }
        }
        static void Postfix(UpgradeComponent upgradeComponent)
        {
            try { ComponentAdapter.OnNativeCountChanged(upgradeComponent); }
            catch (Exception e) { HookGuard.Fail("UpgradeComponentsModel.LoseComponent", e); }
        }
    }
}

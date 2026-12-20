// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.World
{
    public static class Gadgets22
    {
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static bool _installed;
        static Session _s;
        static double _next, _nextTimers, _nextPending;

        static GameModel G => GameState.Model;
        static bool Active => Mod.IsNetworkActive && GameState.Ready && !GameState.Loading;
        static bool GuestReady => Mod.Guest != null && Mod.Guest.Applied;

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true; _s = s;
            s.Node.On<AmmoContainerState>(Side.Guest, (c, m) => AmmoOnState(m));
            s.Node.On<AmmoContainerDelta>(Side.Host, (c, m) => AmmoOnDelta(c, m));
            s.Node.On<DecorizerState>(Side.Guest, (c, m) => DecoOnState(m));
            s.Node.On<DecorizerDelta>(Side.Host, (c, m) => DecoOnDelta(c, m));
            s.Node.On<SnareState>(Side.Guest, (c, m) => SnareOnState(m));
            s.Node.On<SnareTransformState>(Side.Guest, (c, m) => SnareTransformOnState(m));
            s.Node.On<GadgetTimerStates>(Side.Guest, (c, m) => TimersOnState(m));
            s.Node.On<GadgetStack>(Side.Host, (c, m) => StackOnMessage(c.SenderId, m, true));
            s.Node.On<GadgetStack>(Side.Guest, (c, m) => StackOnMessage(c.SenderId, m, false));
            var snap = Mod.Snapshots;
            snap?.Register(SnapStep.GadgetLinks, ctx =>
            {
                int n = 0; foreach (var (key, am) in AmmoSources()) { ctx.Send(AmmoMake(key, AmmoRead(am))); n++; }
                int d = 0; var dm = G?.GetDecorizerModel(); if (dm != null) { ctx.Send(DecoMake(DecoReadCounts(dm), DecoReadSettings(dm))); d = 1; }
                int sn = 0; foreach (var (id, m) in Snares()) { ctx.Send(SnareMake(id, SnareRead(m))); ctx.Send(SnareTransformMake(id, m)); sn++; }
                var t = TimersRead(); if (t.Count > 0) { var tm = new GadgetTimerStates(); tm.Entries.AddRange(t.Values); ctx.Send(tm); }
                int st = 0; foreach (var (p, c) in Stacks()) { ctx.Send(new GadgetStack { Parent = p, Child = c }); st++; }
                Log.Info($"gadget contents snapshot sent: {n} storages, decorizer={d}, snares={sn}, timers={t.Count}, stacks={st}");
            });
            s.ServerStarted += Reset; s.ServerStopped += Reset; s.ClientJoined += Reset; s.ClientDisconnected += _ => Reset();
        }

        static void Reset()
        {
            _ammoSent.Clear(); _ammoBase.Clear(); _ammoPending.Clear();
            _decoSent = null; _decoBase = null; _decoPending = null;
            _snareSent.Clear(); _snareBase.Clear(); _snarePending.Clear();
            _snareTransformsSent.Clear(); _snareTransformsPending.Clear();
            _timersSent.Clear(); _timersPending.Clear(); _stackPending.Clear();
        }

        public sealed class Pump : IFramePump
        {
            public string Name => "gadgets22";
            void IFramePump.Pump()
            {
                try
                {
                    if (!Active) return;
                    double now = Time.unscaledTimeAsDouble;
                    if (now >= _nextPending) { _nextPending = now + 1; RetryPending(now); }
                    if (now >= _next)
                    {
                        _next = now + (_s.IsHost ? 0.5 : 0.25);
                        if (_s.IsHost) { AmmoHostBroadcast(); DecoHostBroadcast(); SnareHostBroadcast(); }
                        else if (GuestReady) { AmmoGuestSend(null); DecoGuestSend(); }
                    }
                    if (_s.IsHost && now >= _nextTimers) { _nextTimers = now + 2; TimersHostBroadcast(now); }
                }
                catch (Exception e) { Rl.Warn("gadgets22-pump", "gadget pump failed: " + e.Message); }
            }
        }

        static void RetryPending(double now)
        {
            if (_s.IsHost) return;
            if (_ammoPending.Count > 0) foreach (var m in _ammoPending.Values.ToList()) { _ammoPending.Remove(m.Key); AmmoOnState(m); }
            if (_decoPending != null) { var m = _decoPending; _decoPending = null; DecoOnState(m); }
            if (_snarePending.Count > 0) foreach (var m in _snarePending.Values.ToList()) { _snarePending.Remove(m.GadgetId); SnareOnState(m); }
            if (_snareTransformsPending.Count > 0) foreach (var m in _snareTransformsPending.Values.ToList()) { _snareTransformsPending.Remove(m.GadgetId); SnareTransformOnState(m); }
            if (_timersPending.Count > 0) { var m = new GadgetTimerStates(); m.Entries.AddRange(_timersPending.Values); _timersPending.Clear(); TimersOnState(m); }
            if (_stackPending.Count > 0) foreach (var p in _stackPending.ToList()) { if (now - p.Since > 60) _stackPending.Remove(p); else if (StackApply(p.Parent, p.Child)) _stackPending.Remove(p); }
        }

        // ================================================================ gadget and canister storages (C2)
        static readonly Dictionary<string, List<SiloSlot>> _ammoSent = new Dictionary<string, List<SiloSlot>>();
        static readonly Dictionary<string, List<SiloSlot>> _ammoBase = new Dictionary<string, List<SiloSlot>>();
        static readonly Dictionary<string, AmmoContainerState> _ammoPending = new Dictionary<string, AmmoContainerState>();

        static AmmoModel AmmoOf(GadgetModel m)
        {
            var cannon = m.TryCast<CannonModel>(); if (cannon != null) return cannon.Ammo;
            var linked = m.TryCast<LinkedCannonModel>(); if (linked != null) return linked.Ammo;
            var depot = m.TryCast<WarpDepotModel>(); if (depot != null) return depot.ammo;
            var display = m.TryCast<ItemDisplayModel>(); if (display != null) return display.Ammo;
            return null;
        }

        /// <summary>Every gadget and canister storage by key. A storage two models share (a linked warp depot pair) is listed once, under the lowest gadget id.</summary>
        static List<(string key, AmmoModel am)> AmmoSources()
        {
            var list = new List<(string, AmmoModel)>(); var g = G; if (g == null) return list;
            var byPtr = new Dictionary<IntPtr, (long id, AmmoModel am)>();
            try
            {
                foreach (var m in g.AllGadgets())
                {
                    if (m == null) continue; var am = AmmoOf(m); if (am == null) continue;
                    long id = m.actorId.Value; if (!byPtr.TryGetValue(am.Pointer, out var have) || id < have.id) byPtr[am.Pointer] = (id, am);
                }
                foreach (var kv in byPtr.Values) list.Add((AmmoKeys.Gadget(kv.id), kv.am));
                foreach (var kv in g.AllSprinkleCanisters()) { var am = kv.Value?.Ammo; if (am != null && kv.Key != null) list.Add((AmmoKeys.Canister(kv.Key), am)); }
            }
            catch (Exception e) { Rl.Warn("ammo-scan", "gadget storage scan failed: " + e.Message); }
            return list;
        }

        static AmmoModel AmmoFind(string key)
        {
            var g = G; if (g == null || key == null) return null;
            try
            {
                if (AmmoKeys.IsGadget(key, out long id))
                {
                    if (!g.identifiables.TryGetValue(new ActorId(id), out var m) || m == null) return null;
                    var gm = m.TryCast<GadgetModel>(); return gm != null ? AmmoOf(gm) : null;
                }
                if (AmmoKeys.IsCanister(key, out var cid)) return g.AllSprinkleCanisters().TryGetValue(cid, out var c) ? c?.Ammo : null;
            }
            catch (Exception e) { Rl.Warn("ammo-find", "gadget storage lookup failed: " + e.Message); }
            return null;
        }

        static List<SiloSlot> AmmoRead(AmmoModel am)
        {
            var list = new List<SiloSlot>(); var slots = am?.Slots; if (slots == null) return list;
            foreach (var sl in slots) { if (sl == null) { list.Add(default); continue; } list.Add(new SiloSlot(sl.Id != null ? ActorTypes.IdOf(sl.Id) : 0, sl.Count)); }
            return list;
        }

        static void AmmoWrite(AmmoModel am, IReadOnlyList<SiloSlot> want)
        {
            var slots = am?.Slots; if (slots == null) return;
            for (int i = 0; i < Math.Min(slots.Length, want.Count); i++)
            {
                var sl = slots[i]; if (sl == null) continue; var w = want[i];
                int have = sl.Id != null ? ActorTypes.IdOf(sl.Id) : 0;
                if (w.Empty) { if (sl.Id != null || sl.Count != 0) { sl.Clear(); am.OnOnAmmoChanged(sl); } continue; }
                if (!ActorTypes.TryGetType(w.Type, out var type)) continue;
                if (have == w.Type && sl.Count == w.Count) continue;
                sl.Id = type; sl.Count = w.Count; am.OnOnAmmoChanged(sl);
            }
        }

        static AmmoContainerState AmmoMake(string key, List<SiloSlot> slots)
            => new AmmoContainerState { Key = key, Slots = slots.Select(x => new SiloSlotWire { Type = x.Empty ? 0 : x.Type, Count = x.Empty ? 0 : x.Count }).ToList() };

        static void AmmoHostBroadcast()
        {
            foreach (var (key, am) in AmmoSources())
            {
                var cur = AmmoRead(am);
                if (_ammoSent.TryGetValue(key, out var last) && SiloLedger.SameState(last, cur)) continue;
                bool first = last == null; _ammoSent[key] = cur;
                if (first) continue;                                         // first sight after start: the snapshot already carried it
                _s.Node.SendToAll(AmmoMake(key, cur));
                Mod.Diagnostics?.Record("gadgets", "ammo-state-sent", $"key={key}; slots={string.Join(",", cur)}");
            }
        }

        static void AmmoGuestSend(string only)
        {
            foreach (var (key, am) in AmmoSources())
            {
                if (only != null && key != only) continue;
                if (!_ammoBase.TryGetValue(key, out var baseline))
                {
                    // a gadget placed after the join has no host state yet: start from what it holds now, so deposits still reach the host
                    if (!_ammoPending.ContainsKey(key)) _ammoBase[key] = AmmoRead(am);
                    continue;
                }
                var cur = AmmoRead(am); var changes = SiloLedger.Diff(baseline, cur); if (changes.Count == 0) continue;
                foreach (var ch in changes) _s.Node.SendToHost(new AmmoContainerDelta { Key = key, Slot = ch.Slot, Type = ch.Type, Delta = ch.Delta });
                _ammoBase[key] = cur;
                Mod.Diagnostics?.Record("gadgets", "ammo-delta-sent", $"key={key}; changes={changes.Count}");
            }
        }

        static void AmmoOnState(AmmoContainerState m)
        {
            try
            {
                var am = AmmoFind(m.Key);
                if (am == null) { _ammoPending[m.Key ?? ""] = m; return; }                      // the gadget is not created yet: retried by the pump
                if (_ammoBase.ContainsKey(m.Key)) AmmoGuestSend(m.Key);
                var want = m.Slots.Select(x => new SiloSlot(x.Type, x.Count)).ToList();
                using (Applying.Enter()) AmmoWrite(am, want);
                _ammoBase[m.Key] = AmmoRead(am);
            }
            catch (Exception e) { Rl.Warn("ammo-state", "gadget storage apply failed: " + e.Message); }
        }

        static Verdict AmmoOnDelta(Ctx c, AmmoContainerDelta m)
        {
            try
            {
                var am = AmmoFind(m.Key); var slots = am?.Slots;
                if (slots == null || m.Slot < 0 || m.Slot >= slots.Length || slots[m.Slot] == null) return Verdict.Reject;
                var cur = AmmoRead(am); var before = cur[m.Slot];
                cur[m.Slot] = SiloLedger.Apply(before, new SiloChange { Slot = m.Slot, Type = m.Type, Delta = m.Delta }, slots[m.Slot].MaxCount);
                if (!cur[m.Slot].Equals(before)) using (Applying.Enter()) AmmoWrite(am, cur);
                _ammoSent[m.Key] = new List<SiloSlot>();                                         // the broadcast also corrects a refused change
                Mod.Diagnostics?.Record("gadgets", "ammo-delta-applied", $"key={m.Key}; slot={m.Slot}; type={m.Type}; delta={m.Delta}; from={c.SenderId}; before={before}; after={cur[m.Slot]}");
            }
            catch (Exception e) { Rl.Warn("ammo-delta", "gadget storage change failed: " + e.Message); }
            return Verdict.Accept;
        }

        // ================================================================ decorizer (C4)
        static List<IdentifiableType> _decoMembers;
        static Dictionary<int, int> _decoSent, _decoBase; static Dictionary<string, int> _decoSettingsSent, _decoSettingsBase;
        static DecorizerState _decoPending;

        static void Collect(IdentifiableTypeGroup g, HashSet<IntPtr> seen, List<IdentifiableType> into, int depth)
        {
            if (g == null || depth > 8 || !seen.Add(g.Pointer)) return;
            var own = g.ImmediateMemberTypes; if (own != null) foreach (var t in own) if (t != null) into.Add(t);
            var sub = g.MemberGroups; if (sub != null) foreach (var x in sub) Collect(x, seen, into, depth + 1);
        }

        static List<IdentifiableType> DecoMembers(DecorizerModel dm)
        {
            if (_decoMembers != null && _decoMembers.Count > 0) return _decoMembers;
            var list = new List<IdentifiableType>(); try { Collect(dm.decorizerGroup, new HashSet<IntPtr>(), list, 0); } catch (Exception e) { Rl.Warn("deco-members", "decorizer types scan failed: " + e.Message); }
            if (list.Count > 0) _decoMembers = list; return list;
        }

        static Dictionary<int, int> DecoReadCounts(DecorizerModel dm)
        {
            var d = new Dictionary<int, int>();
            foreach (var t in DecoMembers(dm)) { int id = ActorTypes.IdOf(t); if (id == 0) continue; int n = dm.GetCount(t); if (n > 0) d[id] = n; }
            return d;
        }

        static Dictionary<string, int> DecoReadSettings(DecorizerModel dm)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal); var st = dm.settings; if (st == null) return d;
            foreach (var kv in st) if (kv.Key != null && kv.Value != null) d[kv.Key] = kv.Value.selected != null ? ActorTypes.IdOf(kv.Value.selected) : 0;
            return d;
        }

        static DecorizerState DecoMake(Dictionary<int, int> counts, Dictionary<string, int> settings)
        {
            var m = new DecorizerState();
            foreach (var kv in counts) m.Counts.Add(new IntPair { A = kv.Key, B = kv.Value });
            foreach (var kv in settings) m.Settings.Add(new IdState { Id = kv.Key, State = kv.Value });
            return m;
        }

        static void DecoWrite(DecorizerModel dm, IReadOnlyDictionary<int, int> want, IReadOnlyDictionary<string, int> settings)
        {
            bool changed = false;
            foreach (var t in DecoMembers(dm))
            {
                int id = ActorTypes.IdOf(t); if (id == 0) continue;
                want.TryGetValue(id, out int w); int have = dm.GetCount(t);
                for (int guard = 0; have < w && guard < 100000; guard++) { if (!dm.Add(t)) break; have++; changed = true; }
                for (int guard = 0; have > w && guard < 100000; guard++) { if (!dm.Remove(t)) break; have--; changed = true; }
            }
            var st = dm.settings;
            if (st != null) foreach (var kv in settings)
            {
                if (!st.TryGetValue(kv.Key, out var s) || s == null) continue;
                int have = s.selected != null ? ActorTypes.IdOf(s.selected) : 0; if (have == kv.Value) continue;
                if (kv.Value == 0) s.selected = null; else if (ActorTypes.TryGetType(kv.Value, out var type)) s.selected = type; else continue;
                changed = true;
            }
            if (changed) dm.NotifyParticipants();
        }

        static void DecoHostBroadcast()
        {
            var dm = G?.GetDecorizerModel(); if (dm == null || ActorTypes.Count == 0) return;
            var counts = DecoReadCounts(dm); var settings = DecoReadSettings(dm);
            if (_decoSent != null && DecorizerLedger.Same(_decoSent, counts, _decoSettingsSent, settings)) return;
            bool first = _decoSent == null; _decoSent = counts; _decoSettingsSent = settings;
            if (first) return;
            _s.Node.SendToAll(DecoMake(counts, settings));
            Mod.Diagnostics?.Record("gadgets", "decorizer-state-sent", $"types={counts.Count}; items={counts.Values.Sum()}; settings={settings.Count}");
        }

        static void DecoGuestSend()
        {
            var dm = G?.GetDecorizerModel(); if (dm == null || _decoBase == null) return;
            var counts = DecoReadCounts(dm); var settings = DecoReadSettings(dm);
            var changes = DecorizerLedger.Diff(_decoBase, counts); var sets = DecorizerLedger.SettingDiff(_decoSettingsBase, settings);
            if (changes.Count == 0 && sets.Count == 0) return;
            foreach (var ch in changes) _s.Node.SendToHost(new DecorizerDelta { Type = ch.Type, Delta = ch.Delta });
            foreach (var kv in sets) _s.Node.SendToHost(new DecorizerDelta { HasSetting = true, Key = kv.Key, Selected = kv.Value });
            _decoBase = counts; _decoSettingsBase = settings;
            Mod.Diagnostics?.Record("gadgets", "decorizer-delta-sent", $"counts={changes.Count}; settings={sets.Count}");
        }

        static void DecoOnState(DecorizerState m)
        {
            try
            {
                var dm = G?.GetDecorizerModel(); if (dm == null || ActorTypes.Count == 0) { _decoPending = m; return; }
                if (_decoBase != null) DecoGuestSend();
                var want = new Dictionary<int, int>(); foreach (var p in m.Counts) want[p.A] = p.B;
                var settings = new Dictionary<string, int>(StringComparer.Ordinal); foreach (var p in m.Settings) if (p.Id != null) settings[p.Id] = p.State;
                using (Applying.Enter()) DecoWrite(dm, want, settings);
                _decoBase = DecoReadCounts(dm); _decoSettingsBase = DecoReadSettings(dm);
            }
            catch (Exception e) { Rl.Warn("deco-state", "decorizer apply failed: " + e.Message); }
        }

        static Verdict DecoOnDelta(Ctx c, DecorizerDelta m)
        {
            try
            {
                var dm = G?.GetDecorizerModel(); if (dm == null) return Verdict.Reject;
                bool changed = false;
                using (Applying.Enter())
                {
                    if (m.HasSetting)
                    {
                        var st = dm.settings;
                        if (st != null && m.Key != null && st.TryGetValue(m.Key, out var s) && s != null)
                        {
                            if (m.Selected == 0) { s.selected = null; changed = true; }
                            else if (ActorTypes.TryGetType(m.Selected, out var type)) { s.selected = type; changed = true; }
                        }
                    }
                    else if (DecorizerLedger.Valid(m.Type, m.Delta) && ActorTypes.TryGetType(m.Type, out var type))
                    {
                        int n = DecorizerLedger.Clamp(dm.GetCount(type), m.Delta);
                        for (int i = 0; i < Math.Abs(n); i++) { if (n > 0 ? !dm.Add(type) : !dm.Remove(type)) break; changed = true; }
                    }
                    if (changed) dm.NotifyParticipants();
                }
                _decoSent = new Dictionary<int, int> { [-1] = -1 };                                // force the broadcast that also corrects a refused change
                Mod.Diagnostics?.Record("gadgets", "decorizer-delta-applied", $"type={m.Type}; delta={m.Delta}; setting={m.HasSetting}:{m.Key}; from={c.SenderId}; changed={changed}");
            }
            catch (Exception e) { Rl.Warn("deco-delta", "decorizer change failed: " + e.Message); }
            return Verdict.Accept;
        }

        // ================================================================ snares (C5)
        static readonly Dictionary<long, SnareValues> _snareSent = new Dictionary<long, SnareValues>();
        static readonly Dictionary<long, SnareValues> _snareBase = new Dictionary<long, SnareValues>();
        static readonly Dictionary<long, SnareState> _snarePending = new Dictionary<long, SnareState>();
        static readonly Dictionary<long, Vector3> _snareTransformsSent = new Dictionary<long, Vector3>();
        static readonly Dictionary<long, SnareTransformState> _snareTransformsPending = new Dictionary<long, SnareTransformState>();

        static List<(long id, SnareModel m)> Snares()
        {
            var list = new List<(long, SnareModel)>(); var g = G; if (g == null) return list;
            try { foreach (var m in g.AllGadgets()) { var s = m?.TryCast<SnareModel>(); if (s != null) list.Add((m.actorId.Value, s)); } }
            catch (Exception e) { Rl.Warn("snare-scan", "snare scan failed: " + e.Message); }
            return list;
        }

        static SnareValues SnareRead(SnareModel s)
        {
            var v = new SnareValues { Bait = s.baitTypeId != null ? ActorTypes.IdOf(s.baitTypeId) : 0, Gordo = s.gordoTypeId != null ? ActorTypes.IdOf(s.gordoTypeId) : 0, Eaten = s.gordoEatenCount, Target = s.gordoTargetCount };
            var f = new List<int>(); var fl = s.fashions; if (fl != null) foreach (var t in fl) f.Add(t != null ? ActorTypes.IdOf(t) : 0);
            v.Fashions = f.ToArray(); return v;
        }

        static SnareState SnareMake(long id, SnareValues v)
        {
            var m = new SnareState { GadgetId = id, Bait = v.Bait, Gordo = v.Gordo, Eaten = v.Eaten, Target = v.Target };
            foreach (var f in v.Fashions ?? Array.Empty<int>()) m.Fashions.Add(new IntPair { A = f });
            return m;
        }

        static SnareTransformState SnareTransformMake(long id, SnareModel snare)
        {
            var go = snare.GetGameObject();
            var rotation = go != null ? go.transform.eulerAngles : snare.eulerRotation;
            return new SnareTransformState { GadgetId = id, X = rotation.x, Y = rotation.y, Z = rotation.z };
        }

        static void SnareHostBroadcast()
        {
            foreach (var (id, s) in Snares())
            {
                var transform = SnareTransformMake(id, s);
                var rotation = new Vector3(transform.X, transform.Y, transform.Z);
                if (_snareTransformsSent.TryGetValue(id, out var previous))
                {
                    if (previous != rotation)
                    {
                        _snareTransformsSent[id] = rotation;
                        _s.Node.SendToAll(transform);
                        Mod.Diagnostics?.Record("gadgets", "snare-transform-sent", $"gadget={id}; euler=({rotation.x:F2},{rotation.y:F2},{rotation.z:F2})");
                    }
                }
                else _snareTransformsSent[id] = rotation; // the join snapshot carries the initial transform
                var cur = SnareRead(s);
                if (_snareSent.TryGetValue(id, out var last) && last.Equals(cur)) continue;
                bool first = !_snareSent.ContainsKey(id); _snareSent[id] = cur;
                if (first) continue;
                _s.Node.SendToAll(SnareMake(id, cur));
                Mod.Diagnostics?.Record("gadgets", "snare-state-sent", $"gadget={id}; {cur}");
            }
        }

        static void SnareOnState(SnareState m)
        {
            try
            {
                SnareModel s = null; foreach (var (id, sm) in Snares()) if (id == m.GadgetId) { s = sm; break; }
                if (s == null) { _snarePending[m.GadgetId] = m; return; }
                var want = new SnareValues { Bait = m.Bait, Gordo = m.Gordo, Eaten = m.Eaten, Target = m.Target, Fashions = m.Fashions.Select(x => x.A).ToArray() };
                var have = SnareRead(s); var parts = SnareRules.Plan(have, want);
                if (parts != SnareParts.None)
                {
                    using (Applying.Enter())
                    {
                        if ((parts & SnareParts.Fashions) != 0 && s.fashions != null)
                        {
                            s.fashions.Clear(); foreach (var f in want.Fashions) if (f != 0 && ActorTypes.TryGetType(f, out var ft)) s.fashions.Add(ft);
                        }
                        if ((parts & SnareParts.Counts) != 0) { s.gordoEatenCount = want.Eaten; s.gordoTargetCount = want.Target; }
                        if ((parts & SnareParts.Gordo) != 0)
                        {
                            if (want.Gordo != 0 && ActorTypes.TryGetType(want.Gordo, out var gt)) s.SnareGordo(gt);   // also tells the GordoSnare to show it
                            else if (want.Gordo == 0) s.gordoTypeId = null;
                        }
                        else if ((parts & SnareParts.Bait) != 0) SnareSetBait(s, want.Bait);
                    }
                }
                _snareBase[m.GadgetId] = SnareRead(s);
                if (parts != SnareParts.None) Mod.Diagnostics?.Record("gadgets", "snare-state-applied", $"gadget={m.GadgetId}; parts={parts}; {want}");
            }
            catch (Exception e) { Rl.Warn("snare-state", "snare apply failed: " + e.Message); }
        }

        static void SnareTransformOnState(SnareTransformState m)
        {
            try
            {
                SnareModel snare = null; foreach (var (id, candidate) in Snares()) if (id == m.GadgetId) { snare = candidate; break; }
                if (snare == null) { _snareTransformsPending[m.GadgetId] = m; return; }
                var rotation = new Vector3(m.X, m.Y, m.Z);
                var current = snare.eulerRotation;
                if (current == rotation) return;
                using (Applying.Enter())
                {
                    snare.eulerRotation = rotation;
                    var go = snare.GetGameObject(); if (go != null) go.transform.rotation = Quaternion.Euler(rotation);
                }
                Mod.Diagnostics?.Record("gadgets", "snare-transform-applied", $"gadget={m.GadgetId}; euler=({rotation.x:F2},{rotation.y:F2},{rotation.z:F2})");
            }
            catch (Exception e) { Rl.Warn("snare-transform", "snare transform apply failed: " + e.Message); }
        }

        static void SnareSetBait(SnareModel s, int baitId)
        {
            GordoSnare comp = null;
            try { var go = s.GetGameObject(); comp = go != null ? go.GetComponentInChildren<GordoSnare>(true) : null; } catch { }
            IdentifiableType type = null; if (baitId != 0 && !ActorTypes.TryGetType(baitId, out type)) return;
            if (comp != null) { if (type != null) comp.AttachBait(type); else { comp.ClearBait(); s.baitTypeId = null; } }
            else s.baitTypeId = type;                                                           // unloaded: GordoSnare.SetModel builds the bait when it loads
        }

        // ================================================================ timers (C6)
        static readonly Dictionary<string, (GadgetTimerEntry e, double at)> _timersSent = new Dictionary<string, (GadgetTimerEntry, double)>();
        static readonly Dictionary<string, GadgetTimerEntry> _timersPending = new Dictionary<string, GadgetTimerEntry>();
        const double SprinkleEvery = 30;

        static Dictionary<string, GadgetTimerEntry> TimersRead()
        {
            var d = new Dictionary<string, GadgetTimerEntry>(); var g = G; if (g == null) return d;
            try
            {
                foreach (var m in g.AllGadgets())
                {
                    var e = m?.TryCast<EchoNetModel>(); if (e == null) continue;
                    var en = new GadgetTimerEntry { Kind = GadgetTimerRules.Echo, Key = m.actorId.Value.ToString(), A = e.lastSpawnTime };
                    d[GadgetTimerRules.Key(en.Kind, en.Key)] = en;
                }
                foreach (var kv in g.AllSprinkleCanisters())
                {
                    if (kv.Key == null || kv.Value == null) continue;
                    var en = new GadgetTimerEntry { Kind = GadgetTimerRules.Sprinkle, Key = kv.Key, A = kv.Value.LastUpdateTime, B = kv.Value.AccumulatedSprinkles };
                    d[GadgetTimerRules.Key(en.Kind, en.Key)] = en;
                }
                var ds = g.GetDecoSpawnerModel();
                if (ds != null)
                {
                    var en = new GadgetTimerEntry { Kind = GadgetTimerRules.DecoSpawner, Key = "", A = ds.NextDecoSpawnTime, B = ds.CurrDecoExpireTime, C = ds.IsFirstTimeSpawning ? 1 : 0, N = ds.CurrDecoSpawned != null ? ActorTypes.IdOf(ds.CurrDecoSpawned) : 0 };
                    d[GadgetTimerRules.Key(en.Kind, en.Key)] = en;
                }
            }
            catch (Exception e) { Rl.Warn("timers-scan", "gadget timer scan failed: " + e.Message); }
            return d;
        }

        static bool TimerSame(in GadgetTimerEntry a, in GadgetTimerEntry b)
            => !GadgetTimerRules.Differs(a.A, b.A) && !GadgetTimerRules.Differs(a.B, b.B) && a.C == b.C && a.N == b.N;

        static void TimersHostBroadcast(double now)
        {
            var cur = TimersRead(); var m = new GadgetTimerStates();
            foreach (var kv in cur)
            {
                if (_timersSent.TryGetValue(kv.Key, out var last))
                {
                    if (TimerSame(last.e, kv.Value)) continue;
                    if (kv.Value.Kind == GadgetTimerRules.Sprinkle && now - last.at < SprinkleEvery) continue;     // ticks every few seconds and only matters after a rejoin
                    m.Entries.Add(kv.Value); _timersSent[kv.Key] = (kv.Value, now);
                }
                else _timersSent[kv.Key] = (kv.Value, now);                                                         // first sight: the snapshot carries it
            }
            if (m.Entries.Count == 0) return;
            _s.Node.SendToAll(m); Mod.Diagnostics?.Record("gadgets", "timers-sent", $"entries={m.Entries.Count}");
        }

        static void TimersOnState(GadgetTimerStates m)
        {
            var g = G; if (g == null) { foreach (var e in m.Entries) _timersPending[GadgetTimerRules.Key(e.Kind, e.Key)] = e; return; }
            using (Applying.Enter())
                foreach (var e in m.Entries)
                {
                    try { if (!TimerApply(g, e)) _timersPending[GadgetTimerRules.Key(e.Kind, e.Key)] = e; }
                    catch (Exception ex) { Rl.Warn("timer-apply", "gadget timer apply failed: " + ex.Message); }
                }
        }

        static bool TimerApply(GameModel g, GadgetTimerEntry e)
        {
            if (!GadgetTimerRules.Valid(e.Kind, e.Key)) return true;
            switch (e.Kind)
            {
                case GadgetTimerRules.Echo:
                    if (!long.TryParse(e.Key, out long id) || !g.identifiables.TryGetValue(new ActorId(id), out var im) || im == null) return false;
                    var echo = im.TryCast<EchoNetModel>(); if (echo == null) return true; echo.lastSpawnTime = e.A; return true;
                case GadgetTimerRules.Sprinkle:
                    if (!g.AllSprinkleCanisters().TryGetValue(e.Key, out var canister) || canister == null) return false;
                    canister.LastUpdateTime = e.A; canister.AccumulatedSprinkles = e.B; return true;
                default:
                    var ds = g.GetDecoSpawnerModel(); if (ds == null) return false;
                    ds.NextDecoSpawnTime = e.A; ds.CurrDecoExpireTime = e.B; ds.IsFirstTimeSpawning = e.C > 0;
                    if (e.N == 0) ds.CurrDecoSpawned = null; else if (ActorTypes.TryGetType(e.N, out var t)) ds.CurrDecoSpawned = t.TryCast<GadgetDefinition>();
                    return true;
            }
        }

        // ================================================================ stacked gadgets (C10)
        sealed class PendingStack { public long Parent, Child; public double Since; }
        static readonly List<PendingStack> _stackPending = new List<PendingStack>();

        static IEnumerable<(long parent, long child)> Stacks()
        {
            var list = new List<(long, long)>(); var g = G; if (g == null) return list;
            try
            {
                foreach (var m in g.AllGadgets())
                {
                    var ids = m?._stackedGadgetsIds; if (ids == null) continue;
                    foreach (var child in ids) list.Add((m.actorId.Value, child.Value));
                }
            }
            catch (Exception e) { Rl.Warn("stack-scan", "stacked gadget scan failed: " + e.Message); }
            return list;
        }

        static GadgetModel GadgetOf(long id)
        {
            try { var g = G; return g != null && g.identifiables.TryGetValue(new ActorId(id), out var m) && m != null ? m.TryCast<GadgetModel>() : null; } catch { return null; }
        }

        /// <summary>True once both gadgets exist here and the stack is recorded.</summary>
        static bool StackApply(long parentId, long childId)
        {
            var parent = GadgetOf(parentId); var child = GadgetOf(childId); if (parent == null || child == null) return false;
            using (Applying.Enter())
            {
                var pg = parent.GetGameObject(); var cg = child.GetGameObject();
                var po = pg != null ? pg.GetComponent<Il2CppMonomiPark.SlimeRancher.World.Gadget>() : null;
                var co = cg != null ? cg.GetComponent<Il2CppMonomiPark.SlimeRancher.World.Gadget>() : null;
                if (po != null && co != null) po.AddStackedGadget(co); else parent.AddStackedGadget(child);   // an unloaded stack lives in the model until its scene loads
            }
            Mod.Diagnostics?.Record("gadgets", "stack-applied", $"parent={parentId}; child={childId}");
            return true;
        }

        static Verdict StackOnMessage(string sender, GadgetStack m, bool onHost)
        {
            try
            {
                if (!StackRules.Valid(m.Parent, m.Child)) return Verdict.Reject;
                if (!StackApply(m.Parent, m.Child)) _stackPending.Add(new PendingStack { Parent = m.Parent, Child = m.Child, Since = Time.unscaledTimeAsDouble });
            }
            catch (Exception e) { Rl.Warn("stack-apply", "stacked gadget apply failed: " + e.Message); }
            return onHost ? Verdict.Relay : Verdict.Accept;
        }
    }
}

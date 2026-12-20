// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppMonomiPark.SlimeRancher;
using Lycoreia.Net;
using Lycoreia.Net.Messages;
using Lycoreia.Snapshot;
using Lycoreia.World;
using UnityEngine;

namespace Lycoreia.Game.Hooks
{
    public static class GameSettingsSync
    {
        static readonly GameSettingsMirror Mirror = new GameSettingsMirror();
        static readonly RateLimitedLog Rl = new RateLimitedLog(null, 10_000);
        static bool _installed, _written;
        static GameSettingsValues _lastSent; static bool _hasSent;
        static string _hostSaveName; static GameSettingsValues _hostStored; static bool _hasHostStored;
        static double _nextCheck;

        static GameSettingsDirector Director { get { try { return GameContext.Instance != null ? GameContext.Instance.GameSettingsDirector : null; } catch { return null; } } }

        static bool TryRead(out GameSettingsValues v)
        {
            v = default; var d = Director; if (d == null) return false;
            try { v = new GameSettingsValues(d.TarrEnabled, d.FeralEnabled, d.DamageMultiplier); return true; }
            catch (Exception e) { Rl.Warn("read", "game settings read failed: " + e.Message); return false; }
        }

        static void Write(GameSettingsValues v)
        {
            var d = Director; if (d == null) return;
            if (d.TarrEnabled != v.Tarr) d.TarrEnabled = v.Tarr;
            if (d.FeralEnabled != v.Feral) d.FeralEnabled = v.Feral;
            if (Math.Abs(d.DamageMultiplier - v.Damage) > 0.0001f) d.damageMultiplier.Value = v.Damage;
        }

        public static void Install(Session s)
        {
            if (_installed) return; _installed = true;
            Mod.Node.On<GameSettingsState>(Side.Guest, (c, m) => GuestReceive(m));
            Mod.Snapshots.Register(SnapStep.Progression, ctx =>
            {
                if (!TryRead(out var v)) return;
                ctx.Send(new GameSettingsState { Tarr = v.Tarr, Feral = v.Feral, Damage = v.Damage });
                Mod.Diagnostics?.Record("world", "game-settings-snapshot", $"tarr={v.Tarr}; feral={v.Feral}; damage={v.Damage}; peer={ctx.Peer?.PlayerId}");
            });
            s.ServerStarted += () => { _hasSent = false; Mirror.Reset(); _written = false; _hostSaveName = null; _hasHostStored = false; };
            s.ClientJoined += () => { Mirror.Reset(); _written = false; };
            s.ServerStopped += () => { _hasSent = false; };
            s.ClientDisconnected += _ => EndSession();
        }

        static void GuestReceive(GameSettingsState m)
        {
            if (!Mod.IsNetworkActive || Mod.IsHost) return;
            if (!Mirror.SetHost(new GameSettingsValues(m.Tarr, m.Feral, m.Damage))) return;
            Mod.Diagnostics?.Record("world", "game-settings-received", $"tarr={m.Tarr}; feral={m.Feral}; damage={m.Damage}");
            Enforce();
        }

        /// <summary>Guest: writes the host values once the game's director exists and the world is up.</summary>
        static void Enforce()
        {
            if (!Mirror.HostKnown || !GameState.Ready || GameState.Loading || !TryRead(out var cur)) return;
            if (!Mirror.NeedsWrite(cur)) return;
            try
            {
                Mirror.RememberOriginal(cur);
                Write(Mirror.Host); _written = true;
                Mod.Diagnostics?.Record("world", "game-settings-applied", $"tarr={Mirror.Host.Tarr}; feral={Mirror.Host.Feral}; damage={Mirror.Host.Damage}; was-tarr={cur.Tarr}; was-feral={cur.Feral}; was-damage={cur.Damage}");
            }
            catch (Exception e) { HookGuard.Fail("GameSettingsDirector", e); }
        }

        /// <summary>The session ended: the guest's own values come back, so nothing of the host's world stays in its save.</summary>
        static void EndSession()
        {
            try
            {
                if (_written && Mirror.HasOriginal) { Write(Mirror.Original); Mod.Diagnostics?.Record("world", "game-settings-restored", $"tarr={Mirror.Original.Tarr}; feral={Mirror.Original.Feral}; damage={Mirror.Original.Damage}"); }
            }
            catch (Exception e) { HookGuard.Fail("GameSettingsDirector", e); }
            finally { Mirror.Reset(); _written = false; }
        }

        static void HostPublish()
        {
            if (!TryRead(out var v) || (_hasSent && _lastSent.Same(v))) return;
            _lastSent = v; _hasSent = true;
            Mod.Node.SendToAll(new GameSettingsState { Tarr = v.Tarr, Feral = v.Feral, Damage = v.Damage });
            Mod.Diagnostics?.Record("world", "game-settings-published", $"tarr={v.Tarr}; feral={v.Feral}; damage={v.Damage}");
        }

        static bool HostRestoreAndPersist()
        {
            if (!GameState.Ready || !TryRead(out var current)) return false;
            string save;
            try { save = GameContext.Instance?.AutoSaveDirector?.CurrentSaveGameName(); }
            catch { save = null; }
            if (string.IsNullOrWhiteSpace(save)) return true;

            if (!string.Equals(save, _hostSaveName, StringComparison.Ordinal))
            {
                _hostSaveName = save;
                _hasHostStored = false;
                string path = HostSettingsPath(save);
                try
                {
                    if (File.Exists(path))
                    {
                        var lines = File.ReadAllLines(path);
                        if (lines.Length == 3 && bool.TryParse(lines[0], out bool tarr) && bool.TryParse(lines[1], out bool feral) &&
                            float.TryParse(lines[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float damage))
                        {
                            var stored = new GameSettingsValues(tarr, feral, damage);
                            Write(stored);
                            TryRead(out current);
                            Mod.Diagnostics?.Record("world", "game-settings-restored-from-save", $"tarr={stored.Tarr}; feral={stored.Feral}; damage={stored.Damage}");
                        }
                    }
                }
                catch (Exception e) { Rl.Warn("settings-store-read", "saved world settings could not be read: " + e.Message); }
                _hostStored = current; _hasHostStored = true;
                PersistHostSettings(path, current);
                _hasSent = false;
                return true;
            }

            if (!_hasHostStored || !_hostStored.Same(current))
            {
                _hostStored = current; _hasHostStored = true;
                PersistHostSettings(HostSettingsPath(save), current);
            }
            return true;
        }

        static string HostSettingsPath(string save)
        {
            var key = Convert.ToBase64String(Encoding.UTF8.GetBytes(save)).TrimEnd('=').Replace('/', '_').Replace('+', '-');
            return Path.Combine(Lycoreia.Owned.Shared.Utils.ModPaths.DataDirectory, "WorldSettings", key + ".txt");
        }

        static void PersistHostSettings(string path, GameSettingsValues values)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllLines(temporary, new[] { values.Tarr.ToString(), values.Feral.ToString(), values.Damage.ToString("R", CultureInfo.InvariantCulture) });
                File.Move(temporary, path, true);
            }
            catch (Exception e) { Rl.Warn("settings-store-write", "world settings could not be saved: " + e.Message); }
        }

        public sealed class SyncPump : IFramePump
        {
            public string Name => "game-settings";
            public void Pump()
            {
                double now = Time.unscaledTimeAsDouble; if (now < _nextCheck) return; _nextCheck = now + 1.0;
                if (!GameState.Ready || GameState.Loading)
                {
                    // The save can reload without changing its name. Re-read its sidecar
                    // after load instead of treating the game's transient defaults as edits.
                    if (!Mod.IsNetworkActive || Mod.IsHost)
                    {
                        _hostSaveName = null; _hasHostStored = false; _hasSent = false;
                    }
                    return;
                }
                // Scripted world settings are not part of GameSettingsModel.Pull, so keep
                // this save's values across ordinary offline loads as well as co-op reloads.
                if (!Mod.IsNetworkActive) { HostRestoreAndPersist(); return; }
                if (Mod.IsHost) { HostRestoreAndPersist(); HostPublish(); } else Enforce();
            }
        }
    }
}

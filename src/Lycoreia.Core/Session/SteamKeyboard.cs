// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System;
using System.Runtime.InteropServices;

namespace Lycoreia
{
    public static unsafe class SteamKeyboard
    {
        /// <summary>EFloatingGamepadTextInputMode.</summary>
        public enum Mode { SingleLine = 0, MultipleLines = 1, Email = 2, Numeric = 3 }

        static int _state;   // 0 not tried, 1 ready, -1 unavailable
        static IntPtr _utils;
        static delegate* unmanaged[Cdecl]<IntPtr, byte> _onDeck, _bigPicture;
        static delegate* unmanaged[Cdecl]<IntPtr, int, int, int, int, int, byte> _showFloating;

        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);

        static bool Ready()
        {
            if (_state != 0) return _state == 1;
            try
            {
                if (!OperatingSystem.IsWindows()) { _state = -1; return false; }
                var lib = GetModuleHandleW("steam_api64.dll");
                if (lib == IntPtr.Zero) return false;                                   // not loaded yet: asked again next time
                if (SteamApi.SteamAPI_GetHSteamUser() == 0) return false;               // Steam not initialised (yet)
                if (!System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, "SteamAPI_SteamUtils_v010", out var get)
                    || !System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, "SteamAPI_ISteamUtils_ShowFloatingGamepadTextInput", out var show))
                { _state = -1; Log.Info("Steam on-screen keyboard: not in this Steam API, using our own"); return false; }
                _utils = ((delegate* unmanaged[Cdecl]<IntPtr>)get)();
                if (_utils == IntPtr.Zero) { _state = -1; return false; }
                _showFloating = (delegate* unmanaged[Cdecl]<IntPtr, int, int, int, int, int, byte>)show;
                if (System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, "SteamAPI_ISteamUtils_IsSteamRunningOnSteamDeck", out var deck)) _onDeck = (delegate* unmanaged[Cdecl]<IntPtr, byte>)deck;
                if (System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, "SteamAPI_ISteamUtils_IsSteamInBigPictureMode", out var big)) _bigPicture = (delegate* unmanaged[Cdecl]<IntPtr, byte>)big;
                _state = 1;
                Log.Info($"Steam on-screen keyboard ready (Steam Deck {OnSteamDeck}, Big Picture {InBigPicture})");
                return true;
            }
            catch (Exception e) { _state = -1; Log.Warn("Steam on-screen keyboard unavailable: " + e.Message); return false; }
        }

        public static bool OnSteamDeck { get { try { return _state == 1 && _onDeck != null && _onDeck(_utils) != 0; } catch { return false; } } }
        public static bool InBigPicture { get { try { return _state == 1 && _bigPicture != null && _bigPicture(_utils) != 0; } catch { return false; } } }

        /// <summary>
        /// Shows Steam's floating keyboard next to a text field (screen pixels, top-left origin). Only on a Steam Deck or in Big Picture,
        /// where Steam draws it; false everywhere else, and then the caller shows its own keyboard.
        /// </summary>
        public static bool TryShow(Mode mode, int x, int y, int width, int height)
        {
            try
            {
                if (!Ready() || (!OnSteamDeck && !InBigPicture)) return false;
                bool shown = _showFloating(_utils, (int)mode, x, y, width, height) != 0;
                Mod.Diagnostics?.Record("input", "steam-keyboard", $"shown={shown}; mode={mode}; deck={OnSteamDeck}; bigPicture={InBigPicture}");
                return shown;
            }
            catch (Exception e) { Log.Warn("Steam on-screen keyboard failed: " + e.Message); _state = -1; return false; }
        }
    }
}

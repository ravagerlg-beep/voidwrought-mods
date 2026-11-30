using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using UnityEngine;
using VoidwroughtCore;

namespace VoidWroughtModMenu
{
    [BepInPlugin("dev.local.voidwrought.modmenu", "VoidWrought Mod Menu", "1.0.0")]
    public class ModMenuPlugin : BaseUnityPlugin
    {
        private const int CurrencyAmount = 1000;

        private ManualLogSource _log;
        private bool _visible;
        private Rect _window = new Rect(30, 30, 340, 520);
        private Vector2 _scroll;
        private bool _godMode;
        private bool _noclip;
        private string _status = "";
        private bool _cursorCaptured;
        private bool _savedCursorVisible;
        private CursorLockMode _savedCursorLock;

        private void Awake()
        {
            _log = Logger;
            _log.LogInfo("VoidWrought Mod Menu loaded. Press F1 in-game.");
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                _visible = !_visible;
                _log.LogInfo($"Mod menu: {(_visible ? "shown" : "hidden")}");
                if (_visible) CaptureCursor(); else RestoreCursor();
            }
        }

        private void OnGUI()
        {
            if (!_visible || !GameReady())
                return;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            _window = GUI.Window(0x56574D, _window, DrawWindow, "VoidWrought Mod Menu");
        }

        private static bool GameReady()
        {
            try
            {
                return Core.Player != null
                    && Core.Player.Player != null
                    && Core.Player.Inventory != null
                    && Core.Player.Inventory.Initialized
                    && Core.Game != null
                    && Core.Game.Settings != null;
            }
            catch
            {
                return false;
            }
        }

        private void Status(string msg)
        {
            _status = msg;
            _log.LogInfo(msg);
        }

        private void CaptureCursor()
        {
            if (!_cursorCaptured)
            {
                _savedCursorVisible = Cursor.visible;
                _savedCursorLock = Cursor.lockState;
                _cursorCaptured = true;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void RestoreCursor()
        {
            if (_cursorCaptured)
            {
                Cursor.visible = _savedCursorVisible;
                Cursor.lockState = _savedCursorLock;
                _cursorCaptured = false;
            }
        }

        private void DrawWindow(int id)
        {
            var player = Core.Player.Player;
            var stats = player.Stats;
            var settings = Core.Game.Settings;
            var inv = Core.Player.Inventory;

            GUILayout.BeginVertical();

            GUILayout.Label($"HP: {stats.Health} / {stats.MaxHealth}");
            GUILayout.Space(4);

            // --- Player ---
            GUILayout.Label("Player", GUI.skin.box);
            var god = GUILayout.Toggle(_godMode, " God Mode");
            if (god != _godMode)
            {
                _godMode = god;
                stats.SetGodMode(god);
                Status($"God mode {(god ? "ON" : "OFF")}");
            }

            var noclip = GUILayout.Toggle(_noclip, " Free Camera (noclip)");
            if (noclip != _noclip)
            {
                _noclip = noclip;
                SetNoclip(noclip);
                Status($"Noclip {(noclip ? "ON" : "OFF")}");
            }

            if (GUILayout.Button("Heal to Full"))
            {
                stats.HealToMax();
                Status("Healed to full");
            }

            GUILayout.Space(6);

            // --- Currencies ---
            GUILayout.Label("Currencies (+" + CurrencyAmount + ")", GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(240));

            CurrencyRow("Ichor", settings.IchorCurrency);
            CurrencyRow("Trace Metal", settings.TraceMetalCurrency);
            CurrencyRow("Salt", settings.SaltCurrency);
            CurrencyRow("Charge", settings.ChargeCurrency);
            CurrencyRow("Damage Upgrade", settings.DamageUpgradeCurrency);
            CurrencyRow("Excavation Crew", settings.ExcavationCrewCurrency);
            CurrencyRow("Mini Charge", settings.MiniChargeCurrency);

            GUILayout.EndScrollView();

            if (GUILayout.Button("Refill Charge"))
            {
                var max = inv.Currencies.TryGetValue(settings.MaxChargeCurrency.ID, out var m) ? m : 0;
                inv.SetCurrency(settings.ChargeCurrency.ID, max);
                Status($"Charge refilled to {max}");
            }

            GUILayout.Space(4);
            if (!string.IsNullOrEmpty(_status))
                GUILayout.Label(_status);

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        private void CurrencyRow(string label, Currency currency)
        {
            if (currency == null)
                return;

            GUILayout.BeginHorizontal();
            var amount = Core.Player.Inventory.Currencies.TryGetValue(currency.ID, out var v) ? v : 0;
            GUILayout.Label($"{label}: {amount}", GUILayout.Width(140));
            if (GUILayout.Button("+" + CurrencyAmount, GUILayout.Width(80)))
            {
                Core.Player.Inventory.AddCurrency(currency.ID, CurrencyAmount);
                Status($"+{CurrencyAmount} {label}");
            }
            GUILayout.EndHorizontal();
        }

        private void SetNoclip(bool value)
        {
            var player = Core.Player.Player;
            player.SetHidden(value, alsoAffectTriggerInteraction: true);
            player.StateMachine.ChangeState(value ? player.NoclipState : player.IdleState);
        }
    }
}

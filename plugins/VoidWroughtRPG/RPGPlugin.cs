using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using VoidwroughtCore;
using World;

namespace VoidWroughtRPG
{
    [BepInPlugin("dev.local.voidwrought.rpgscaling", "VoidWrought RPG Scaling", "1.0.0")]
    public class RPGScalingPlugin : BaseUnityPlugin
    {
        internal const string BossCountParam = "RPG Bosses Slain";

        internal static ManualLogSource Log;
        internal static ConfigEntry<int> DamagePerBossCfg;
        internal static ConfigEntry<bool> LogAllKillsCfg;
        internal static ConfigEntry<string> BossKeywordsCfg;

        private static int _bossesSlain = -1; // -1 = not loaded yet
        private static bool _overlayVisible;
        private static Rect _window = new Rect(30, 140, 260, 90);
        private static string _toast = "";
        private static float _toastUntil;

        private void Awake()
        {
            Log = Logger;
            DamagePerBossCfg = Config.Bind("RPG", "DamagePerBoss", 3,
                "Flat damage bonus granted per boss slain.");
            LogAllKillsCfg = Config.Bind("RPG", "LogAllKills", true,
                "Log scene/FSM/object name of every enemy kill (used to identify bosses).");
            BossKeywordsCfg = Config.Bind("RPG", "BossKeywords", "boss",
                "Comma-separated keywords; a kill counts as a boss if the scene name, " +
                "FSM name or object name contains any of them (case-insensitive).");

            new Harmony("dev.local.voidwrought.rpgscaling").PatchAll();
            DontDestroyOnLoad(gameObject);
            Log.LogInfo($"RPG Scaling loaded. Damage per boss: {DamagePerBossCfg.Value}. Press F3 for status.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3))
                _overlayVisible = !_overlayVisible;

            TryLoadBossCount();
        }

        private void OnGUI()
        {
            if (_overlayVisible && BossCountLoaded)
            {
                _window = GUI.Window(0x525047, _window, DrawWindow, "RPG Scaling");
            }

            if (!string.IsNullOrEmpty(_toast) && Time.unscaledTime < _toastUntil)
            {
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    alignment = TextAnchor.UpperCenter,
                    normal = { textColor = new Color(1f, 0.85f, 0.3f) }
                };
                GUI.Label(new Rect(0, 60, Screen.width, 30), _toast, style);
            }
        }

        private static void DrawWindow(int id)
        {
            GUILayout.Label($"Bosses slain: {BossesSlain}");
            GUILayout.Label($"Damage bonus: +{TotalDamageBonus}");
            if (GUILayout.Button("Reset boss count"))
            {
                SetBossesSlain(0);
                Log?.LogInfo("Boss count reset to 0");
            }
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        internal static bool BossCountLoaded => _bossesSlain >= 0;
        internal static int BossesSlain => Math.Max(0, _bossesSlain);
        internal static int TotalDamageBonus => BossesSlain * DamagePerBossCfg.Value;

        private void TryLoadBossCount()
        {
            if (_bossesSlain >= 0)
                return;
            try
            {
                if (Core.SaveLoad != null && Core.SaveLoad.SaveDataCreated)
                    _bossesSlain = Core.SaveLoad.GetGlobalParameterValue(BossCountParam);
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Could not load boss count: {e.Message}");
            }
        }

        internal static void SetBossesSlain(int value)
        {
            _bossesSlain = value;
            try
            {
                if (Core.SaveLoad != null && Core.SaveLoad.SaveDataCreated)
                    Core.SaveLoad.SetGlobalParameterValue(BossCountParam, value);
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Could not save boss count: {e.Message}");
            }
        }

        internal static void ShowToast(string text, float seconds = 2.5f)
        {
            _toast = text;
            _toastUntil = Time.unscaledTime + seconds;
        }

        internal static void OnEnemyKilled(Damageable damageable)
        {
            var sceneName = SceneManager.GetActiveScene().name;
            var fsmName = damageable.stateMachine != null ? damageable.stateMachine.FsmName : "";
            var goName = damageable.gameObject.name;

            if (LogAllKillsCfg.Value)
                Log?.LogInfo($"[Kill] scene='{sceneName}' fsm='{fsmName}' go='{goName}' layer={damageable.gameObject.layer}");

            if (!IsBossKill(sceneName, fsmName, goName))
                return;

            var slain = BossesSlain + 1;
            SetBossesSlain(slain);
            var bonus = TotalDamageBonus;
            Log?.LogInfo($"[Boss kill #{slain}] '{fsmName}' in '{sceneName}' — damage bonus now +{bonus}");
            ShowToast($"BOSS SLAIN! Damage bonus +{bonus}", 3f);
        }

        private static bool IsBossKill(string sceneName, string fsmName, string goName)
        {
            var keywords = BossKeywordsCfg.Value.Split(',');
            foreach (var raw in keywords)
            {
                var kw = raw.Trim();
                if (kw.Length == 0)
                    continue;
                var cmp = StringComparison.OrdinalIgnoreCase;
                if (sceneName.IndexOf(kw, cmp) >= 0
                    || fsmName.IndexOf(kw, cmp) >= 0
                    || goName.IndexOf(kw, cmp) >= 0)
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Damageable), "Kill")]
    internal static class DamageableKillPatch
    {
        private static void Prefix(Damageable __instance)
        {
            try
            {
                RPGScalingPlugin.OnEnemyKilled(__instance);
            }
            catch (Exception e)
            {
                RPGScalingPlugin.Log?.LogError($"OnEnemyKilled failed: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(HurtboxBase), "get_Damage")]
    internal static class PlayerDamagePatch
    {
        private static void Postfix(HurtboxBase __instance, ref int __result)
        {
            if (__instance is PlayerBasicAttackHurtbox)
                __result += RPGScalingPlugin.TotalDamageBonus;
        }
    }
}

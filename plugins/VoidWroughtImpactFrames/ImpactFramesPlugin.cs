using System;
using System.Collections;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using UnityEngine;
using World;

namespace VoidWroughtImpactFrames
{
    [BepInPlugin("dev.local.voidwrought.impactframes", "VoidWrought Impact Frames", "1.0.0")]
    public class ImpactFramesPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> EnabledCfg;
        internal static ConfigEntry<float> HitstopDurationCfg;
        internal static ConfigEntry<float> HitstopScaleCfg;
        internal static ConfigEntry<float> MinIntervalCfg;
        internal static ConfigEntry<bool> BossHitsOnlyCfg;

        private static float _lastHitstop = -999f;
        private static bool _hitstopActive;
        private static float _restoreTimeScale = 1f;

        private void Awake()
        {
            _instance = this;
            Log = Logger;
            EnabledCfg = Config.Bind("Impact", "Enabled", true, "Enable hit-stop on hit.");
            HitstopDurationCfg = Config.Bind("Impact", "HitstopDuration", 0.08f,
                "Real-time seconds of slow-down per hit.");
            HitstopScaleCfg = Config.Bind("Impact", "HitstopScale", 0.08f,
                "Time scale during hit-stop (0.05 = near freeze). 0 disables slow-down and uses a tiny freeze instead.");
            MinIntervalCfg = Config.Bind("Impact", "MinInterval", 0.15f,
                "Minimum real-time seconds between hit-stops (prevents permanent slow-mo on multi-hit). ");
            BossHitsOnlyCfg = Config.Bind("Impact", "BossHitsOnly", false,
                "If true, hit-stop only triggers on enemies whose name contains a boss keyword.");

            new Harmony("dev.local.voidwrought.impactframes").PatchAll();
            DontDestroyOnLoad(gameObject);
            Log.LogInfo("Impact Frames loaded.");
        }

        internal static void TriggerHitstop()
        {
            if (!EnabledCfg.Value || _hitstopActive)
                return;
            if (Time.unscaledTime - _lastHitstop < MinIntervalCfg.Value)
                return;

            _lastHitstop = Time.unscaledTime;
            _hitstopActive = true;
            _restoreTimeScale = Time.timeScale;
            Time.timeScale = Mathf.Max(HitstopScaleCfg.Value, 0.0001f);
            StartCoroutineOf(DoRestore());
        }

        private static IEnumerator DoRestore()
        {
            yield return new WaitForSecondsRealtime(HitstopDurationCfg.Value);
            Time.timeScale = _restoreTimeScale;
            _hitstopActive = false;
        }

        // Coroutines must be started on a MonoBehaviour; use this plugin instance.
        private static ImpactFramesPlugin _instance;

        private static void StartCoroutineOf(IEnumerator routine)
        {
            if (_instance != null)
                _instance.StartCoroutine(routine);
            else
            {
                // Fallback: restore next frame-ish without coroutine is unsafe; log once.
                Log?.LogWarning("Hitstop coroutine could not start (plugin not initialized).");
            }
        }

        internal static bool IsBoss(Damageable damageable)
        {
            var blob = damageable.gameObject.name
                + "|" + (damageable.transform.parent != null ? damageable.transform.parent.name : "")
                + "|" + damageable.transform.root.name;
            return blob.IndexOf("boss", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    [HarmonyPatch(typeof(Damageable), "ChangeHealthBy")]
    internal static class DamageableHitPatch
    {
        private static void Postfix(Damageable __instance, int damage)
        {
            try
            {
                if (damage <= 0)
                    return;
                if (__instance.gameObject.layer != LayerMask.NameToLayer("Enemy Body"))
                    return;
                if (ImpactFramesPlugin.BossHitsOnlyCfg.Value && !ImpactFramesPlugin.IsBoss(__instance))
                    return;
                ImpactFramesPlugin.TriggerHitstop();
            }
            catch (Exception e)
            {
                ImpactFramesPlugin.Log?.LogError($"Hitstop failed: {e}");
            }
        }
    }
}

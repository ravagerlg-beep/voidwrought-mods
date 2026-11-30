using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HutongGames.PlayMaker;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Utility.SaveLoad;
using VoidwroughtCore;
using World;

namespace VoidWroughtRPG
{
    [BepInPlugin("dev.local.voidwrought.rpgscaling", "VoidWrought RPG Scaling", "1.1.0")]
    public class RPGScalingPlugin : BaseUnityPlugin
    {
        internal const string XpParam = "RPG XP";
        internal const string LevelParam = "RPG Level";

        internal static ManualLogSource Log;
        internal static ConfigEntry<int> XpPerKillCfg;
        internal static ConfigEntry<int> BossXpBonusCfg;
        internal static ConfigEntry<int> DamagePerLevelCfg;
        internal static ConfigEntry<int> XpBaseCfg;
        internal static ConfigEntry<bool> LogAllKillsCfg;
        internal static ConfigEntry<string> BossKeywordsCfg;

        private static int _xp = -1;      // -1 = not loaded yet
        private static int _level = -1;
        private static bool _damageLogged;
        private static float _nextDamageLogAttempt;
        private static bool _damageLogWarned;
        private static bool _overlayVisible;
        private static Rect _window = new Rect(30, 140, 280, 120);
        private static string _toast = "";
        private static float _toastUntil;

        private void Awake()
        {
            Log = Logger;
            XpPerKillCfg = Config.Bind("RPG", "XpPerKill", 10,
                "XP granted per enemy kill.");
            BossXpBonusCfg = Config.Bind("RPG", "BossXpBonus", 100,
                "Bonus XP granted when a kill matches a boss keyword.");
            DamagePerLevelCfg = Config.Bind("RPG", "DamagePerLevel", 2,
                "Flat damage bonus per level.");
            XpBaseCfg = Config.Bind("RPG", "XpBase", 100,
                "Base XP cost; level N -> N+1 costs XpBase * N.");
            LogAllKillsCfg = Config.Bind("RPG", "LogAllKills", true,
                "Log scene/FSM/object name of every enemy kill (used to identify bosses).");
            BossKeywordsCfg = Config.Bind("RPG", "BossKeywords", "boss",
                "Comma-separated keywords; a kill grants BossXpBonus if the scene name, " +
                "FSM name or object name contains any of them (case-insensitive).");

            new Harmony("dev.local.voidwrought.rpgscaling").PatchAll();
            DontDestroyOnLoad(gameObject);
            Log.LogInfo($"RPG Scaling loaded. {XpPerKillCfg.Value} XP/kill, +{DamagePerLevelCfg.Value} dmg/level. Press F3 for status.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3))
                _overlayVisible = !_overlayVisible;

            TryLoadProgress();
            TryLogDamageValues();
        }

        private void TryLogDamageValues()
        {
            if (_damageLogged || Time.unscaledTime < _nextDamageLogAttempt)
                return;
            _nextDamageLogAttempt = Time.unscaledTime + 1f;
            try
            {
                if (Core.SaveLoad == null || !Core.SaveLoad.SaveDataCreated
                    || Core.Player == null || Core.Player.Player == null || !Core.Player.Inventory.Initialized)
                    return;

                var hurtboxes = UnityEngine.Object.FindObjectsOfType<PlayerBasicAttackHurtbox>();
                if (hurtboxes.Length == 0)
                    return;

                _damageLogged = true;
                foreach (var h in hurtboxes)
                {
                    Log?.LogInfo($"[Damage] {h.gameObject.name}: base={h.damageAmount} charge={h.IsChargeAttack} " +
                        $"effective={h.Damage} (incl. +{TotalDamageBonus} RPG bonus)");
                }
            }
            catch (Exception e)
            {
                if (!_damageLogWarned)
                {
                    _damageLogWarned = true;
                    Log?.LogWarning($"Damage logging failed: {e.Message}");
                }
            }
        }

        private void OnGUI()
        {
            if (_overlayVisible && ProgressLoaded)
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
            GUILayout.Label($"Level: {Level}");
            GUILayout.Label($"XP: {Xp} / {XpToNext} (next level)");
            GUILayout.Label($"Damage bonus: +{TotalDamageBonus}");
            if (GUILayout.Button("Reset progress"))
            {
                _xp = 0;
                _level = 1;
                SaveProgress();
                Log?.LogInfo("RPG progress reset");
            }
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        internal static bool ProgressLoaded => _level >= 1;
        internal static int Level => Math.Max(1, _level);
        internal static int Xp => Math.Max(0, _xp);
        internal static int XpToNext => XpBaseCfg.Value * Level;
        internal static int TotalDamageBonus => (Level - 1) * DamagePerLevelCfg.Value;

        private static float _nextLoadAttempt;
        private static bool _loadWarned;

        private void TryLoadProgress()
        {
            if (_level >= 1 || Time.unscaledTime < _nextLoadAttempt)
                return;
            _nextLoadAttempt = Time.unscaledTime + 1f;
            try
            {
                var saveData = Core.SaveLoad?.SaveData;
                var playthrough = saveData?.GetLatestPlaythrough();
                if (playthrough == null)
                    return;

                _xp = playthrough.GlobalParameters.TryGetValue(XpParam, out var xp) ? xp.Value : 0;
                _level = playthrough.GlobalParameters.TryGetValue(LevelParam, out var lv) ? lv.Value : 1;
                if (_level < 1)
                    _level = 1;
            }
            catch (Exception e)
            {
                if (!_loadWarned)
                {
                    _loadWarned = true;
                    Log?.LogWarning($"Could not load RPG progress: {e.Message}");
                }
            }
        }

        private static void SetParamValue(string name, int value)
        {
            var playthrough = Core.SaveLoad.SaveData.GetLatestPlaythrough();
            playthrough.GlobalParameters[name] = new GlobalParameterRuntime(name, value, 0);
        }

        private static void SaveProgress()
        {
            try
            {
                if (Core.SaveLoad != null && Core.SaveLoad.SaveDataCreated)
                {
                    SetParamValue(XpParam, Xp);
                    SetParamValue(LevelParam, Level);
                }
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Could not save RPG progress: {e.Message}");
            }
        }

        internal static void ShowToast(string text, float seconds = 2.5f)
        {
            _toast = text;
            _toastUntil = Time.unscaledTime + seconds;
        }

        internal static void OnEnemyKilled(Damageable damageable)
        {
            if (damageable.gameObject.layer != LayerMask.NameToLayer("Enemy Body"))
                return;

            var sceneName = SceneManager.GetActiveScene().name;
            var fsms = damageable.GetComponents<PlayMakerFSM>();
            var fsmName = damageable.stateMachine != null ? damageable.stateMachine.FsmName : "";
            var allFsmNames = string.Join("+", System.Linq.Enumerable.Select(fsms, f => f.FsmName));
            var goName = damageable.gameObject.name;
            var parentName = damageable.transform.parent != null ? damageable.transform.parent.name : "";
            var rootName = damageable.transform.root.name;

            if (LogAllKillsCfg.Value)
                Log?.LogInfo($"[Kill] scene='{sceneName}' fsm='{fsmName}' allFSM='{allFsmNames}' go='{goName}' parent='{parentName}' root='{rootName}'");

            var namesBlob = fsmName + "|" + allFsmNames + "|" + goName + "|" + parentName + "|" + rootName;
            var isBoss = IsBossKill(sceneName, namesBlob);
            var gained = XpPerKillCfg.Value + (isBoss ? BossXpBonusCfg.Value : 0);
            GrantXp(gained, isBoss, fsmName, sceneName);
        }

        private static void GrantXp(int amount, bool isBoss, string fsmName, string sceneName)
        {
            if (!ProgressLoaded || amount <= 0)
                return;

            _xp += amount;
            var leveledUp = false;
            while (_xp >= XpToNext)
            {
                _xp -= XpToNext;
                _level++;
                leveledUp = true;
            }
            if (leveledUp)
                _damageLogged = false; // re-log effective damage with new bonus
            SaveProgress();

            if (isBoss)
            {
                Log?.LogInfo($"[Boss kill] '{fsmName}' in '{sceneName}' — +{amount} XP");
                ShowToast($"BOSS SLAIN! +{amount} XP", 3f);
            }
            else if (leveledUp)
            {
                ShowToast($"LEVEL UP! Level {Level} (+{TotalDamageBonus} dmg)", 3f);
            }
        }

        private static bool IsBossKill(string sceneName, string namesBlob)
        {
            var keywords = BossKeywordsCfg.Value.Split(',');
            foreach (var raw in keywords)
            {
                var kw = raw.Trim();
                if (kw.Length == 0)
                    continue;
                var cmp = StringComparison.OrdinalIgnoreCase;
                if (sceneName.IndexOf(kw, cmp) >= 0
                    || namesBlob.IndexOf(kw, cmp) >= 0)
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

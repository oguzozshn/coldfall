using System;
using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
    public enum CombatFeedbackKind
    {
        None = 0,
        ZombieHit = 1,
        ZombieKill = 2,
        Shove = 3,
        WallClip = 4,
        ShotMiss = 5,
    }

    /// <summary>
    /// Shared lightweight feedback channel connecting <c>Coldfall.Player</c> / <c>Coldfall.Agents</c>
    /// hits to the crosshair hitmarker, target HP bar, and charge gauge in <c>Coldfall.Presentation</c>
    /// without coupling assemblies.
    /// </summary>
    public static class CombatFeedbackState
    {
        public static CombatFeedbackKind LastKind { get; private set; }
        public static float LastEventTime { get; private set; } = -10f;
        public static float LastDamage { get; private set; }
        public static float LastTargetHp01 { get; private set; } = 1f;
        public static string LastLabel { get; private set; } = string.Empty;
        public static bool ShowTargetHpBar { get; private set; }

        public static bool IsCharging { get; set; }
        public static float Charge01 { get; set; }
        public static float LastPlayerDamageTime { get; private set; } = -10f;
        public static float LastPlayerDamageAmount { get; private set; }
        public static event Action OnZombieKilled;

        public static void ReportPlayerDamaged(float amount)
        {
            LastPlayerDamageTime = Time.unscaledTime;
            LastPlayerDamageAmount = amount;
        }

        public static void ReportZombieKilled()
        {
            OnZombieKilled?.Invoke();
        }

        public static void ReportHit(ZombieHitZone zone, float damage, float hp01, bool killed)
        {
            LastKind = killed ? CombatFeedbackKind.ZombieKill : CombatFeedbackKind.ZombieHit;
            LastEventTime = Time.unscaledTime;
            LastDamage = damage;
            LastTargetHp01 = Mathf.Clamp01(hp01);
            ShowTargetHpBar = true;
            LastLabel = killed
                ? "KILLED!"
                : zone == ZombieHitZone.Head
                    ? $"HEAD  -{Mathf.RoundToInt(damage)}"
                    : $"HIT  -{Mathf.RoundToInt(damage)}";
        }

        public static void ReportShove()
        {
            LastKind = CombatFeedbackKind.Shove;
            LastEventTime = Time.unscaledTime;
            LastDamage = 0f;
            ShowTargetHpBar = false;
            LastLabel = "SHOVED";
        }

        public static void ReportWallClip()
        {
            LastKind = CombatFeedbackKind.WallClip;
            LastEventTime = Time.unscaledTime;
            LastDamage = 0f;
            ShowTargetHpBar = false;
            LastLabel = "BLOCKED (WALL)";
        }

        public static void ReportShotMiss()
        {
            LastKind = CombatFeedbackKind.ShotMiss;
            LastEventTime = Time.unscaledTime;
            LastDamage = 0f;
            ShowTargetHpBar = false;
            LastLabel = string.Empty;
        }

        public static void Reset()
        {
            LastKind = CombatFeedbackKind.None;
            LastEventTime = -10f;
            LastDamage = 0f;
            LastTargetHp01 = 1f;
            ShowTargetHpBar = false;
            LastLabel = string.Empty;
            IsCharging = false;
            Charge01 = 0f;
            LastPlayerDamageTime = -10f;
            LastPlayerDamageAmount = 0f;
        }
    }
}

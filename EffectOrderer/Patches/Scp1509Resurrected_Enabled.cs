using CustomPlayerEffects;
using HarmonyLib;
using PlayerRoles;
using PlayerStatsSystem;
using UnityEngine;

namespace EffectOrderer.Patches;

//Removes the annoying max hp constantly being set by the Scp109Resurrected effect
[HarmonyPatch(typeof(Scp1509Resurrected), nameof(Scp1509Resurrected.Enabled))]
internal static class Scp1509Resurrected_Enabled
{
    internal static bool Prefix(Scp1509Resurrected __instance)
    {
        if (__instance.Hub.IsSCP())
        {
            __instance._lastSaveTime = Time.timeSinceLevelLoad;
            __instance.Hub.playerStats.TryGetModule(out __instance._ahpStat);
            __instance.Hub.playerStats.TryGetModule(out __instance._hpStat);

            __instance._ahpStat.MaxValue = 25f;
            __instance._ahpStat.ServerAddProcess(25f, 25f, 0f, 0.7f, 0f, persistant: false);
            return false;
        }
        else
            return true;
    }
}

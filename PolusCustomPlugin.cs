using HarmonyLib;
using Hazel;
using Reactor.Networking.Attributes;
using System.Collections.Generic;
using UnityEngine;

namespace MyMod;

public enum CustomRoleType
{
    None,
    // Crewmates
    Sheriff,
    Medic,
    Turner,
    // Impostors
    Chef,
    TheGlitch,
    // Neutrals
    Singer,
    Fan,
    Dory,
    Jester
}

public enum CustomRpc : uint
{
    SetRole = 100,
    MedicRevive = 101,
    TurnerTwist = 102,
    ChefInvis = 103,
    ChefStoveTrap = 104,
    GlitchCrash = 105,
    SingerAbility = 106,
    FanProtect = 107,
    DoryScramble = 108,
    DoryWinCutscene = 109
}

public static class PolusRoleManager
{
    public static Dictionary<byte, CustomRoleType> PlayerRoles = new();
    public static HashSet<byte> PermanentlyMutedPlayers = new();
    public static HashSet<byte> MeetingMutedPlayers = new();

    public static CustomRoleType GetRole(byte playerId)
    {
        return PlayerRoles.TryGetValue(playerId, out var role) ? role : CustomRoleType.None;
    }

    public static bool IsNeutral(CustomRoleType role)
    {
        return role is CustomRoleType.Singer or CustomRoleType.Fan or CustomRoleType.Dory or CustomRoleType.Jester;
    }

    [MethodRpc((uint)CustomRpc.SetRole)]
    public static void RpcSetRole(PlayerControl player, byte roleId)
    {
        PlayerRoles[player.PlayerId] = (CustomRoleType)roleId;
    }
}

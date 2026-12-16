using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MyMod;

// 1. Assigns all custom roles when the match starts
[HarmonyPatch(typeof(RoleManager), nameof(RoleManager.SelectRoles))]
public static class AssignCustomRolesPatch
{
    public static void Postfix()
    {
        if (!AmongUsClient.Instance.AmHost) return;

        PolusRoleManager.PlayerRoles.Clear();
        PolusRoleManager.PermanentlyMutedPlayers.Clear();
        PolusRoleManager.MeetingMutedPlayers.Clear();

        var allPlayers = PlayerControl.AllPlayerControls.ToArray().Where(p => p != null && !p.Data.Disconnected).ToList();
        var crewPool = allPlayers.Where(p => !p.Data.Role.IsImpostor).OrderBy(_ => Random.value).ToList();
        var impPool = allPlayers.Where(p => p.Data.Role.IsImpostor).OrderBy(_ => Random.value).ToList();

        // Assign Impostor Roles (Chef, The Glitch)
        CustomRoleType[] impRoles = { CustomRoleType.Chef, CustomRoleType.TheGlitch };
        for (int i = 0; i < impPool.Count && i < impRoles.Length; i++)
            PolusRoleManager.RpcSetRole(impPool[i], (byte)impRoles[i]);

        // Assign Crewmate & Neutral Roles
        CustomRoleType[] nonImpRoles =
        {
            CustomRoleType.Sheriff, CustomRoleType.Medic, CustomRoleType.Turner,
            CustomRoleType.Singer, CustomRoleType.Fan, CustomRoleType.Dory, CustomRoleType.Jester
        };

        for (int i = 0; i < crewPool.Count && i < nonImpRoles.Length; i++)
            PolusRoleManager.RpcSetRole(crewPool[i], (byte)nonImpRoles[i]);
    }
}

// 2. Checks Jester exile win when someone gets voted out
[HarmonyPatch(typeof(ExileController), nameof(ExileController.Begin))]
public static class JesterExileCheckPatch
{
    public static void Postfix(NetworkedPlayerInfo exiled) => DoryAndJesterRoles.OnPlayerExiled(exiled);
}

// 3. Hotkeys (Q & E) + On-Screen Role & Cooldown HUD
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class RoleHudAndControlsPatch
{
    private static float abilityCooldown = 0f;

    public static void Postfix(HudManager __instance)
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || local.Data == null) return;

        if (abilityCooldown > 0f) abilityCooldown -= Time.deltaTime;
        var role = PolusRoleManager.GetRole(local.PlayerId);

        // Show Role & Controls in the Task List text box
        if (__instance.TaskPanel?.taskText != null && role != CustomRoleType.None)
        {
            string cdText = abilityCooldown > 0f ? $" (CD: {Mathf.CeilToInt(abilityCooldown)}s)" : " (READY)";
            __instance.TaskPanel.taskText.text = $"<color=#00FFFF><b>ROLE: {role}</b></color>{cdText}\n[Q] Primary Power | [E] Secondary / Rescue / Quest\n" + __instance.TaskPanel.taskText.text;
        }

        if (local.Data.IsDead || MeetingHud.Instance != null) return;

        // Find closest alive player or dead body
        PlayerControl closestPlayer = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => p != null && p.PlayerId != local.PlayerId && !p.Data.IsDead)
            .OrderBy(p => Vector2.Distance(local.transform.position, p.transform.position))
            .FirstOrDefault(p => Vector2.Distance(local.transform.position, p.transform.position) <= 1.8f);

        // [E] Secondary Action: Stove Trap 50/50 Rescue OR Singer/Fan Quests
        if (Input.GetKeyDown(KeyCode.E))
        {
            if (ImpostorRoles.StoveTrappedPlayerId != byte.MaxValue && !local.Data.Role.IsImpostor)
                ImpostorRoles.AttemptStoveRescue(local);
            else if (role == CustomRoleType.Singer)
                SingerAndFanRoles.CompleteSingerQuest(local);
            else if (role == CustomRoleType.Fan)
            {
                if (closestPlayer != null && PolusRoleManager.GetRole(closestPlayer.PlayerId) == CustomRoleType.Singer)
                    SingerAndFanRoles.FanGetAutograph(local, closestPlayer);
                else if (SingerAndFanRoles.ArtistQuestsDone < 4)
                    SingerAndFanRoles.ArtistQuestsDone++;
            }
        }

        // [Q] Primary Role Ability
        if (Input.GetKeyDown(KeyCode.Q) && abilityCooldown <= 0f)
        {
            switch (role)
            {
                case CustomRoleType.Sheriff when closestPlayer != null:
                    CrewmateRoles.SheriffAttemptKill(local, closestPlayer);
                    abilityCooldown = CrewmateRoles.SheriffCooldown;
                    break;
                case CustomRoleType.Medic:
                    var deadBody = Object.FindObjectsOfType<DeadBody>()
                        .FirstOrDefault(b => Vector2.Distance(local.transform.position, b.transform.position) <= 2.0f);
                    if (deadBody != null)
                    {
                        CrewmateRoles.RpcMedicRevive(local, deadBody.ParentId);
                        abilityCooldown = CrewmateRoles.MedicCooldown;
                    }
                    break;
                case CustomRoleType.Turner:
                    CrewmateRoles.TurnerTwistFate(local);
                    abilityCooldown = CrewmateRoles.TurnerCooldown;
                    break;
                case CustomRoleType.Chef:
                    ImpostorRoles.ChefToggleInvisibility(local);
                    abilityCooldown = 3f;
                    break;
                case CustomRoleType.TheGlitch:
                    ImpostorRoles.GlitchTriggerSystemCrash(local);
                    abilityCooldown = 199f;
                    break;
                case CustomRoleType.Singer:
                    byte tier = (byte)Mathf.Clamp(SingerAndFanRoles.SingerQuestsCompleted, 1, 4);
                    SingerAndFanRoles.SingerUseAbility(local, tier, closestPlayer != null ? closestPlayer.PlayerId : byte.MaxValue);
                    abilityCooldown = 25f;
                    break;
                case CustomRoleType.Fan when closestPlayer != null:
                    SingerAndFanRoles.FanUseEarplugs(local, closestPlayer);
                    abilityCooldown = SingerAndFanRoles.EarplugsCooldown;
                    break;
                case CustomRoleType.Dory when closestPlayer != null:
                    if (!DoryAndJesterRoles.DoryScrambledImpostors.Contains(closestPlayer.PlayerId))
                        DoryAndJesterRoles.DoryScrambleImpostor(local, closestPlayer);
                    else
                        DoryAndJesterRoles.DoryWhirlpoolKill(local, closestPlayer);
                    abilityCooldown = 20f;
                    break;
            }
        }

        // Chef Secondary Stove Trap on [T]
        if (role == CustomRoleType.Chef && Input.GetKeyDown(KeyCode.T) && abilityCooldown <= 0f)
        {
            ImpostorRoles.ChefUseStoveTrap(local);
            abilityCooldown = 30f;
        }
    }
}

using HarmonyLib;
using Reactor.Networking.Attributes;
using Reactor.Utilities;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MyMod;

public static class CrewmateRoles
{
    public static float SheriffCooldown = 25f;
    public static float MedicCooldown = 30f;
    public static float TurnerCooldown = 35f;

    public static bool IsReversedControls = false;
    public static bool IsFrozenByTurner = false;

    // 1. SHERIFF: Kills Impostors/Neutrals, backfires on Crewmates
    public static void SheriffAttemptKill(PlayerControl sheriff, PlayerControl target)
    {
        if (sheriff == null || target == null || target.Data.IsDead) return;

        var targetRole = PolusRoleManager.GetRole(target.PlayerId);
        bool isTargetEvil = target.Data.Role.IsImpostor || PolusRoleManager.IsNeutral(targetRole);

        if (isTargetEvil)
        {
            sheriff.RpcMurderPlayer(target, true);
        }
        else
        {
            // Backfires if target is a Crewmate
            sheriff.RpcMurderPlayer(sheriff, true);
        }
    }

    // 2. MEDIC: Revives ANY body (even Impostors), raises hands + green '+', and permanently mutes them
    [MethodRpc((uint)CustomRpc.MedicRevive)]
    public static void RpcMedicRevive(PlayerControl medic, byte targetId)
    {
        PlayerControl target = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == targetId);
        if (target == null) return;

        // Remove dead body from the map
        var body = Object.FindObjectsOfType<DeadBody>().FirstOrDefault(b => b.ParentId == targetId);
        if (body != null) Object.Destroy(body.gameObject);

        // Revive the player and permanently mute them in meetings
        target.Revive();
        PolusRoleManager.PermanentlyMutedPlayers.Add(targetId);

        // Visual effect: raise hands & float green '+' signs
        Coroutines.Start(CoMedicReviveEffect(medic, target));
    }

    private static IEnumerator CoMedicReviveEffect(PlayerControl medic, PlayerControl target)
    {
        // Brief pause/animation window
        float timer = 0f;
        while (timer < 2f)
        {
            timer += Time.deltaTime;
            // Spawn floating green '+' text indicators above the revived player
            if (Mathf.FloorToInt(timer * 5) != Mathf.FloorToInt((timer - Time.deltaTime) * 5))
            {
                var plusObj = new GameObject("MedicPlusSign");
                plusObj.transform.position = target.transform.position + new Vector3(Random.Range(-0.4f, 0.4f), 0.5f, -5f);
                var textMesh = plusObj.AddComponent<TextMesh>();
                textMesh.text = "+";
                textMesh.color = Color.green;
                textMesh.characterSize = 0.15f;
                textMesh.fontSize = 36;
                Object.Destroy(plusObj, 1.2f);
            }
            yield return null;
        }
    }

    // 3. TURNER: "Twist Fate" hits a random alive Impostor with 1 of 4 disruptions
    public static void TurnerTwistFate(PlayerControl turner)
    {
        var aliveImpostors = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => !p.Data.IsDead && !p.Data.Disconnected && p.Data.Role.IsImpostor)
            .ToList();

        if (aliveImpostors.Count == 0) return;

        var victim = aliveImpostors[Random.Range(0, aliveImpostors.Count)];
        int effectId = Random.Range(0, 4); // 0 = Reverse 8s, 1 = Freeze 4s, 2 = Fake Vent Hop, 3 = +10s Kill CD

        RpcTurnerTwist(turner, victim.PlayerId, (byte)effectId);
    }

    [MethodRpc((uint)CustomRpc.TurnerTwist)]
    public static void RpcTurnerTwist(PlayerControl turner, byte victimId, byte effectId)
    {
        PlayerControl victim = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == victimId);
        if (victim == null) return;

        switch (effectId)
        {
            case 0: // Reverse controls for 8s
                if (victim.AmOwner) Coroutines.Start(CoReverseControls(8f));
                break;
            case 1: // Freeze for 4s
                if (victim.AmOwner) Coroutines.Start(CoFreezePlayer(victim, 4f));
                break;
            case 2: // Fake vent hop animation
                victim.MyPhysics?.RpcEnterVent(0);
                Coroutines.Start(CoExitFakeVent(victim, 0.6f));
                break;
            case 3: // +10s Kill Cooldown
                if (victim.AmOwner) victim.SetKillTimer(victim.killTimer + 10f);
                break;
        }
    }

    private static IEnumerator CoReverseControls(float duration)
    {
        IsReversedControls = true;
        yield return new WaitForSeconds(duration);
        IsReversedControls = false;
    }

    private static IEnumerator CoFreezePlayer(PlayerControl player, float duration)
    {
        IsFrozenByTurner = true;
        player.moveable = false;
        yield return new WaitForSeconds(duration);
        player.moveable = true;
        IsFrozenByTurner = false;
    }

    private static IEnumerator CoExitFakeVent(PlayerControl player, float delay)
    {
        yield return new WaitForSeconds(delay);
        player.MyPhysics?.RpcExitVent(0);
    }
}

// Harmony Patches for Reverse Controls & Permanent Medic Meeting Mute
[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.FixedUpdate))]
public static class TurnerControlPatch
{
    public static void Postfix(PlayerPhysics __instance)
    {
        if (__instance.AmOwner && CrewmateRoles.IsReversedControls && __instance.body != null)
        {
            __instance.body.velocity = -__instance.body.velocity;
        }
    }
}

[HarmonyPatch(typeof(ChatController), nameof(ChatController.SendChat))]
public static class MedicMuteChatPatch
{
    public static bool Prefix()
    {
        byte localId = PlayerControl.LocalPlayer.PlayerId;
        if (PolusRoleManager.PermanentlyMutedPlayers.Contains(localId) ||
            PolusRoleManager.MeetingMutedPlayers.Contains(localId))
        {
            return false; // Blocks sending messages in meeting chat
        }
        return true;
    }
}

using HarmonyLib;
using Reactor.Networking.Attributes;
using Reactor.Utilities;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MyMod;

public static class ImpostorRoles
{
    public static HashSet<byte> InvisibleChefs = new();
    public static byte StoveTrappedPlayerId = byte.MaxValue;
    public static float StoveTrapTimer = 0f;

    public static byte SystemCrashTargetId = byte.MaxValue;
    public static float SystemCrashTimer = 0f;
    public static int TargetStartingTasksCompleted = 0;

    // ==========================================
    // 1. CHEF: Invisibility Toggle
    // ==========================================
    public static void ChefToggleInvisibility(PlayerControl chef)
    {
        bool newState = !InvisibleChefs.Contains(chef.PlayerId);
        RpcChefInvis(chef, newState);
    }

    [MethodRpc((uint)CustomRpc.ChefInvis)]
    public static void RpcChefInvis(PlayerControl chef, bool isInvisible)
    {
        if (isInvisible)
            InvisibleChefs.Add(chef.PlayerId);
        else
            InvisibleChefs.Remove(chef.PlayerId);

        SetPlayerVisibility(chef, !isInvisible);
    }

    public static void SetPlayerVisibility(PlayerControl player, bool visible)
    {
        if (player == null) return;
        // Keep Chef semi-transparent to themselves and fellow Impostors, completely hidden to others
        bool canSeeGhostly = PlayerControl.LocalPlayer.Data.Role.IsImpostor;
        float alpha = visible ? 1f : (canSeeGhostly ? 0.35f : 0f);

        if (player.cosmetics != null)
        {
            player.cosmetics.SetHatVisorVisible(visible);
            if (player.cosmetics.currentBodySprite?.BodySprite != null)
            {
                var c = player.cosmetics.currentBodySprite.BodySprite.color;
                player.cosmetics.currentBodySprite.BodySprite.color = new Color(c.r, c.g, c.b, alpha);
            }
        }
    }

    // ==========================================
    // 2. CHEF: Stove Trap & 50/50 Rescue
    // ==========================================
    public static void ChefUseStoveTrap(PlayerControl chef)
    {
        var aliveCrew = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => !p.Data.IsDead && !p.Data.Disconnected && !p.Data.Role.IsImpostor)
            .ToList();

        if (aliveCrew.Count == 0) return;

        var victim = aliveCrew[Random.Range(0, aliveCrew.Count)];
        RpcChefStoveTrap(chef, victim.PlayerId, 20f); // 20s to be rescued
    }

    [MethodRpc((uint)CustomRpc.ChefStoveTrap)]
    public static void RpcChefStoveTrap(PlayerControl chef, byte victimId, float duration)
    {
        StoveTrappedPlayerId = victimId;
        StoveTrapTimer = duration;
        Coroutines.Start(CoRunStoveTrap(victimId, duration));
    }

    private static IEnumerator CoRunStoveTrap(byte victimId, float duration)
    {
        PlayerControl victim = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == victimId);
        if (victim == null) yield break;

        if (victim.AmOwner) victim.moveable = false;

        float timer = duration;
        while (timer > 0f && StoveTrappedPlayerId == victimId)
        {
            timer -= Time.deltaTime;
            StoveTrapTimer = timer;
            // Orange heat tint while trapped
            if (victim.cosmetics?.currentBodySprite?.BodySprite != null)
                victim.cosmetics.currentBodySprite.BodySprite.color = new Color(1f, 0.45f, 0f, 1f);

            yield return null;
        }

        // Reset visuals & movement
        if (victim.cosmetics?.currentBodySprite?.BodySprite != null)
            victim.cosmetics.currentBodySprite.BodySprite.color = Color.white;

        if (victim.AmOwner) victim.moveable = true;

        // If time ran out without a successful rescue, victim dies
        if (StoveTrappedPlayerId == victimId && !victim.Data.IsDead)
        {
            StoveTrappedPlayerId = byte.MaxValue;
            if (victim.AmOwner) victim.RpcMurderPlayer(victim, true);
        }
    }

    // Called when another Crewmate interacts with the trapped player (50/50 chance)
    public static void AttemptStoveRescue(PlayerControl rescuer)
    {
        if (StoveTrappedPlayerId == byte.MaxValue || rescuer.PlayerId == StoveTrappedPlayerId) return;

        PlayerControl trapped = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == StoveTrappedPlayerId);
        if (trapped == null) return;

        bool success = Random.value >= 0.5f; // 50/50 coin flip
        StoveTrappedPlayerId = byte.MaxValue;

        if (!success && rescuer.AmOwner)
        {
            // Failed rescue: both rescuer and victim burn
            trapped.RpcMurderPlayer(trapped, true);
            rescuer.RpcMurderPlayer(rescuer, true);
        }
    }

    // ==========================================
    // 3. THE GLITCH: System Crash (199s CD -> 120s Task Timer)
    // ==========================================
    public static void GlitchTriggerSystemCrash(PlayerControl glitch)
    {
        var aliveCrew = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => !p.Data.IsDead && !p.Data.Disconnected && !p.Data.Role.IsImpostor)
            .ToList();

        if (aliveCrew.Count == 0) return;

        var victim = aliveCrew[Random.Range(0, aliveCrew.Count)];
        RpcGlitchCrash(glitch, victim.PlayerId);
    }

    [MethodRpc((uint)CustomRpc.GlitchCrash)]
    public static void RpcGlitchCrash(PlayerControl glitch, byte victimId)
    {
        PlayerControl victim = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == victimId);
        if (victim == null) return;

        SystemCrashTargetId = victimId;
        SystemCrashTimer = 120f;

        if (victim.AmOwner)
        {
            TargetStartingTasksCompleted = victim.Data.Tasks.ToArray().Count(t => t.Complete);
            Coroutines.Start(CoRunSystemCrash(victim));
        }
    }

    private static IEnumerator CoRunSystemCrash(PlayerControl victim)
    {
        float timer = 120f;
        while (timer > 0f && !victim.Data.IsDead)
        {
            timer -= Time.deltaTime;
            SystemCrashTimer = timer;

            // Check if player completed at least 1 task since System Crash started
            int currentDone = victim.Data.Tasks.ToArray().Count(t => t.Complete);
            if (currentDone > TargetStartingTasksCompleted)
            {
                SystemCrashTargetId = byte.MaxValue;
                yield break; // Survived!
            }
            yield return null;
        }

        // Ran out of 120s without finishing a task -> victim dies
        if (!victim.Data.IsDead && SystemCrashTargetId == victim.PlayerId)
        {
            SystemCrashTargetId = byte.MaxValue;
            victim.RpcMurderPlayer(victim, true);
        }
    }

    // ==========================================
    // 4. CUSTOM KILL VISUALS: Sizzle Kill & Glitch Kill
    // ==========================================
    public static IEnumerator CoSizzleKillVisual(PlayerControl victim)
    {
        if (victim?.cosmetics?.currentBodySprite?.BodySprite == null) yield break;
        var sprite = victim.cosmetics.currentBodySprite.BodySprite;

        // Flash bright orange/red rapidly before dropping
        for (int i = 0; i < 6; i++)
        {
            sprite.color = (i % 2 == 0) ? new Color(1f, 0.35f, 0f, 1f) : Color.red;
            yield return new WaitForSeconds(0.08f);
        }
        sprite.color = Color.white;
    }

    public static IEnumerator CoGlitchKillVisual(PlayerControl victim)
    {
        if (victim?.cosmetics?.currentBodySprite?.BodySprite == null) yield break;
        var sprite = victim.cosmetics.currentBodySprite.BodySprite;
        Vector3 basePos = victim.transform.position;
        Color[] glitchColors = { Color.green, Color.cyan, Color.black };

        // Jitter position and flicker green/cyan/black
        for (int i = 0; i < 8; i++)
        {
            sprite.color = glitchColors[i % glitchColors.Length];
            victim.transform.position = basePos + new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(-0.12f, 0.12f), 0f);
            yield return new WaitForSeconds(0.06f);
        }
        victim.transform.position = basePos;
        sprite.color = Color.white;
    }
}

// Intercepts kills by Chef or The Glitch to trigger Sizzle/Glitch visual animations
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.MurderPlayer))]
public static class CustomImpostorKillPatch
{
    public static void Prefix(PlayerControl __instance, PlayerControl target)
    {
        if (__instance == null || target == null) return;
        var killerRole = PolusRoleManager.GetRole(__instance.PlayerId);

        if (killerRole == CustomRoleType.Chef)
        {
            // Reveal Chef if invisible when striking, then play Sizzle effect
            if (ImpostorRoles.InvisibleChefs.Contains(__instance.PlayerId))
                ImpostorRoles.RpcChefInvis(__instance, false);

            Coroutines.Start(ImpostorRoles.CoSizzleKillVisual(target));
        }
        else if (killerRole == CustomRoleType.TheGlitch)
        {
            Coroutines.Start(ImpostorRoles.CoGlitchKillVisual(target));
        }
    }
}

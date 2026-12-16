using HarmonyLib;
using Reactor.Networking.Attributes;
using Reactor.Utilities;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MyMod;

public static class SingerAndFanRoles
{
    // 1. SINGER: 4 Weird-Spot Polus Quests & Unlocks
    public static int SingerQuestsCompleted = 0;
    public static bool IsCamouflaged = false;
    public static HashSet<byte> DancingPlayers = new();

    public static readonly Vector2[] SingerPolusSpots =
    {
        new Vector2(31.5f, -15.2f), // Lava Lake edge
        new Vector2(36.8f, -21.5f), // Specimen back corner
        new Vector2(16.6f, -1.2f),  // Dropship wing
        new Vector2(24.0f, -11.5f)  // Decontamination corner
    };

    public static void CompleteSingerQuest(PlayerControl singer)
    {
        if (SingerQuestsCompleted < 4) SingerQuestsCompleted++;
    }

    public static void SingerUseAbility(PlayerControl singer, byte abilityTier, byte targetId = byte.MaxValue)
    {
        if (SingerQuestsCompleted < abilityTier) return;
        RpcSingerAbility(singer, abilityTier, targetId);
    }

    [MethodRpc((uint)CustomRpc.SingerAbility)]
    public static void RpcSingerAbility(PlayerControl singer, byte abilityTier, byte targetId)
    {
        switch (abilityTier)
        {
            case 1:
                Coroutines.Start(CoCamouflageAll(15f));
                break;
            case 2:
                if (targetId != byte.MaxValue) PolusRoleManager.MeetingMutedPlayers.Add(targetId);
                break;
            case 3:
                if (targetId != byte.MaxValue && !FanProtectedPlayers.Contains(targetId))
                    Coroutines.Start(CoMusicStingDance(targetId, 75f));
                break;
            case 4:
                Coroutines.Start(CoMusicDeathFinale(singer));
                break;
        }
    }

    private static IEnumerator CoCamouflageAll(float duration)
    {
        IsCamouflaged = true;
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null && !p.Data.IsDead)
            {
                p.SetColor(6);
                p.cosmetics?.SetHatVisorVisible(false);
            }
        }
        yield return new WaitForSeconds(duration);
        IsCamouflaged = false;
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null)
            {
                p.SetColor(p.Data.DefaultOutfit.ColorId);
                p.cosmetics?.SetHatVisorVisible(true);
            }
        }
    }

    private static IEnumerator CoMusicStingDance(byte targetId, float duration)
    {
        DancingPlayers.Add(targetId);
        PlayerControl target = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == targetId);
        float timer = duration;

        while (timer > 0f && DancingPlayers.Contains(targetId) && target != null && !target.Data.IsDead)
        {
            timer -= Time.deltaTime;
            target.transform.localScale = new Vector3(Mathf.Sin(Time.time * 12f) > 0 ? 0.7f : -0.7f, 0.7f, 1f);
            yield return null;
        }

        DancingPlayers.Remove(targetId);
        if (target != null) target.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
    }

    private static IEnumerator CoMusicDeathFinale(PlayerControl singer)
    {
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null && p.PlayerId != singer.PlayerId && !p.Data.IsDead)
                DancingPlayers.Add(p.PlayerId);
        }

        float timer = 5f;
        while (timer > 0f)
        {
            timer -= Time.deltaTime;
            foreach (var p in PlayerControl.AllPlayerControls)
            {
                if (p != null && DancingPlayers.Contains(p.PlayerId))
                    p.transform.localScale = new Vector3(Mathf.Sin(Time.time * 15f) > 0 ? 0.7f : -0.7f, 0.7f, 1f);
            }
            yield return null;
        }

        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null && p.PlayerId != singer.PlayerId && !p.Data.IsDead && singer.AmOwner)
                singer.RpcMurderPlayer(p, true);
        }
        DancingPlayers.Clear();
    }

    // 2. FAN (Singer Counter): Earplugs + 4 Artist Quests + Autograph
    public static HashSet<byte> FanProtectedPlayers = new();
    public static float EarplugsCooldown = 45f;
    public static bool HasAutograph = false;
    public static int ArtistQuestsDone = 0;

    public static readonly string[] ArtistQuestNames =
    {
        "Listen to Alex Warren",
        "Listen to Ed Sheeran",
        "Listen to Shawn Mendes",
        "Listen to Benson Boone"
    };

    public static void FanUseEarplugs(PlayerControl fan, PlayerControl target)
    {
        if (target != null) RpcFanProtect(fan, target.PlayerId);
    }

    [MethodRpc((uint)CustomRpc.FanProtect)]
    public static void RpcFanProtect(PlayerControl fan, byte targetId)
    {
        DancingPlayers.Remove(targetId);
        FanProtectedPlayers.Add(targetId);
    }

    public static void FanGetAutograph(PlayerControl fan, PlayerControl singer)
    {
        if (PolusRoleManager.GetRole(singer.PlayerId) == CustomRoleType.Singer)
        {
            HasAutograph = true;
            CheckFanWin(fan);
        }
    }

    public static void CheckFanWin(PlayerControl fan)
    {
        if (ArtistQuestsDone >= 4 && HasAutograph && fan.AmOwner)
            GameManager.Instance?.RpcEndGame(GameOverReason.HumansByTask, false);
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Close))]
public static class ClearSingerMeetingMutePatch
{
    public static void Postfix() => PolusRoleManager.MeetingMutedPlayers.Clear();
}
public static class DoryAndJesterRoles
{
    // 3. DORY: Color-Scramble All Impostors + Whirlpool Kill -> Snowman Cutscene
    public static HashSet<byte> DoryScrambledImpostors = new();

    public static void DoryScrambleImpostor(PlayerControl dory, PlayerControl target)
    {
        if (target == null || !target.Data.Role.IsImpostor) return;
        RpcDoryScramble(dory, target.PlayerId, (byte)Random.Range(0, 18));
    }

    [MethodRpc((uint)CustomRpc.DoryScramble)]
    public static void RpcDoryScramble(PlayerControl dory, byte impostorId, byte newColorId)
    {
        DoryScrambledImpostors.Add(impostorId);
        PlayerControl imp = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p.PlayerId == impostorId);
        if (imp != null) imp.SetColor(newColorId);
    }

    public static void DoryWhirlpoolKill(PlayerControl dory, PlayerControl target)
    {
        if (target == null || !target.Data.Role.IsImpostor) return;

        var allImpostors = PlayerControl.AllPlayerControls.ToArray().Where(p => p.Data.Role.IsImpostor).ToList();
        bool allScrambled = allImpostors.All(imp => DoryScrambledImpostors.Contains(imp.PlayerId));

        dory.RpcMurderPlayer(target, true);

        if (allScrambled) RpcDoryWinCutscene(dory);
    }

    [MethodRpc((uint)CustomRpc.DoryWinCutscene)]
    public static void RpcDoryWinCutscene(PlayerControl dory)
    {
        Coroutines.Start(CoDorySnowmanCutscene(dory));
    }

    private static IEnumerator CoDorySnowmanCutscene(PlayerControl dory)
    {
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p == null) continue;
            p.moveable = false;
            if (p.PlayerId != dory.PlayerId)
            {
                p.SetColor(7);
                p.transform.localScale = new Vector3(0.85f, 1.15f, 1f);
            }
        }

        foreach (var victim in PlayerControl.AllPlayerControls)
        {
            if (victim == null || victim.PlayerId == dory.PlayerId || victim.Data.IsDead) continue;

            Vector3 start = dory.transform.position;
            Vector3 end = victim.transform.position;
            float t = 0f;
            while (t < 0.35f)
            {
                t += Time.deltaTime;
                dory.transform.position = Vector3.Lerp(start, end, t / 0.35f);
                yield return null;
            }
            victim.gameObject.SetActive(false);
        }

        var bannerObj = new GameObject("DoryWinBanner");
        bannerObj.transform.position = Camera.main.transform.position + new Vector3(0f, 0f, 5f);
        var text = bannerObj.AddComponent<TextMesh>();
        text.text = "DORY WINS";
        text.color = new Color(0.1f, 0.55f, 1f, 1f);
        text.fontSize = 72;
        text.characterSize = 0.25f;
        text.anchor = TextAnchor.MiddleCenter;

        yield return new WaitForSeconds(3.5f);

        if (dory.AmOwner) GameManager.Instance?.RpcEndGame(GameOverReason.ImpostorByKill, false);
    }

    // 4. JESTER: Impostor Helper -> Betrayal Win
    public static bool JesterBetrayalReady = false;

    public static void OnPlayerExiled(NetworkedPlayerInfo exiled)
    {
        if (exiled == null) return;
        if (PolusRoleManager.GetRole(exiled.PlayerId) == CustomRoleType.Jester)
            GameManager.Instance?.RpcEndGame(GameOverReason.ImpostorByVote, false);
    }
}

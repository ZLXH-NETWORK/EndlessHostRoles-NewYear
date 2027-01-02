using System.Collections.Generic;
using AmongUs.GameOptions;
using EHR.Modules;
using UnityEngine;
using static EHR.Translator;

namespace EHR.Roles;

public sealed class Caishen : RoleBase
{
    private const float SpeedBoostDuration = 10f;
    private static readonly CustomRoles[] GiftAddons = [CustomRoles.Flash, CustomRoles.Torch, CustomRoles.Energetic];
    private static readonly Dictionary<byte, float> SpeedBoosts = [];
    private static bool On;
    private static OptionItem GiftUses;

    public override bool IsEnable => On;

    public override void SetupCustomOption()
    {
        StartSetup(86_528_040).AutoSetupOption(ref GiftUses, 2, new IntegerValueRule(1, 15, 1), OptionFormat.Times);
    }

    public override void Init()
    {
        On = false;
        SpeedBoosts.Clear();
    }

    public override void Add(byte playerId)
    {
        On = true;
        playerId.SetAbilityUseLimit(GiftUses.GetInt());
    }

    public override bool CanUseKillButton(PlayerControl pc) => pc.IsAlive() && pc.GetAbilityUseLimit() >= 1f;
    public override bool CanUseImpostorVentButton(PlayerControl pc) => false;
    public override void ApplyGameOptions(IGameOptions opt, byte playerId) => opt.SetVision(false);
    public override void SetButtonTexts(HudManager hud, byte id) => hud.KillButton.OverrideText(GetString("Caishen.Button"));

    public override bool OnCheckMurder(PlayerControl giver, PlayerControl target)
    {
        if (!CanUseKillButton(giver) || !target.IsAlive()) return false;
        giver.RpcRemoveAbilityUse();
        giver.SetKillCooldown();

        List<CustomRoles> eligibleAddons = [];
        foreach (CustomRoles addon in GiftAddons)
            if (!target.Is(addon) && CustomRolesHelper.CheckAddonConflict(addon, target)) eligibleAddons.Add(addon);

        bool canGainUse = !float.IsNaN(target.GetAbilityUseLimit());
        int gift = IRandom.Instance.Next(eligibleAddons.Count + (canGainUse ? 2 : 1));
        string reward;
        if (gift < eligibleAddons.Count)
        {
            CustomRoles addon = eligibleAddons[gift];
            target.RpcSetCustomRole(addon);
            target.MarkDirtySettings();
            reward = addon.ToColoredString();
        }
        else if (canGainUse && gift == eligibleAddons.Count)
        {
            target.RpcIncreaseAbilityUseLimitBy(1f);
            reward = GetString("Caishen.ExtraUse");
        }
        else
        {
            GiveSpeedBoost(target);
            reward = GetString("Caishen.SpeedBoost");
        }

        target.Notify(string.Format(GetString("Caishen.Received"), reward));
        giver.Notify(string.Format(GetString("Caishen.Sent"), target.GetRealName()));
        return false;
    }

    private static void GiveSpeedBoost(PlayerControl target)
    {
        byte id = target.PlayerId;
        float until = Time.time + SpeedBoostDuration;
        SpeedBoosts[id] = until;
        target.MarkDirtySettings();
        LateTask.New(() =>
        {
            if (!SpeedBoosts.TryGetValue(id, out float activeUntil) || activeUntil != until) return;
            SpeedBoosts.Remove(id);
            if (target) target.MarkDirtySettings();
        }, SpeedBoostDuration, log: false);
    }

    public static void ApplyGiftSpeed(IGameOptions options, byte playerId)
    {
        if (!SpeedBoosts.TryGetValue(playerId, out float until) || Time.time >= until) return;
        float speed = options.GetFloat(FloatOptionNames.PlayerSpeedMod);
        if (speed > Main.MinSpeed) options.SetFloat(FloatOptionNames.PlayerSpeedMod, Mathf.Min(3f, speed * 1.25f));
    }
}

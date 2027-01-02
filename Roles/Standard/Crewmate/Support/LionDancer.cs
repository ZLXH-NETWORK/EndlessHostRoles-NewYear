using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;
using static EHR.Translator;

namespace EHR.Roles;

public sealed class LionDancer : RoleBase
{
    private static readonly Dictionary<byte, (byte Target, float Until)> Guards = [];
    private static bool On;
    private static OptionItem GuardCooldown;
    private static OptionItem GuardUses;
    private static OptionItem GuardDuration;
    private static OptionItem CanSlayNian;

    public override bool IsEnable => On;

    public override void SetupCustomOption()
    {
        StartSetup(86_528_000)
            .AutoSetupOption(ref GuardCooldown, 20f, new FloatValueRule(1f, 90f, 1f), OptionFormat.Seconds)
            .AutoSetupOption(ref GuardUses, 2, new IntegerValueRule(1, 15, 1), OptionFormat.Times)
            .AutoSetupOption(ref GuardDuration, 10f, new FloatValueRule(1f, 60f, 1f), OptionFormat.Seconds)
            .AutoSetupOption(ref CanSlayNian, false);
    }

    public override void Init()
    {
        On = false;
        Guards.Clear();
    }

    public override void Add(byte playerId)
    {
        On = true;
        playerId.SetAbilityUseLimit(GuardUses.GetInt());
    }

    public override void Remove(byte playerId) => Guards.Remove(playerId);
    public override bool CanUseKillButton(PlayerControl pc) => pc.IsAlive() && pc.GetAbilityUseLimit() >= 1f;
    public override bool CanUseImpostorVentButton(PlayerControl pc) => false;
    public override void SetKillCooldown(byte id) => Main.AllPlayerKillCooldown[id] = GuardCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt, byte playerId) => opt.SetVision(false);
    public override void SetButtonTexts(HudManager hud, byte id) => hud.KillButton.OverrideText(GetString("LionDancer.Button"));

    public override bool OnCheckMurder(PlayerControl dancer, PlayerControl target)
    {
        if (!CanUseKillButton(dancer) || !target.IsAlive()) return false;
        dancer.RpcRemoveAbilityUse();
        if (target.Is(CustomRoles.NewYearNian) && CanSlayNian.GetBool())
        {
            target.Suicide(PlayerState.DeathReason.Kill, realKiller: dancer);
            dancer.SetKillCooldown();
        }
        else if (!target.Is(Team.Crewmate))
        {
            dancer.Suicide();
            if (dancer.IsAlive()) return false;
            PlayerControl[] candidates = Main.EnumerateAlivePlayerControls()
                .Where(player => player.PlayerId != dancer.PlayerId && !player.Is(CustomRoles.FirecrackerBearer)
                    && FirecrackerBearer.CanReceive(player)).ToArray();
            if (candidates.Length == 0) return false;

            PlayerControl recipient = candidates.RandomElement();
            recipient.RpcSetCustomRole(CustomRoles.FirecrackerBearer);
            recipient.Notify(GetString("FirecrackerBearer.DancerDied"));
            Utils.NotifyRoles(SpecifySeer: recipient, SpecifyTarget: recipient);
        }
        else
        {
            Guards[dancer.PlayerId] = (target.PlayerId, Time.time + GuardDuration.GetFloat());
            dancer.SetKillCooldown();
            dancer.Notify(string.Format(GetString("LionDancer.Guarding"), target.GetRealName()));
            target.Notify(GetString("LionDancer.Protected"));
        }
        return false;
    }

    public static bool IsProtected(PlayerControl target)
    {
        if (!On) return false;
        foreach ((byte dancer, var guard) in Guards)
        {
            if (guard.Target != target.PlayerId || guard.Until <= Time.time) continue;
            PlayerControl owner = Utils.GetPlayerById(dancer);
            if (owner && owner.IsAlive() && owner.Data && !owner.Data.Disconnected) return true;
        }
        return false;
    }
}

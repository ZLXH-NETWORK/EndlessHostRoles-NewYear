using System.Collections.Generic;
using AmongUs.GameOptions;
using EHR.Modules;
using UnityEngine;
using static EHR.Translator;

namespace EHR.Roles;

public sealed class NewYearNian : RoleBase
{
    private const float BlockDuration = 10f;
    private static readonly Dictionary<byte, float> BlockedUntil = [];
    private static bool On;
    private static OptionItem RoarCooldown;
    private static OptionItem RoarUses;
    private static OptionItem RoarRadius;
    private float NextRoar;

    public override bool IsEnable => On;

    public override void SetupCustomOption()
    {
        StartSetup(86_528_020)
            .AutoSetupOption(ref RoarCooldown, 25f, new FloatValueRule(1f, 90f, 1f), OptionFormat.Seconds)
            .AutoSetupOption(ref RoarUses, 2, new IntegerValueRule(1, 15, 1), OptionFormat.Times)
            .AutoSetupOption(ref RoarRadius, 4f, new FloatValueRule(0.5f, 15f, 0.5f));
    }

    public override void Init()
    {
        On = false;
        BlockedUntil.Clear();
    }

    public override void Add(byte playerId)
    {
        On = true;
        NextRoar = 0f;
        playerId.SetAbilityUseLimit(RoarUses.GetInt());
    }

    public override void ApplyGameOptions(IGameOptions opt, byte playerId)
    {
        AURoleOptions.ShapeshifterCooldown = RoarCooldown.GetFloat();
        AURoleOptions.ShapeshifterDuration = 1f;
    }

    public override void SetButtonTexts(HudManager hud, byte id) => hud.AbilityButton.OverrideText(GetString("NewYearNian.Button"));

    public static bool IsRoarBlocked(PlayerControl pc) =>
        On && Options.CurrentGameMode == CustomGameMode.Standard && BlockedUntil.TryGetValue(pc.PlayerId, out float until) && Time.time < until;

    public override bool OnShapeshift(PlayerControl player, PlayerControl target, bool shapeshifting)
    {
        if (!shapeshifting || !GameStates.IsInTask || !(player.GetAbilityUseLimit() >= 1f) || Time.time < NextRoar) return false;
        if (!Utils.IsActive(SystemTypes.Electrical))
        {
            player.Notify(GetString("NewYearNian.NeedsLightsOut"));
            return false;
        }

        NextRoar = Time.time + RoarCooldown.GetFloat();
        player.RpcRemoveAbilityUse(notify: false);
        LateTask.New(player.RpcResetAbilityCooldown, 0.01f, log: false);
        Vector3 origin = player.Pos3();
        float radius = RoarRadius.GetFloat();
        foreach (PlayerControl nearby in Main.EnumerateAlivePlayerControls())
        {
            if (!FastVector2.DistanceWithinRange(origin, nearby.Pos(), radius)) continue;
            Team team = nearby.GetTeam();
            nearby.Notify(GetString(team == Team.Crewmate ? "NewYearNian.CrewBlessing" : "NewYearNian.Blessing"));
            LocateArrow.AddNewYearSignal(nearby, origin);
            switch (team)
            {
                case Team.Impostor when nearby.CanUseKillButton():
                    nearby.SetKillCooldown(0f);
                    break;
                case Team.Crewmate:
                    nearby.BlockRole(BlockDuration);
                    BlockedUntil[nearby.PlayerId] = Time.time + BlockDuration;
                    break;
            }
        }
        return false;
    }
}

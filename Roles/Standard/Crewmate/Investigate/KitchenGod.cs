using static EHR.Translator;

namespace EHR.Roles;

public sealed class KitchenGod : RoleBase
{
    private static bool On;
    private static OptionItem RevealUses;
    private static OptionItem RevealRole;
    private bool HasPublished;

    public override bool IsEnable => On;

    public override void SetupCustomOption()
    {
        StartSetup(86_528_080)
            .AutoSetupOption(ref RevealUses, 2, new IntegerValueRule(1, 15, 1), OptionFormat.Times)
            .AutoSetupOption(ref RevealRole, false);
    }

    public override void Init() => On = false;

    public override void Add(byte playerId)
    {
        On = true;
        HasPublished = false;
        playerId.SetAbilityUseLimit(RevealUses.GetInt());
    }

    public override void OnReportDeadBody() => HasPublished = false;

    public override bool OnVote(PlayerControl voter, PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || HasPublished || !voter.IsAlive() || voter.IsRoleBlocked()
            || !target || !target.IsAlive() || !(voter.GetAbilityUseLimit() >= 1f)) return false;

        HasPublished = true;
        voter.RpcRemoveAbilityUse();
        string team = GetString($"ShortTeamName.{target.GetTeam()}");
        string announcement = string.Format(GetString("KitchenGod.Report"), target.GetRealName(), team,
            Main.PlayerStates[target.PlayerId].GetKillCount());
        if (RevealRole.GetBool())
            announcement += "\n" + string.Format(GetString("KitchenGod.ReportRole"), target.GetCustomRole().ToColoredString());
        Utils.SendMessage(announcement, title: GetString("KitchenGod"));
        return false;
    }
}

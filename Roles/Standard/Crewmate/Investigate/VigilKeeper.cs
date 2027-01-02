using System.Collections.Generic;
using System.Linq;
using static EHR.Translator;

namespace EHR.Roles;

public sealed class VigilKeeper : RoleBase
{
    private static bool On;
    private readonly HashSet<byte> KnownPlayers = [];
    private byte OwnerId;
    private bool AwaitingRoundResult;

    public override bool IsEnable => On;
    public override void SetupCustomOption() => StartSetup(86_528_060);
    public override void Init() => On = false;

    public override void Add(byte playerId)
    {
        On = true;
        OwnerId = playerId;
        KnownPlayers.Clear();
        AwaitingRoundResult = false;
    }

    public override void OnReportDeadBody()
    {
        PlayerControl owner = Utils.GetPlayerById(OwnerId);
        AwaitingRoundResult = owner && owner.IsAlive();
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !AwaitingRoundResult) return;
        AwaitingRoundResult = false;
        PlayerControl owner = Utils.GetPlayerById(OwnerId);
        if (!owner || !owner.IsAlive() || !owner.Data || owner.Data.Disconnected) return;

        PlayerControl[] candidates = Main.EnumerateAlivePlayerControls()
            .Where(player => player.PlayerId != OwnerId && !KnownPlayers.Contains(player.PlayerId)
                && !player.Is(Team.Impostor) && !player.IsNeutralKiller()).ToArray();
        if (candidates.Length == 0) return;

        PlayerControl found = candidates.RandomElement();
        KnownPlayers.Add(found.PlayerId);
        Utils.SendMessage(string.Format(GetString("VigilKeeper.Clue"), found.GetRealName()), OwnerId, GetString("VigilKeeper"));
    }

    public override void OnRevived(PlayerControl pc) { }
}

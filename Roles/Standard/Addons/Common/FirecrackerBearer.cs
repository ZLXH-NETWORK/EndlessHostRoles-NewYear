using System.Linq;
using UnityEngine;
using static EHR.Translator;

namespace EHR.Roles;

internal sealed class FirecrackerBearer : IAddon
{
    public AddonTypes Type => AddonTypes.Harmful;

    public void SetupCustomOption()
    {
        Options.SetupAdtRoleOptions(86_528_100, CustomRoles.FirecrackerBearer, canSetNum: true, teamSpawnOptions: true);
        Options.AddonCanBeSettings[CustomRoles.FirecrackerBearer].Coven.SetHidden(true);
    }

    public static bool CanReceive(PlayerControl player)
    {
        if (!player.Data || player.Data.Disconnected || player.Is(CustomRoles.GM)) return false;
        var allowed = Options.AddonCanBeSettings[CustomRoles.FirecrackerBearer];
        return player.GetTeam() switch
        {
            Team.Impostor => allowed.Imp.GetBool(),
            Team.Neutral => allowed.Neutral.GetBool(),
            Team.Crewmate => allowed.Crew.GetBool(),
            _ => false
        };
    }

    public static void OnEnterVent(PlayerControl player, Vent vent)
    {
        if (Options.CurrentGameMode != CustomGameMode.Standard || !player.IsAlive()) return;
        Vector3 position = vent.transform.position;
        PlainShipRoom room = ShipStatus.Instance
            ? ShipStatus.Instance.AllRooms.FirstOrDefault(room => room && room.roomArea && room.roomArea.OverlapPoint(position))
            : null;
        string location = room ? GetString(room.RoomId) : $"({position.x:0.0}, {position.y:0.0})";
        Utils.SendMessage(string.Format(GetString("FirecrackerBearer.Vented"), player.GetRealName(), location), title: GetString("FirecrackerBearer"));
        foreach (PlayerControl seer in Main.EnumerateAlivePlayerControls())
            LocateArrow.AddNewYearSignal(seer, position);
    }
}

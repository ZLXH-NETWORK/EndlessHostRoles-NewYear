using Hazel;

namespace EHR.Modules;

internal readonly record struct NewYearDragonOutfit(byte Color, string Hat, string Visor)
{
    public static readonly NewYearDragonOutfit Dragon = new(0, "hat_lny_dragon", "visor_lny_dragon");

    public static NewYearDragonOutfit Capture(PlayerControl player)
    {
        var outfit = player.Data.DefaultOutfit;
        return new((byte)outfit.ColorId, outfit.HatId, outfit.VisorId);
    }

    public void Apply(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !player || !player.Data || player.Data.Disconnected) return;
        var outfit = player.Data.DefaultOutfit;
        if (outfit.ColorId != Color) player.RpcSetColor(Color);
        if (outfit.HatId == Hat && outfit.VisorId == Visor) return;

        var sender = CustomRpcSender.Create("New Year dragon outfit", SendOption.Reliable, log: false);
        if (outfit.HatId != Hat)
        {
            player.SetHat(Hat, Color);
            outfit.HatId = Hat;
            outfit.HatSequenceId += 10;
            sender.AutoStartRpc(player.NetId, RpcCalls.SetHatStr)
                .Write(Hat).Write(player.GetNextRpcSequenceId(RpcCalls.SetHatStr)).EndRpc();
        }
        if (outfit.VisorId != Visor)
        {
            player.SetVisor(Visor, Color);
            outfit.VisorId = Visor;
            outfit.VisorSequenceId += 10;
            sender.AutoStartRpc(player.NetId, RpcCalls.SetVisorStr)
                .Write(Visor).Write(player.GetNextRpcSequenceId(RpcCalls.SetVisorStr)).EndRpc();
        }
        sender.SendMessage();
        player.Data.SendGameData();
    }
}

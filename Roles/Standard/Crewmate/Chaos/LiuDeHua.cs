using System.Collections.Generic;
using EHR.Modules;
using Hazel;
using UnityEngine;

namespace EHR.Roles;

public class LiuDeHua : RoleBase
{
    public static bool On;
    public const string NamePrefix = "<color=#ff3030>刘德华</color> ";
    private static string Greeting => $"<color=#ff3030>{Translator.GetString("LiuDeHua.Greeting")}</color>";

    public static string ShowNameNotification(string playerName, string notification) =>
        notification.Contains(Greeting) ? $"{playerName}\n{notification}" : notification;

    private const float ContactRadius = 1.2f;
    private static readonly Dictionary<byte, float> NextGiftAt = [];
    private readonly HashSet<byte> Touching = [];
    private int UpdateCount;
    private Vector2 LastPosition;
    private NewYearDragonOutfit? OriginalOutfit;

    public override bool IsEnable => On;

    public override void SetupCustomOption()
    {
        Options.SetupRoleOptions(5660, TabGroup.CrewmateRoles, CustomRoles.LiuDeHua);
    }

    public override void Init()
    {
        On = false;
        NextGiftAt.Clear();
    }

    public override void Add(byte playerId)
    {
        On = true;
        UpdateCount = 0;
        Touching.Clear();
        OriginalOutfit = null;
        PlayerControl player = Utils.GetPlayerById(playerId);
        LastPosition = player ? player.Pos() : Vector2.zero;
    }

    public override void Remove(byte playerId)
    {
        PlayerControl player = Utils.GetPlayerById(playerId);
        if (player && OriginalOutfit is { } outfit) outfit.Apply(player);
        OriginalOutfit = null;
    }

    public override bool KnowRole(PlayerControl seer, PlayerControl target) =>
        target.Is(CustomRoles.LiuDeHua) || base.KnowRole(seer, target);

    public override void OnFixedUpdate(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || !Main.IntroDestroyed || !pc.IsAlive() || !GameStates.IsInTask || ExileController.Instance) return;
        if (OriginalOutfit == null)
        {
            OriginalOutfit = NewYearDragonOutfit.Capture(pc);
            NewYearDragonOutfit.Dragon.Apply(pc);
            Utils.NotifyRoles(SpecifyTarget: pc, ForceLoop: true);
            LastPosition = pc.Pos();
        }

        if (++UpdateCount < 6) return;
        UpdateCount = 0;

        Vector2 position = pc.Pos();
        bool moved = (position - LastPosition).sqrMagnitude >= 0.01f;
        LastPosition = position;
        Touching.RemoveWhere(id =>
        {
            PlayerControl target = Utils.GetPlayerById(id);
            return !target || !target.IsAlive() || !FastVector2.DistanceWithinRange(position, target.Pos(), ContactRadius);
        });
        if (!moved || pc.inVent || pc.onLadder || pc.inMovingPlat) return;

        float now = Time.time;
        foreach (PlayerControl target in Main.CachedAlivePlayerControls())
        {
            if (!target || target.PlayerId == pc.PlayerId || target.Data.Disconnected || target.inVent || target.onLadder || target.inMovingPlat
                || !FastVector2.DistanceWithinRange(position, target.Pos(), ContactRadius)
                || PhysicsHelpers.AnythingBetween(position, target.Pos(), Constants.ShipOnlyMask, false)
                || !Touching.Add(target.PlayerId) || NextGiftAt.GetValueOrDefault(target.PlayerId) > now) continue;

            NextGiftAt[target.PlayerId] = now + 3f;
            CustomNetObject.CreateRedEnvelope(target.Pos());
            target.Notify(Greeting, 3f);
            FlashRecipient(target);
        }
    }

    private static void FlashRecipient(PlayerControl target)
    {
        if (target.AmOwner) Utils.FlashColor(new(1f, 0f, 0f, 0.3f), 0.45f);
        else if (target.IsModdedClient())
        {
            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId,
                (byte)CustomRPC.KillFlash, SendOption.Reliable, target.OwnerId);
            AmongUsClient.Instance.FinishRpcImmediately(writer);
        }
        else
        {
            SystemTypes system = Main.CurrentMap switch
            {
                MapNames.Polus => SystemTypes.Laboratory,
                MapNames.Airship => SystemTypes.HeliSabotage,
                _ => SystemTypes.Reactor
            };
            // Never clear a real reactor emergency to make a cosmetic flash.
            if (!Utils.IsActive(system)) target.ReactorFlash(flashDuration: 0.4f, canBlind: false);
        }
    }
}

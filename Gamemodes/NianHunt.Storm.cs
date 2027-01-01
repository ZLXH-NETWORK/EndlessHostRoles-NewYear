using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using EHR.Modules;
using UnityEngine;

namespace EHR.Gamemodes;

public static partial class NianHunt
{
    private const float StormVisionRadius = 2f;
    private const float StormVisionLinger = 1f;
    private const float ReducedVisionMultiplier = 0.35f;
    private const string FlashbangSprite = "<size=130%><color=#fff5a8>✹</color></size>";

    private static OptionItem StormKillsOption;
    private static OptionItem StormDelayOption;
    private static OptionItem TornadoDamageOption;
    private static OptionItem TornadoSpeedOption;
    private static OptionItem TornadoSlowDurationOption;
    private static OptionItem GatlingShotsOption;
    private static readonly HashSet<byte> StormUsed = [];
    private static readonly HashSet<byte> HeldGatlings = [];
    private static readonly List<StormHazard> StormHazards = [];
    private static readonly Dictionary<byte, Burst> ActiveBursts = [];
    private static readonly Dictionary<byte, (float Until, float NormalSpeed)> StormSlows = [];
    private static readonly Dictionary<byte, float> ReducedVisionUntil = [];

    private static void SetupStormOptions(TabGroup tab, Color color)
    {
        const CustomGameMode mode = CustomGameMode.NianHunt;
        StormKillsOption = new IntegerOptionItem(86_527_032, "NianHunt.StormKills", new(0, 25, 1), 2, tab)
            .SetHeader(true).SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Times);
        StormDelayOption = new FloatOptionItem(86_527_033, "NianHunt.StormDelay", new(0.5f, 10f, 0.5f), 3f, tab)
            .SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        TornadoDamageOption = new IntegerOptionItem(86_527_034, "NianHunt.TornadoDamage", new(1, 100, 1), 10, tab)
            .SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        TornadoSpeedOption = new FloatOptionItem(86_527_035, "NianHunt.TornadoSpeed", new(0.25f, 2f, 0.05f), 1.25f, tab)
            .SetGameMode(mode).SetValueFormat(OptionFormat.Multiplier);
        TornadoSlowDurationOption = new FloatOptionItem(86_527_036, "NianHunt.TornadoSlowDuration", new(0.5f, 15f, 0.5f), 3f, tab)
            .SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        GatlingShotsOption = new IntegerOptionItem(86_527_037, "NianHunt.GatlingShots", new(2, 8, 1), 3, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Times);
    }

    public static void OnDisconnect(byte id)
    {
        ClearReducedVision(id);
        if (!NianIds.Contains(id)) return;
        DisconnectedNians.Add(id);
        TargetArrow.RemoveAllTarget(id);
        foreach (byte hunter in PlayerRoster) TargetArrow.Remove(hunter, id);
        GameEndChecker.SetDirtyCheckEnd();
    }

    private static bool IsDisconnectedNian(byte id)
    {
        PlayerControl player = Utils.GetPlayerById(id);
        return DisconnectedNians.Contains(id) || !player || !player.Data || player.Data.Disconnected;
    }

    private static bool IsActiveNian(byte id) =>
        !IsDisconnectedNian(id) && Utils.GetPlayerById(id).IsAlive();

    private static bool CanSummonStorm(byte id) => !StormUsed.Contains(id)
        && HunterKillsByNian.GetValueOrDefault(id) >= StormKillsOption.GetInt();

    private static string GetStormReadyText(byte id)
    {
        if (!CanSummonStorm(id) || (!AmongUsClient.Instance.AmHost && (SyncedItemStatuses.GetValueOrDefault(id) & SpecialItemStatus) != 0))
            return string.Empty;
        return $"\n<size=70%><color=#78dfff>{Translator.GetString("NianHunt.StormReady")}</color></size>";
    }

    private static bool TrySummonStorm(PlayerControl nian)
    {
        if (!ShipStatus.Instance || nian.inVent || nian.onLadder || nian.inMovingPlat) return false;
        Vector2 origin = nian.Pos();
        PlainShipRoom room = ShipStatus.Instance.AllRooms.FirstOrDefault(r => r && r.roomArea
            && r.RoomId is not (SystemTypes.Hallway or SystemTypes.Outside) && r.roomArea.OverlapPoint(origin));
        if (!room)
        {
            nian.Notify(Translator.GetString("NianHunt.StormNeedsRoom"));
            return false;
        }
        Vector2 direction = MoveDirections.GetValueOrDefault(nian.PlayerId, Vector2.right);
        direction = direction.sqrMagnitude > 0.01f ? direction.normalized : Vector2.right;
        float starts = Time.time + StormDelayOption.GetFloat();
        Vector2 left = origin + new Vector2(-direction.y, direction.x) * 0.7f;
        Vector2 right = origin - new Vector2(-direction.y, direction.x) * 0.7f;
        StormHazards.Add(new StormHazard(nian.PlayerId, room.roomArea, room.roomArea.OverlapPoint(left) ? left : origin, direction, starts, true));
        StormHazards.Add(new StormHazard(nian.PlayerId, room.roomArea, room.roomArea.OverlapPoint(right) ? right : origin, direction, starts, false));
        StormUsed.Add(nian.PlayerId);
        SyncState();
        UpdateNianNameplate(nian.PlayerId);
        return true;
    }

    private static void UpdateStorms()
    {
        float now = Time.time;
        foreach ((byte id, var slow) in StormSlows.ToArray())
            if (now >= slow.Until || !IsItemParticipant(Utils.GetPlayerById(id))) RemoveStormSlow(id);

        for (int i = StormHazards.Count - 1; i >= 0; i--)
        {
            StormHazard hazard = StormHazards[i];
            PlayerControl nian = Utils.GetPlayerById(hazard.Owner);
            if (!hazard.Area || !IsActiveNian(hazard.Owner) || now >= hazard.Ends)
            {
                hazard.Retire();
                StormHazards.RemoveAt(i);
                continue;
            }
            if (!hazard.Ready || now < hazard.Starts) continue;
            hazard.Advance();
            foreach (PlayerControl hunter in Main.CachedAlivePlayerControls())
            {
                if (!IsItemParticipant(hunter) || !PlayerRoster.Contains(hunter.PlayerId) || hunter.inVent || hunter.onLadder || hunter.inMovingPlat
                    || HunterRespawnProtectedUntil.GetValueOrDefault(hunter.PlayerId) > now) continue;
                Vector2 position = hunter.Pos();
                if (!hazard.Area.OverlapPoint(position)) continue;
                if (FastVector2.DistanceWithinRange(hazard.Position, position, StormVisionRadius))
                    ReduceVision(hunter, now + StormVisionLinger);

                if (!FastVector2.DistanceWithinRange(hazard.Position, position, hazard.Tornado ? 0.8f : 1.2f)
                    || !hazard.Hit.Add(hunter.PlayerId)) continue;
                if (hazard.Tornado)
                {
                    if (DamageHunter(nian, hunter, TornadoDamageOption.GetInt()) && HunterHealth.GetValueOrDefault(hunter.PlayerId) > 0)
                        SlowHunter(hunter, now);
                }
                else TryPushHunter(hunter, hazard.Area, hazard.Direction);
            }
        }

        if (ReducedVisionUntil.Count > 0)
            foreach ((byte id, float until) in ReducedVisionUntil.ToArray())
                if (now >= until || !IsItemParticipant(Utils.GetPlayerById(id))) ClearReducedVision(id);
    }

    private static void ReduceVision(PlayerControl player, float until)
    {
        byte id = player.PlayerId;
        bool alreadyReduced = ReducedVisionUntil.TryGetValue(id, out float previous);
        ReducedVisionUntil[id] = Mathf.Max(previous, until);
        if (!alreadyReduced) player.MarkDirtySettings();
    }

    private static void ClearReducedVision(byte id)
    {
        if (!ReducedVisionUntil.Remove(id)) return;
        PlayerControl player = Utils.GetPlayerById(id);
        if (player && player.Data && !player.Data.Disconnected) player.MarkDirtySettings();
    }

    public static void ApplyVisionOptions(IGameOptions options, byte id)
    {
        if (CurrentStage != Stage.Hunt || !ReducedVisionUntil.ContainsKey(id)) return;
        options.SetFloat(FloatOptionNames.CrewLightMod, options.GetFloat(FloatOptionNames.CrewLightMod) * ReducedVisionMultiplier);
        options.SetFloat(FloatOptionNames.ImpostorLightMod, options.GetFloat(FloatOptionNames.ImpostorLightMod) * ReducedVisionMultiplier);
    }

    private static void TryPushHunter(PlayerControl hunter, Collider2D room, Vector2 direction)
    {
        if (!hunter.Collider) return;
        Vector2 start = hunter.Pos();
        Vector2 safe = start;
        for (int step = 1; step <= 6; step++)
        {
            Vector2 next = start + direction * (step * 0.2f);
            if (!room.OverlapPoint(next) || PhysicsHelpers.AnythingBetween(hunter.Collider, start, next, Constants.ShipOnlyMask, false)) break;
            safe = next;
        }
        if ((safe - start).sqrMagnitude >= 0.09f) hunter.TP(safe, log: false);
    }

    private static void SlowHunter(PlayerControl hunter, float now)
    {
        byte id = hunter.PlayerId;
        float normalSpeed = StormSlows.TryGetValue(id, out var previous) ? previous.NormalSpeed
            : Main.AllPlayerSpeed.GetValueOrDefault(id, Main.RealOptionsData.GetFloat(AmongUs.GameOptions.FloatOptionNames.PlayerSpeedMod));
        if (LanternBoosts.TryGetValue(id, out var boost)) normalSpeed = boost.BaseSpeed;
        StormSlows[id] = (now + TornadoSlowDurationOption.GetFloat(), normalSpeed);
        ApplyHunterItemSpeed(id, normalSpeed);
    }

    private static void RemoveStormSlow(byte id)
    {
        if (StormSlows.Remove(id, out var slow)) ApplyHunterItemSpeed(id, slow.NormalSpeed);
    }

    private static void ApplyHunterItemSpeed(byte id, float normalSpeed)
    {
        float speed = LanternBoosts.ContainsKey(id) ? normalSpeed * LanternSpeedOption.GetFloat() : normalSpeed;
        if (StormSlows.ContainsKey(id)) speed = Mathf.Min(speed, TornadoSpeedOption.GetFloat());
        Main.AllPlayerSpeed[id] = speed;
        PlayerControl player = Utils.GetPlayerById(id);
        if (player) player.MarkDirtySettings();
    }

    private static void StartFirecrackerBurst(PlayerControl player, Vector2 direction)
    {
        byte id = player.PlayerId;
        bool flash = HeldFlashbangs.Remove(id);
        bool ice = !flash && HeldIceFirecrackers.Remove(id);
        LaunchFirecracker(player, direction, ice, flash);
        if (HeldGatlings.Remove(id)) ActiveBursts[id] = new Burst(direction, GatlingShotsOption.GetInt() - 1, Time.time + 0.2f);
        if (flash) SyncState();
    }

    private static void LaunchFirecracker(PlayerControl player, Vector2 direction, bool ice, bool flash = false)
    {
        Firecracker inactive = Firecrackers.FirstOrDefault(x => !x.Active && x.IsFlashbang == flash && x.Ready && x.playerControl);
        if (inactive != null) inactive.Reuse(player.Pos(), direction, player, ice);
        else Firecrackers.Add(new Firecracker(player.Pos(), direction, player, ice, flash));
    }

    private static void UpdateFirecrackerBursts()
    {
        foreach ((byte id, Burst burst) in ActiveBursts.ToArray())
        {
            PlayerControl hunter = Utils.GetPlayerById(id);
            if (!IsItemParticipant(hunter) || hunter.inVent || hunter.onLadder || hunter.inMovingPlat)
            {
                ActiveBursts.Remove(id);
                continue;
            }
            if (Time.time < burst.NextAt) continue;
            LaunchFirecracker(hunter, burst.Direction, ice: false);
            if (burst.Remaining <= 1) ActiveBursts.Remove(id);
            else ActiveBursts[id] = burst with { Remaining = burst.Remaining - 1, NextAt = Time.time + 0.2f };
        }
    }

    private static void ResetStormEffects()
    {
        if (AmongUsClient.Instance.AmHost)
        {
            foreach (StormHazard hazard in StormHazards) hazard.Retire();
            foreach (byte id in StormSlows.Keys.ToArray()) RemoveStormSlow(id);
            foreach (byte id in ReducedVisionUntil.Keys.ToArray()) ClearReducedVision(id);
        }
        StormHazards.Clear();
        StormSlows.Clear();
        ReducedVisionUntil.Clear();
        StormUsed.Clear();
        HeldGatlings.Clear();
        ActiveBursts.Clear();
    }

    private readonly record struct Burst(Vector2 Direction, int Remaining, float NextAt);

    private sealed class StormHazard : ItemVisual
    {
        public readonly byte Owner;
        public readonly Collider2D Area;
        public readonly bool Tornado;
        public readonly float Starts;
        public readonly float Ends;
        public readonly HashSet<byte> Hit = [];
        public Vector2 Direction;
        private Vector2 Location;
        private bool Started;
        private readonly string ActiveSprite;
        protected override bool ConstantlyChangesPosition => true;

        public StormHazard(byte owner, Collider2D area, Vector2 location, Vector2 direction, float starts, bool tornado)
        {
            Owner = owner;
            Area = area;
            Tornado = tornado;
            Starts = starts;
            Ends = starts + 5f;
            Direction = direction;
            Location = location;
            ActiveSprite = tornado ? NaturalDisasters.Sprite("Tornado") : "<size=170%><color=#64dcff>◢▅▆◣</color></size>";
            Spawn("<size=115%><color=#ffd15c>!</color></size>\n" + ActiveSprite, location);
        }

        public void Advance()
        {
            if (!Started)
            {
                Started = true;
                RpcChangeSprite(ActiveSprite);
            }
            Vector2 next = Location + Direction * ((Tornado ? 1.5f : 2f) * Time.fixedDeltaTime);
            if (!Area.OverlapPoint(next))
            {
                if (Tornado) Direction = -Direction;
                return;
            }
            Location = next;
            TP(next);
        }
    }
}

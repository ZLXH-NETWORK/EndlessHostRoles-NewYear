using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using EHR.Modules;
using EHR.Roles;
using Hazel;
using UnityEngine;

namespace EHR.Gamemodes;

public static partial class NianHunt
{
    private enum Stage : byte { Briefing, Hunt, Vigil, Ended }

    private static OptionItem HealthOption;
    private static OptionItem HunterHealthOption;
    private static OptionItem SpeedOption;
    private static OptionItem ContactCooldownOption;
    private static OptionItem NianAttackDamageOption;
    private static OptionItem ThrowCooldownOption;
    private static OptionItem DamageOption;
    private static OptionItem VigilDurationOption;
    private static OptionItem HuntDurationOption;
    private static OptionItem RespawnDelayOption;
    private static OptionItem NianCountOption;
    private static OptionItem RepelCooldownOption;
    private static OptionItem RepelRadiusOption;
    private static OptionItem TrackingBlindDurationOption;
    private static OptionItem NianMoveLockDurationOption;
    private static OptionItem NianTrackingCountOption;
    private static OptionItem RageHealthOption;
    private static OptionItem RageSpeedOption;
    private static OptionItem RageAttackCooldownOption;
    private static OptionItem RageShieldHitsOption;
    private static OptionItem HunterRespawnLimitOption;
    private static OptionItem HunterRespawnProtectionOption;

    private static Stage CurrentStage;
    private static byte NianId = byte.MaxValue;
    private static readonly HashSet<byte> NianIds = [];
    private static readonly HashSet<byte> DisconnectedNians = [];
    private static int Health;
    private static int MaxHealth;
    private static int HunterMaxHealth;
    private static float VigilRemaining;
    private static float VigilDuration;
    private static float BriefingRemaining;
    private static float VigilFlashRemaining;
    private static int LastVigilNameSecond = -1;
    private static float HuntRemaining;
    private static float HuntDuration;
    private static float RespawnDelay;
    private static float NianMoveLockRemaining;
    private static float ThrowCooldown;
    private static float Damage;
    private static float ContactCooldown;
    private static float NianSpeed;
    private static float NianMoveLockDuration;
    private static float NianMoveLockReminder;
    private static byte SelectedNianPlayerId = byte.MaxValue;
    private static float StateSyncTimer;
    private static readonly Dictionary<byte, int> HunterHealth = [];
    private static readonly Dictionary<byte, int> NianHealth = [];
    // An entry also marks an enraged Nian after its shield charges reach zero.
    private static readonly Dictionary<byte, int> RageShields = [];
    private static readonly Dictionary<byte, int> HunterRespawnsUsed = [];
    private static readonly Dictionary<byte, float> HunterRespawnProtectedUntil = [];
    private static readonly Dictionary<byte, NewYearDragonOutfit> OriginalNianOutfits = [];
    private static readonly Dictionary<byte, float> NianLastAttackTimes = [];
    private static readonly Dictionary<(byte Hunter, byte Nian), long> HiddenTrackingUntil = [];
    private static readonly Dictionary<byte, float> ThrowCooldownsUntil = [];
    private static readonly Dictionary<byte, long> RespawnTimes = [];
    private static readonly HashSet<byte> RespawnsInProgress = [];
    private static readonly Dictionary<byte, Vector2> LastPositions = [];
    private static readonly Dictionary<byte, float> BriefingOriginalSpeeds = [];
    private static readonly Dictionary<byte, (Vector2 Position, float NextCorrection)> OpeningPositionLocks = [];
    private static readonly Dictionary<byte, Vector2> MoveDirections = [];
    private static readonly HashSet<byte> PlayerRoster = [];
    private static readonly Dictionary<byte, string> OriginalNames = [];
    private static readonly Dictionary<byte, string> PrivateNameplates = [];
    private static readonly List<Firecracker> Firecrackers = [];
    private static ((float Left, float Right) X, (float Bottom, float Top) Y) MapBounds;

    public static bool IsNian(byte playerId) => NianIds.Contains(playerId);
    public static bool IsAnyNian(byte playerId) => NianIds.Contains(playerId);
    public static bool NianTeamWon => CustomWinnerHolder.WinnerIds.Overlaps(NianIds);
    public static byte NianPlayerId => NianId;
    public static float FirecrackerCooldown => ThrowCooldown;
    public static float GetVanishCooldown(byte playerId) => IsAnyNian(playerId) ? RepelCooldownOption.GetFloat() : ThrowCooldownOption.GetFloat();
    public static float GetNianAttackCooldown(byte playerId) =>
        RageShields.ContainsKey(playerId) ? RageAttackCooldownOption.GetFloat() : ContactCooldown;
    public static bool CanUseActions => CurrentStage == Stage.Hunt && NianId != byte.MaxValue;
    public static bool CanUseKillButton(byte playerId) => CanUseActions && IsAnyNian(playerId);

    public static bool IsOpeningMovementLocked(byte playerId) => CurrentStage switch
    {
        Stage.Briefing => IsAnyNian(playerId) || PlayerRoster.Contains(playerId),
        Stage.Hunt => NianMoveLockRemaining > 0f && IsAnyNian(playerId),
        _ => false
    };

    public static bool SelectNianPlayer(byte playerId)
    {
        PlayerControl selected = Utils.GetPlayerById(playerId);
        if (!selected || selected.Data.Disconnected || ChatCommands.Spectators.Contains(playerId)) return false;
        SelectedNianPlayerId = playerId;
        return true;
    }

    public static void SetupCustomOption()
    {
        const CustomGameMode mode = CustomGameMode.NianHunt;
        const TabGroup tab = TabGroup.GameSettings;
        Color color = new(0.85f, 0.12f, 0.12f);
        int id = 86_527_001;

        HealthOption = new IntegerOptionItem(id++, "NianHunt.Health", new(20, 500, 10), 100, tab)
            .SetHeader(true).SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        SpeedOption = new FloatOptionItem(id++, "NianHunt.Speed", new(0.5f, 1.5f, 0.05f), 0.75f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Multiplier);
        ContactCooldownOption = new FloatOptionItem(id++, "NianHunt.ContactCooldown", new(1f, 30f, 1f), 5f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        ThrowCooldownOption = new FloatOptionItem(id++, "NianHunt.ThrowCooldown", new(1f, 30f, 1f), 5f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        DamageOption = new FloatOptionItem(id++, "NianHunt.Damage", new(1f, 50f, 1f), 20f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        VigilDurationOption = new IntegerOptionItem(id++, "NianHunt.VigilDuration", new(10, 60, 5), 20, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        // Keep the removed option's ID unused so saved settings retain their IDs.
        id++;
        HuntDurationOption = new IntegerOptionItem(id++, "NianHunt.HuntDuration", new(60, 600, 30), 300, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        RespawnDelayOption = new IntegerOptionItem(id, "NianHunt.RespawnDelay", new(5, 60, 1), 5, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        HunterHealthOption = new IntegerOptionItem(86_527_010, "NianHunt.HunterHealth", new(20, 200, 10), 80, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        NianAttackDamageOption = new IntegerOptionItem(86_527_011, "NianHunt.NianAttackDamage", new(10, 100, 5), 40, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        NianCountOption = new IntegerOptionItem(86_527_012, "NianHunt.NianCount", new(1, 5, 1), 1, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Players);
        RepelCooldownOption = new FloatOptionItem(86_527_013, "NianHunt.RepelCooldown", new(5f, 60f, 5f), 20f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        RepelRadiusOption = new FloatOptionItem(86_527_014, "NianHunt.RepelRadius", new(1f, 5f, 0.5f), 2.5f, tab)
            .SetColor(color).SetGameMode(mode);
        TrackingBlindDurationOption = new IntegerOptionItem(86_527_015, "NianHunt.TrackingBlindDuration", new(1, 30, 1), 8, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        NianMoveLockDurationOption = new IntegerOptionItem(86_527_016, "NianHunt.MoveLockDuration", new(0, 60, 1), 10, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        NianTrackingCountOption = new IntegerOptionItem(86_527_017, "NianHunt.NianTrackingCount", new(1, 14, 1), 3, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Players);
        RageHealthOption = new IntegerOptionItem(86_527_018, "NianHunt.RageHealth", new(0, 500, 1), 40, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Pieces);
        RageSpeedOption = new FloatOptionItem(86_527_019, "NianHunt.RageSpeed", new(0.5f, 3f, 0.05f), 1.25f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Multiplier);
        RageAttackCooldownOption = new FloatOptionItem(86_527_020, "NianHunt.RageAttackCooldown", new(1f, 30f, 1f), 2f, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        RageShieldHitsOption = new IntegerOptionItem(86_527_021, "NianHunt.RageShieldHits", new(0, 20, 1), 2, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Times);
        HunterRespawnLimitOption = new IntegerOptionItem(86_527_022, "NianHunt.HunterRespawnLimit", new(0, 20, 1), 3, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Times);
        HunterRespawnProtectionOption = new IntegerOptionItem(86_527_023, "NianHunt.HunterRespawnProtection", new(0, 30, 1), 3, tab)
            .SetColor(color).SetGameMode(mode).SetValueFormat(OptionFormat.Seconds);
        SetupItemOptions(tab, color);
        SetupStormOptions(tab, color);
    }

    public static void Init()
    {
        if (Options.CurrentGameMode != CustomGameMode.NianHunt) return;

        CurrentStage = Stage.Briefing;
        NianId = byte.MaxValue;
        NianIds.Clear();
        DisconnectedNians.Clear();
        MaxHealth = Health = HealthOption.GetInt();
        HunterMaxHealth = HunterHealthOption.GetInt();
        NianSpeed = SpeedOption.GetFloat();
        NianMoveLockDuration = NianMoveLockDurationOption.GetInt();
        ContactCooldown = ContactCooldownOption.GetFloat();
        ThrowCooldown = ThrowCooldownOption.GetFloat();
        Damage = DamageOption.GetFloat();
        VigilDuration = VigilDurationOption.GetInt();
        BriefingRemaining = 5f;
        VigilFlashRemaining = 1.5f;
        LastVigilNameSecond = -1;
        BriefingNamesApplied = false;
        HuntDuration = HuntDurationOption.GetInt();
        RespawnDelay = RespawnDelayOption.GetInt();
        AURoleOptions.PhantomCooldown = ThrowCooldown;
        AURoleOptions.PhantomDuration = 0.1f;
        VigilRemaining = VigilDuration;
        HuntRemaining = HuntDuration;
        NianMoveLockRemaining = NianMoveLockDuration;
        NianMoveLockReminder = 0f;
        StateSyncTimer = 0f;
        HunterHealth.Clear();
        NianHealth.Clear();
        RageShields.Clear();
        HunterRespawnsUsed.Clear();
        HunterRespawnProtectedUntil.Clear();
        OriginalNianOutfits.Clear();
        NianLastAttackTimes.Clear();
        HiddenTrackingUntil.Clear();
        ThrowCooldownsUntil.Clear();
        LastPositions.Clear();
        BriefingOriginalSpeeds.Clear();
        OpeningPositionLocks.Clear();
        MoveDirections.Clear();
        RespawnTimes.Clear();
        RespawnsInProgress.Clear();
        PlayerRoster.Clear();
        OriginalNames.Clear();
        PrivateNameplates.Clear();
        Firecrackers.Clear();
        ResetItems();
        DamageDealt.Clear();
        HunterKillsByNian.Clear();
        FinalBlowHunterId = byte.MaxValue;

        List<PlayerControl> players = Main.CachedAlivePlayerControls().Where(x => !ChatCommands.Spectators.Contains(x.PlayerId)).ToList();
        if (players.Count < 2)
        {
            Logger.Warn("NianHunt needs at least two active players", "NianHunt");
            return;
        }

        if (AmongUsClient.Instance.AmHost)
        {
            int nianCount = Mathf.Clamp(NianCountOption.GetInt(), 1, players.Count - 1);
            PlayerControl selectedNian = SelectedNianPlayerId == byte.MaxValue
                ? null
                : players.FirstOrDefault(x => x.PlayerId == SelectedNianPlayerId);
            List<PlayerControl> nianPlayers = [];
            if (selectedNian) nianPlayers.Add(selectedNian);
            nianPlayers.AddRange(players.Where(x => !selectedNian || x.PlayerId != selectedNian.PlayerId)
                .OrderBy(_ => Random.Range(0, 10000)).Take(nianCount - nianPlayers.Count));
            SelectedNianPlayerId = byte.MaxValue;
            NianId = nianPlayers[0].PlayerId;
            NianIds.UnionWith(nianPlayers.Select(x => x.PlayerId));
            PlayerRoster.UnionWith(players.Where(x => !NianIds.Contains(x.PlayerId)).Select(x => x.PlayerId));
            foreach (byte playerId in PlayerRoster) HunterHealth[playerId] = HunterMaxHealth;
            foreach (PlayerControl player in players)
            {
                OriginalNames[player.PlayerId] = Main.AllPlayerNames.GetValueOrDefault(player.PlayerId, player.Data.PlayerName);
                DamageDealt[player.PlayerId] = 0;
            }
            foreach (PlayerControl nian in nianPlayers)
            {
                NianHealth[nian.PlayerId] = MaxHealth;
                OriginalNianOutfits[nian.PlayerId] = NewYearDragonOutfit.Capture(nian);
                NewYearDragonOutfit.Dragon.Apply(nian);
            }
            SyncState();
            foreach (byte nianId in NianIds)
            {
                foreach (byte hunterId in PlayerRoster) TargetArrow.Add(hunterId, nianId);
                foreach (byte hunterId in PlayerRoster) TargetArrow.Add(nianId, hunterId);
            }
        }

        MapBounds = GetMapBounds();
        foreach (PlayerControl pc in players)
        {
            pc.RpcResetTasks();
            pc.SetKillCooldownNonSync(IsAnyNian(pc.PlayerId) ? ContactCooldown : ThrowCooldown);
            LastPositions[pc.PlayerId] = pc.Pos();
            MoveDirections[pc.PlayerId] = Vector2.right;
            if (IsAnyNian(pc.PlayerId))
            {
                Main.AllPlayerSpeed[pc.PlayerId] = NianMoveLockRemaining > 0f ? 0f : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod) * NianSpeed;
                pc.MarkDirtySettings();
            }
        }
    }

    private static ((float Left, float Right) X, (float Bottom, float Top) Y) GetMapBounds()
    {
        List<Vector2> points = Main.LIMap
            ? ShipStatus.Instance.AllRooms.Select(x => (Vector2)x.transform.position).ToList()
            : RandomSpawn.SpawnMap.GetSpawnMap().Positions?.Values.ToList();
        if (points == null || points.Count == 0) return ((-30f, 30f), (-30f, 30f));
        return ((points.Min(x => x.x) - 5f, points.Max(x => x.x) + 5f), (points.Min(x => x.y) - 5f, points.Max(x => x.y) + 5f));
    }

    public static void OnVanish(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || CurrentStage != Stage.Hunt || !player.IsAlive()
            || ThrowCooldownsUntil.GetValueOrDefault(player.PlayerId) > Utils.TimeStamp) return;

        float abilityCooldown = GetVanishCooldown(player.PlayerId);
        AURoleOptions.PhantomCooldown = abilityCooldown;

        if (IsAnyNian(player.PlayerId))
        {
            if (CrossesSeal(player.PlayerId, player.Pos())) return;
            if (CanSummonStorm(player.PlayerId))
            {
                if (!TrySummonStorm(player)) return;
            }
            else RepelHunters(player);
            ThrowCooldownsUntil[player.PlayerId] = Utils.TimeStamp + (long)abilityCooldown;
            return;
        }

        if (!PlayerRoster.Contains(player.PlayerId)) return;
        if (HeldEnvelopes.Contains(player.PlayerId))
        {
            if (TryPlaceEnvelope(player)) ThrowCooldownsUntil[player.PlayerId] = Utils.TimeStamp + ThrowCooldown;
            return;
        }

        Vector2 direction = MoveDirections.GetValueOrDefault(player.PlayerId, Vector2.right);
        if (direction.sqrMagnitude < 0.01f) direction = Vector2.right;

        StartFirecrackerBurst(player, direction.normalized);
        ThrowCooldownsUntil[player.PlayerId] = Utils.TimeStamp + ThrowCooldown;
        player.SetKillCooldownNonSync(ThrowCooldown);
    }

    private static void RepelHunters(PlayerControl nian)
    {
        float radius = RepelRadiusOption.GetFloat();
        long blindUntil = Utils.TimeStamp + TrackingBlindDurationOption.GetInt();

        var vents = ShipStatus.Instance?.AllVents;
        List<(int Id, Vector2 Position)> destinations = [];
        if (vents != null)
        {
            foreach (Vent vent in vents)
            {
                if (!vent || !vent.gameObject.activeInHierarchy) continue;
                // Use the game's existing vent teleport offset; the hunter stays outside the vent.
                destinations.Add((vent.Id, (Vector2)vent.transform.position + new Vector2(0f, 0.3636f)));
            }
        }

        Dictionary<int, int> ventUse = [];
        Vector2 nianPosition = nian.Pos();
        foreach (PlayerControl hunter in Main.CachedAlivePlayerControls()
                     .Where(x => PlayerRoster.Contains(x.PlayerId) && !IsAnyNian(x.PlayerId) && !x.Data.Disconnected)
                     .OrderBy(x => x.PlayerId).ToArray())
        {
            Vector2 position = hunter.Pos();
            if (!FastVector2.DistanceWithinRange(nianPosition, position, radius)) continue;

            // Prefer distinct vents. If there are too few, reuse the least-used nearest one.
            foreach ((int ventId, Vector2 destination) in destinations
                         .Where(x => (x.Position - position).sqrMagnitude >= 0.09f)
                         .OrderBy(x => ventUse.GetValueOrDefault(x.Id))
                         .ThenBy(x => (x.Position - position).sqrMagnitude)
                         .ThenBy(x => x.Id).Take(1))
            {
                if (hunter.TP(destination, log: false))
                    ventUse[ventId] = ventUse.GetValueOrDefault(ventId) + 1;
            }

            foreach (byte nianId in NianIds)
            {
                TargetArrow.Remove(hunter.PlayerId, nianId);
                HiddenTrackingUntil[(hunter.PlayerId, nianId)] = blindUntil;
            }
        }

        SyncState();
    }

    public static void OnCheckMurder(PlayerControl nian, PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || !CanUseKillButton(nian.PlayerId) || !target || IsAnyNian(target.PlayerId)) return;
        TryAttackHunter(nian, target);
    }

    private static bool TryAttackHunter(PlayerControl nian, PlayerControl hunter)
    {
        if (!AmongUsClient.Instance.AmHost || !CanUseKillButton(nian.PlayerId) || !PlayerRoster.Contains(hunter.PlayerId)
            || !hunter.IsAlive() || CrossesSeal(nian.PlayerId, nian.Pos())) return false;

        float now = Time.time;
        if (HunterRespawnProtectedUntil.GetValueOrDefault(hunter.PlayerId) > now) return false;
        float cooldown = GetNianAttackCooldown(nian.PlayerId);
        if (NianLastAttackTimes.TryGetValue(nian.PlayerId, out float lastAttack) && now - lastAttack < cooldown) return false;
        int oldHealth = HunterHealth.GetValueOrDefault(hunter.PlayerId, HunterMaxHealth);
        if (oldHealth <= 0) return false;
        NianLastAttackTimes[nian.PlayerId] = now;
        Main.KillTimers[nian.PlayerId] = cooldown;
        nian.SetKillCooldownNonSync(cooldown);
        return DamageHunter(nian, hunter, NianAttackDamageOption.GetInt());
    }

    private static bool DamageHunter(PlayerControl nian, PlayerControl hunter, int damage)
    {
        if (!IsActiveNian(nian.PlayerId) || !IsItemParticipant(hunter) || !PlayerRoster.Contains(hunter.PlayerId)
            || HunterRespawnProtectedUntil.GetValueOrDefault(hunter.PlayerId) > Time.time) return false;
        int oldHealth = HunterHealth.GetValueOrDefault(hunter.PlayerId, HunterMaxHealth);
        if (oldHealth <= 0) return false;
        int health = Mathf.Max(0, oldHealth - damage);
        HunterHealth[hunter.PlayerId] = health;
        RecordDamage(nian.PlayerId, oldHealth - health);
        if (health == 0) HunterKillsByNian[nian.PlayerId] = HunterKillsByNian.GetValueOrDefault(nian.PlayerId) + 1;
        SyncState();
        hunter.RpcSetName(GetNameplateText(hunter));
        Utils.NotifyRoles(SpecifyTarget: hunter, SendOption: SendOption.None);
        hunter.Notify(Translator.GetString("NianHunt.HunterHit")
            .Replace("{0}", (oldHealth - health).ToString())
            .Replace("{1}", health.ToString())
            .Replace("{2}", HunterMaxHealth.ToString()));

        if (health <= 0)
        {
            ClearHunterItems(hunter.PlayerId);
            nian.Kill(hunter);
        }
        return true;
    }

    private static void ProcessTrackingRecovery()
    {
        long now = Utils.TimeStamp;
        foreach (KeyValuePair<(byte Hunter, byte Nian), long> item in HiddenTrackingUntil.ToArray())
        {
            if (item.Value > now) continue;
            HiddenTrackingUntil.Remove(item.Key);
            if (PlayerRoster.Contains(item.Key.Hunter) && NianIds.Contains(item.Key.Nian)
                && Utils.GetPlayerById(item.Key.Hunter)?.IsAlive() == true
                && Utils.GetPlayerById(item.Key.Nian)?.IsAlive() == true)
                TargetArrow.Add(item.Key.Hunter, item.Key.Nian);
        }
    }

    public static class FixedUpdatePatch
    {
        public static void Postfix(PlayerControl pc)
        {
            if (pc != PlayerControl.LocalPlayer) return;
            if (!AmongUsClient.Instance.AmHost || Options.CurrentGameMode != CustomGameMode.NianHunt || !GameStates.IsInTask || !Main.IntroDestroyed || ExileController.Instance || GameStates.IsEnded)
                return;

            if (GameStates.IsMeeting) return;

            ProcessRespawns();
            ProcessTrackingRecovery();
            KeepPlayersAtOpeningPositions();

            if (CurrentStage == Stage.Briefing)
            {
                if (!BriefingNamesApplied)
                {
                    FreezeForBriefing();
                    foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
                        SetPrivateNameplate(player, GetNameplateText(player, includePrivateTracking: true, includeBriefing: true));
                    BriefingNamesApplied = true;
                }

                BriefingRemaining = Mathf.Max(0f, BriefingRemaining - Time.fixedDeltaTime);
                if (BriefingRemaining <= 0f) BeginHunt();
                return;
            }

            if (NianMoveLockRemaining > 0f)
            {
                NianMoveLockRemaining = Mathf.Max(0f, NianMoveLockRemaining - Time.fixedDeltaTime);
                if (NianMoveLockRemaining == 0f)
                {
                    OpeningPositionLocks.Clear();
                    ApplyNianSpeed();
                    PlayerGameOptionsSender.SendAllImmediately();
                }
                NianMoveLockReminder -= Time.fixedDeltaTime;
                if (NianMoveLockReminder <= 0f)
                {
                    NianMoveLockReminder = 2f;
                    foreach (byte nianId in NianIds)
                    {
                        PlayerControl lockedNian = Utils.GetPlayerById(nianId);
                        if (lockedNian)
                            lockedNian.Notify(Translator.GetString("NianHunt.MoveLocked").Replace("{0}", Mathf.CeilToInt(NianMoveLockRemaining).ToString()));
                    }
                    foreach (byte nianId in NianIds) UpdateNianNameplate(nianId);
                }
            }

            StateSyncTimer -= Time.fixedDeltaTime;
            bool syncTick = StateSyncTimer <= 0f;
            if (syncTick) StateSyncTimer = 1f;

            if (CurrentStage == Stage.Vigil)
            {
                VigilRemaining = Mathf.Max(0f, VigilRemaining - Time.fixedDeltaTime);
                int vigilSecond = Mathf.CeilToInt(VigilRemaining);
                if (vigilSecond != LastVigilNameSecond)
                {
                    LastVigilNameSecond = vigilSecond;
                    UpdateHunterNameplates();
                    SyncModeStatus();
                    RefreshPrivateNameplates();
                }

                VigilFlashRemaining -= Time.fixedDeltaTime;
                if (VigilFlashRemaining <= 0f)
                {
                    VigilFlashRemaining = 3f;
                    FlashVanillaHunters();
                }
                return;
            }

            if (CurrentStage != Stage.Hunt) return;

            UpdateItems();
            UpdateFirecrackerBursts();
            UpdateStorms();
            HuntRemaining = Mathf.Max(0f, HuntRemaining - Time.fixedDeltaTime);
            if (syncTick)
            {
                SyncModeStatus();
                RefreshPrivateNameplates();
            }

            foreach (PlayerControl player in Main.CachedAlivePlayerControls())
            {
                Vector2 position = player.Pos();
                Vector2 delta = position - LastPositions.GetValueOrDefault(player.PlayerId, position);
                if (delta.sqrMagnitude > 0.0001f) MoveDirections[player.PlayerId] = delta.normalized;
                LastPositions[player.PlayerId] = position;
            }

            foreach (Firecracker firecracker in Firecrackers.Where(x => x.Active && x.Ready).ToArray())
            {
                PlayerControl hitNian = NianIds.Select(Utils.GetPlayerById)
                    .FirstOrDefault(x => x && IsActiveNian(x.PlayerId) && FastVector2.DistanceWithinRange(firecracker.Position, x.Pos(), 0.65f));
                if (hitNian)
                {
                    firecracker.SetInactive();
                    byte nianId = hitNian.PlayerId;
                    if (firecracker.IsFlashbang)
                    {
                        ReduceVision(hitNian, Time.time + FlashbangDurationOption.GetFloat());
                        hitNian.Notify(Translator.GetString("NianHunt.ItemNianFlashed"));
                        continue;
                    }
                    if (firecracker.IsFrozen) FreezeNian(hitNian);
                    if (RageShields.TryGetValue(nianId, out int shieldHits) && shieldHits > 0)
                    {
                        RageShields[nianId] = shieldHits - 1;
                        firecracker.Thrower?.Notify(Translator.GetString("NianHunt.RageBlocked"));
                        SyncState();
                        UpdateNianNameplate(nianId);
                        continue;
                    }

                    int oldHealth = NianHealth.GetValueOrDefault(nianId, MaxHealth);
                    int health = Mathf.Max(0, oldHealth - Mathf.RoundToInt(Damage));
                    NianHealth[nianId] = health;
                    RecordDamage(firecracker.ThrowerId, oldHealth - health);
                    if (health > 0 && health <= RageHealthOption.GetInt()) TryEnterRage(hitNian);
                    firecracker.Thrower?.Notify(Translator.GetString("NianHunt.Hit")
                        .Replace("{0}", (oldHealth - health).ToString())
                        .Replace("{1}", health.ToString())
                        .Replace("{2}", MaxHealth.ToString()));
                    SyncState();
                    UpdateNianNameplate(hitNian.PlayerId);
                    Utils.FlashColor(new(1f, 0.2f, 0.1f, 0.35f), 0.35f);
                    if (health <= 0)
                    {
                        DefeatNian(hitNian, firecracker.ThrowerId);
                        if (CurrentStage != Stage.Hunt) return;
                    }
                }
            }

            PlayerControl[] hunters = Main.CachedAlivePlayerControls()
                .Where(x => PlayerRoster.Contains(x.PlayerId) && !ChatCommands.Spectators.Contains(x.PlayerId)).ToArray();
            foreach (byte nianId in NianIds.ToArray())
            {
                PlayerControl nian = Utils.GetPlayerById(nianId);
                if (!nian || !IsActiveNian(nianId)) continue;
                foreach (PlayerControl hunter in hunters)
                    if (FastVector2.DistanceWithinRange(nian.Pos(), hunter.Pos(), 0.65f)) TryAttackHunter(nian, hunter);
            }

        }
    }

    private static bool BriefingNamesApplied;

    private static void FreezeForBriefing()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        BriefingOriginalSpeeds.Clear();
        foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
        {
            if (!IsOpeningMovementLocked(player.PlayerId)) continue;
            BriefingOriginalSpeeds[player.PlayerId] = Main.AllPlayerSpeed.GetValueOrDefault(
                player.PlayerId, Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod));
            Main.AllPlayerSpeed[player.PlayerId] = 0f;
            player.MarkDirtySettings();
        }
        PlayerGameOptionsSender.SendAllImmediately();
    }

    private static void KeepPlayersAtOpeningPositions()
    {
        if (CurrentStage != Stage.Briefing && (CurrentStage != Stage.Hunt || NianMoveLockRemaining <= 0f)) return;

        float now = Time.time;
        foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
        {
            byte id = player.PlayerId;
            if (!IsOpeningMovementLocked(id) || !player.NetTransform || player.inVent || player.onLadder || player.inMovingPlat) continue;
            // Airship players can still be choosing a spawn point when the intro closes.
            if (Main.CurrentMap == MapNames.Airship && !RandomSpawn.CustomNetworkTransformHandleRpcPatch.HasSpawned.Contains(id)) continue;

            Vector2 position = player.Pos();
            if (!OpeningPositionLocks.TryGetValue(id, out var movementLock))
            {
                OpeningPositionLocks[id] = (position, 0f);
                continue;
            }
            if (now < movementLock.NextCorrection || FastVector2.DistanceWithinRange(position, movementLock.Position, 0.35f)) continue;

            OpeningPositionLocks[id] = (movementLock.Position, now + 1f);
            player.TP(movementLock.Position, log: false);
        }
    }

    private static void BeginHunt()
    {
        CurrentStage = Stage.Hunt;
        HuntRemaining = HuntDuration;
        NianMoveLockRemaining = NianMoveLockDuration;
        NianMoveLockReminder = 0f;
        OpeningPositionLocks.Clear();
        foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
        {
            if (IsAnyNian(player.PlayerId))
            {
                if (NianHealth.GetValueOrDefault(player.PlayerId, MaxHealth) <= RageHealthOption.GetInt())
                    TryEnterRage(player);
                ApplyNianSpeed(player);
                continue;
            }

            if (BriefingOriginalSpeeds.TryGetValue(player.PlayerId, out float speed))
            {
                Main.AllPlayerSpeed[player.PlayerId] = speed;
                player.MarkDirtySettings();
            }
        }
        BriefingOriginalSpeeds.Clear();
        SyncState();
        PlaceNiansAwayFromHunters();
        PlayerGameOptionsSender.SendAllImmediately();
        StartItemWaves();
        UpdateVanillaNameplates();
        foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
        {
            SetPrivateNameplate(player, GetNameplateText(player, includePrivateTracking: true));
            if (player.IsModdedClient())
                player.RpcResetAbilityCooldown();
        }
    }

    private static void TryEnterRage(PlayerControl nian)
    {
        if (!RageShields.TryAdd(nian.PlayerId, RageShieldHitsOption.GetInt())) return;
        ApplyNianSpeed(nian);
        nian.ResetKillCooldown(false);

        if (!NianLastAttackTimes.TryGetValue(nian.PlayerId, out float lastAttack)) return;
        float remaining = Mathf.Max(0f, GetNianAttackCooldown(nian.PlayerId) - (Time.time - lastAttack));
        Main.KillTimers[nian.PlayerId] = remaining;
        if (nian.IsModdedClient()) nian.SetKillCooldownNonSync(remaining);
        else nian.SetKillCooldown(remaining);
    }

    private static void UpdateHunterNameplates()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (byte id in PlayerRoster)
        {
            PlayerControl hunter = Utils.GetPlayerById(id);
            if (hunter) hunter.RpcSetName(GetNameplateText(hunter));
        }
    }

    private static void RefreshPrivateNameplates()
    {
        if (!AmongUsClient.Instance.AmHost || CurrentStage is not (Stage.Hunt or Stage.Vigil)) return;
        foreach (PlayerControl player in Main.EnumerateAlivePlayerControls())
        {
            TargetArrow.OnFixedUpdate(player);
            SetPrivateNameplate(player, GetNameplateText(player, includePrivateTracking: true));
        }
    }

    private static void SetPrivateNameplate(PlayerControl player, string name)
    {
        if (!AmongUsClient.Instance.AmHost || !player || PrivateNameplates.GetValueOrDefault(player.PlayerId) == name) return;
        CustomRpcSender sender = CustomRpcSender.Create("NianHunt private nameplate", SendOption.Reliable, log: false);
        CustomRpcSenderExtensions.RpcSetName(ref sender, player, player, name);
        sender.SendMessage();
        PrivateNameplates[player.PlayerId] = name;
    }

    private static void PlaceNiansAwayFromHunters()
    {
        if (!AmongUsClient.Instance.AmHost || NianIds.Count == 0) return;
        List<Vector2> candidates = Main.LIMap
            ? ShipStatus.Instance.AllRooms.Select(room => (Vector2)room.transform.position).ToList()
            : RandomSpawn.SpawnMap.GetSpawnMap().Positions.Values.ToList();
        PlayerControl[] hunters = PlayerRoster.Select(Utils.GetPlayerById).Where(x => x && x.IsAlive()).ToArray();
        if (candidates.Count == 0 || hunters.Length == 0) return;

        List<Vector2> reserved = [];
        foreach (byte id in NianIds)
        {
            PlayerControl nian = Utils.GetPlayerById(id);
            if (!nian) continue;
            Vector2 destination = candidates
                .Where(point => reserved.All(other => Vector2.Distance(point, other) >= 4f))
                .DefaultIfEmpty(candidates[0])
                .MaxBy(point => hunters.Min(hunter => Vector2.Distance(point, hunter.Pos())));
            if (nian.TP(destination, true, false) && IsOpeningMovementLocked(id))
                OpeningPositionLocks[id] = (destination, Time.time + 1f);
            reserved.Add(destination);
            Logger.Info($"Placed Nian {id} away from hunters at {destination}", "NianHunt");
        }
    }

    private static void FlashVanillaHunters()
    {
        foreach (byte id in PlayerRoster)
        {
            PlayerControl hunter = Utils.GetPlayerById(id);
            if (hunter && hunter.IsAlive() && !hunter.IsModdedClient())
                hunter.ReactorFlash(flashDuration: 0.25f, canBlind: false);
        }
    }

    private static void ProcessRespawns()
    {
        if (CurrentStage is not (Stage.Hunt or Stage.Vigil)) return;
        long now = Utils.TimeStamp;
        foreach (byte id in PlayerRoster)
        {
            PlayerControl player = Utils.GetPlayerById(id);
            if (!player || player.Data.Disconnected || player.IsAlive() || RespawnTimes.ContainsKey(id)
                || RespawnsInProgress.Contains(id) || HunterRespawnsUsed.GetValueOrDefault(id) >= HunterRespawnLimitOption.GetInt()) continue;
            RespawnTimes[id] = now + (long)RespawnDelay;
            ClearHunterItems(id);
            player.ExileTemporarily();
            Logger.Info($"{Main.AllPlayerNames.GetValueOrDefault(id, id.ToString())} will respawn in {RespawnDelay:0}s", "NianHunt");
        }

        foreach ((byte id, long respawnAt) in RespawnTimes.ToArray())
        {
            PlayerControl player = Utils.GetPlayerById(id);
            if (!player || player.Data.Disconnected || player.IsAlive())
            {
                RespawnTimes.Remove(id);
                continue;
            }
            if (respawnAt > now) continue;
            RespawnTimes.Remove(id);
            if (!RespawnsInProgress.Add(id)) continue;

            LateTask.New(() => RespawnHunter(id), 0.1f, "NianHunt hunter respawn");
        }
    }

    private static void RespawnHunter(byte id)
    {
        try
        {
            if (!AmongUsClient.Instance.AmHost || Options.CurrentGameMode != CustomGameMode.NianHunt
                || CurrentStage == Stage.Ended || GameStates.IsEnded)
                return;

            PlayerControl player = Utils.GetPlayerById(id);
            if (!player || player.Data.Disconnected || player.IsAlive()
                || HunterRespawnsUsed.GetValueOrDefault(id) >= HunterRespawnLimitOption.GetInt()) return;

            player.ReviveFromTemporaryExile();
            HunterRespawnsUsed[id] = HunterRespawnsUsed.GetValueOrDefault(id) + 1;
            int protectionDuration = HunterRespawnProtectionOption.GetInt();
            if (protectionDuration > 0) HunterRespawnProtectedUntil[id] = Time.time + protectionDuration;
            // ReviveFromTemporaryExile may leave a non-vanilla client on Guardian Angel/Crewmate.
            // Restore the Phantom ability role explicitly so Vanish remains usable after respawn.
            player.RpcSetRoleGlobal(RoleTypes.Phantom);
            player.MarkDirtySettings();
            AURoleOptions.PhantomCooldown = ThrowCooldown;
            LateTask.New(player.SyncSettings, 0.15f, "NianHunt restore respawn settings");
            player.SetKillCooldownNonSync(ThrowCooldown);
            ThrowCooldownsUntil.Remove(id);
            HunterHealth[id] = HunterMaxHealth;
            if (CurrentStage == Stage.Hunt)
                foreach (byte nianId in NianIds)
                {
                    PlayerControl nian = Utils.GetPlayerById(nianId);
                    if (!nian || !nian.IsAlive()) continue;
                    TargetArrow.Add(nianId, id);
                    if (!HiddenTrackingUntil.ContainsKey((id, nianId))) TargetArrow.Add(id, nianId);
                }
            if (Main.LIMap) player.TPToRandomVent();
            else RandomSpawn.SpawnMap.GetSpawnMap().RandomTeleport(player);
            RPC.PlaySoundRPC(id, Sounds.SpawnSound);
            Utils.NotifyRoles(SpecifyTarget: player, SendOption: SendOption.None);
            player.RpcSetName(GetNameplateText(player));
            PrivateNameplates.Remove(id);
            if (protectionDuration > 0)
                player.Notify(Translator.GetString("NianHunt.HunterRespawnProtected").Replace("{0}", protectionDuration.ToString()), protectionDuration);
            LateTask.New(() =>
            {
                if (!player || !player.IsAlive()) return;
                AURoleOptions.PhantomCooldown = ThrowCooldown;
                player.RpcResetAbilityCooldown();
                player.SetKillCooldownNonSync(ThrowCooldown);
                SetPrivateNameplate(player, GetNameplateText(player, includePrivateTracking: true));
            }, 0.35f, "NianHunt reset respawned hunter ability");
            SyncState();
            Logger.Info($"{Main.AllPlayerNames.GetValueOrDefault(id, id.ToString())} respawned", "NianHunt");
        }
        finally
        {
            RespawnsInProgress.Remove(id);
        }
    }

    private static void DefeatNian(PlayerControl nian, byte throwerId)
    {
        if (CurrentStage != Stage.Hunt) return;
        ClearReducedVision(nian.PlayerId);
        TargetArrow.RemoveAllTarget(nian.PlayerId);
        foreach (byte hunterId in PlayerRoster) TargetArrow.Remove(hunterId, nian.PlayerId);
        if (OriginalNames.TryGetValue(nian.PlayerId, out string originalName)) nian.RpcSetName(originalName);
        if (OriginalNianOutfits.Remove(nian.PlayerId, out NewYearDragonOutfit outfit)) outfit.Apply(nian);

        bool allNiansDefeated = NianIds.Where(id => id != nian.PlayerId)
            .All(id => !IsActiveNian(id));
        if (allNiansDefeated)
        {
            FinalBlowHunterId = PlayerRoster.Contains(throwerId) ? throwerId : byte.MaxValue;
            CurrentStage = Stage.Vigil;
            VigilRemaining = VigilDuration;
            ResetItems();
            foreach (Firecracker firecracker in Firecrackers) firecracker.SetInactive();
            foreach (byte hunterId in PlayerRoster)
                foreach (byte nianId in NianIds) TargetArrow.Remove(hunterId, nianId);
        }

        SyncState();
        nian.Suicide(PlayerState.DeathReason.Kill);
        Utils.NotifyRoles(SendOption: SendOption.None);
        if (allNiansDefeated)
        {
            Utils.SendRPC(CustomRPC.ShowPopUp, Translator.GetString("NianHunt.NianDefeated"));
            Logger.SendInGame(Translator.GetString("NianHunt.NianDefeated"), new Color(1f, 0.8f, 0.25f));
            Utils.FlashColor(new(1f, 0.8f, 0.25f, 0.65f), 1.2f);
        }
    }

    public static bool CheckForGameEnd(out GameOverReason reason)
    {
        reason = GameOverReason.ImpostorsByKill;
        if (GameStates.IsEnded || NianIds.Count == 0 || CurrentStage == Stage.Ended) return false;
        if (CurrentStage is Stage.Briefing or Stage.Hunt && !NianIds.Any(IsActiveNian)
            && NianIds.Any(IsDisconnectedNian))
        {
            CurrentStage = Stage.Ended;
            // Forfeit awards the round to the remaining team even if a hunter is waiting to respawn.
            CustomWinnerHolder.WinnerIds = PlayerRoster.Where(id => !IsDisconnectedNian(id)).ToHashSet();
            if (CustomWinnerHolder.WinnerIds.Count == 0) CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            Main.DoBlockNameChange = true;
            RestoreAllNames();
            FinalizeRoundItems();
            return true;
        }
        if (!Main.IntroDestroyed || CurrentStage == Stage.Briefing) return false;

        if (AmongUsClient.Instance.AmHost) ProcessRespawns();
        if (RespawnTimes.Count > 0 || RespawnsInProgress.Count > 0) return false;

        int survivors = Main.CachedAlivePlayerControls().Count(x => PlayerRoster.Contains(x.PlayerId) && !x.Data.Disconnected);
        if (survivors == 0 || CurrentStage == Stage.Hunt && HuntRemaining <= 0f)
        {
            CurrentStage = Stage.Ended;
            CustomWinnerHolder.WinnerIds = NianIds.ToHashSet();
            Main.DoBlockNameChange = true;
            RestoreAllNames();
            FinalizeRoundItems();
            return true;
        }

        if (CurrentStage == Stage.Vigil && VigilRemaining <= 0f)
        {
            CurrentStage = Stage.Ended;
            CustomWinnerHolder.WinnerIds = Main.CachedAlivePlayerControls().Where(x => !IsAnyNian(x.PlayerId) && !ChatCommands.Spectators.Contains(x.PlayerId)).Select(x => x.PlayerId).ToHashSet();
            Main.DoBlockNameChange = true;
            RestoreAllNames();
            FinalizeRoundItems();
            return true;
        }
        return false;
    }

    public static string GetHudText()
    {
        if (NianId == byte.MaxValue) return string.Empty;
        int remainingNianHealth = NianHealth.Values.Sum();
        int totalNianHealth = MaxHealth * NianIds.Count;
        return CurrentStage switch
        {
            Stage.Briefing => $"<size=75%><color=#ffd54a>{Translator.GetString(IsAnyNian(PlayerControl.LocalPlayer.PlayerId) ? "NianHunt.BriefingNian" : "NianHunt.BriefingHunter")}</color></size>",
            Stage.Hunt => $"<color=#ff3434>{Translator.GetString("NianHunt.HuntHUD").Replace("{0}", remainingNianHealth.ToString()).Replace("{1}", totalNianHealth.ToString())}</color>\n{FormatTime(HuntRemaining)}",
            Stage.Vigil => $"<size=180%><color=#ffd54a>{Mathf.CeilToInt(VigilRemaining)}</color></size>\n{Translator.GetString("NianHunt.VigilHUD")}",
            _ => string.Empty
        };
    }

    public static string GetSuffix(PlayerControl seer, PlayerControl target)
    {
        return string.Empty;
    }

    private static string GetNearestHunterArrows(PlayerControl nian)
    {
        Vector2 position = nian.Pos();
        IEnumerable<PlayerControl> nearestHunters = Main.CachedAlivePlayerControls()
            .Where(hunter => PlayerRoster.Contains(hunter.PlayerId) && !hunter.Data.Disconnected
                && !ChatCommands.Spectators.Contains(hunter.PlayerId))
            .OrderBy(hunter => (hunter.Pos() - position).sqrMagnitude)
            .ThenBy(hunter => hunter.PlayerId)
            .Take(NianTrackingCountOption.GetInt());
        return string.Concat(nearestHunters.Select(hunter => TargetArrow.GetArrows(nian, hunter.PlayerId)));
    }

    public static string GetNameplateText(PlayerControl player, bool includePrivateTracking = false, bool includeBriefing = false)
    {
        string originalName = OriginalNames.GetValueOrDefault(
            player.PlayerId, Main.AllPlayerNames.GetValueOrDefault(player.PlayerId, player.Data.PlayerName));

        if (CurrentStage == Stage.Briefing)
            return includeBriefing
                ? $"{originalName}\n<size=65%><color=#ffd54a>{Translator.GetString(IsAnyNian(player.PlayerId) ? "NianHunt.BriefingNian" : "NianHunt.BriefingHunter")}</color></size>"
                : originalName;

        if (IsAnyNian(player.PlayerId) && player.IsAlive() && CurrentStage == Stage.Hunt)
        {
            int nianHealth = NianHealth.GetValueOrDefault(player.PlayerId, MaxHealth);
            int full = MaxHealth <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(10f * nianHealth / MaxHealth), 0, 10);
            string bar = $"<color=#e52b2b>{new string('■', full)}</color><color=#777777>{new string('■', 10 - full)}</color>";
            string arrows = includePrivateTracking ? GetNearestHunterArrows(player) : string.Empty;
            string tracker = string.IsNullOrEmpty(arrows) ? string.Empty : $"<color=#ffd54a>{arrows}</color> ";
            string movementLock = includePrivateTracking && NianMoveLockRemaining > 0f
                ? $"\n<size=65%><color=#ffd54a>{Translator.GetString("NianHunt.MoveLocked").Replace("{0}", Mathf.CeilToInt(NianMoveLockRemaining).ToString())}</color></size>"
                : string.Empty;
            string rage = RageShields.TryGetValue(player.PlayerId, out int shieldHits)
                ? $"\n<size=70%><color=#ff9933>{Translator.GetString("NianHunt.RageStatus").Replace("{0}", shieldHits.ToString())}</color></size>"
                : string.Empty;
            string itemNotice = includePrivateTracking ? GetNianItemNotice(player.PlayerId) + GetStormReadyText(player.PlayerId) : string.Empty;
            return $"<size=150%><color=#ff2020>{Translator.GetString("NianHunt.NianRole")}</color></size>\n<size=75%>{tracker}{bar} <color=#ffffff>{nianHealth}/{MaxHealth}</color></size>{rage}{movementLock}{itemNotice}";
        }

        if (IsAnyNian(player.PlayerId))
            return originalName;

        string name = originalName;
        if (!HunterHealth.ContainsKey(player.PlayerId)) return name;

        int health = HunterHealth.GetValueOrDefault(player.PlayerId, HunterMaxHealth);
        int hunterFull = HunterMaxHealth <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(8f * health / HunterMaxHealth), 0, 8);
        string hunterBar = $"<color=#65d66e>{new string('■', hunterFull)}</color><color=#777777>{new string('■', 8 - hunterFull)}</color>";
        string vigilTimer = CurrentStage == Stage.Vigil
            ? $"\n<color=#ffd54a>{Translator.GetString("NianHunt.VigilTimer").Replace("{0}", FormatTime(VigilRemaining))}</color>"
            : string.Empty;
        string hunterArrows = includePrivateTracking ? TargetArrow.GetArrows(player, NianIds.ToArray()) : string.Empty;
        string hunterTracker = string.IsNullOrEmpty(hunterArrows) ? string.Empty : $"<color=#ffd54a>{hunterArrows}</color> ";
        string items = includePrivateTracking && CurrentStage == Stage.Hunt && player.IsAlive()
            ? GetItemStatusText(player.PlayerId) : string.Empty;
        return $"{name}\n<size=65%>{hunterTracker}{hunterBar} <color=#ffffff>{health}/{HunterMaxHealth}</color>{vigilTimer}{items}</size>";
    }

    private static string FormatTime(float time)
    {
        int seconds = Mathf.Max(0, Mathf.CeilToInt(time));
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private static void UpdateVanillaNameplates()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (PlayerControl player in Main.EnumeratePlayerControls())
        {
            if (player) player.RpcSetName(GetNameplateText(player));
        }
    }

    private static void UpdateNianNameplate(byte playerId)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        PlayerControl nian = Utils.GetPlayerById(playerId);
        if (!nian) return;
        nian.RpcSetName(GetNameplateText(nian));
        if (nian.IsAlive() && (ItemStatus(playerId) & 56) != 0)
        {
            PrivateNameplates.Remove(playerId);
            SetPrivateNameplate(nian, GetNameplateText(nian, includePrivateTracking: true));
        }
    }

    private static void RestoreAllNames()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach ((byte id, string name) in OriginalNames)
        {
            PlayerControl player = Utils.GetPlayerById(id);
            if (!player) continue;
            player.RpcSetName(name);
            if (OriginalNianOutfits.Remove(id, out NewYearDragonOutfit outfit)) outfit.Apply(player);
        }
    }

    private static void ApplyNianSpeed()
    {
        foreach (byte nianId in NianIds)
        {
            PlayerControl nian = Utils.GetPlayerById(nianId);
            if (!nian) continue;
            ApplyNianSpeed(nian);
        }
    }

    private static void ApplyNianSpeed(PlayerControl nian)
    {
        float speed = RageShields.ContainsKey(nian.PlayerId) ? RageSpeedOption.GetFloat() : NianSpeed;
        Main.AllPlayerSpeed[nian.PlayerId] = NianMoveLockRemaining > 0f || FrozenNians.ContainsKey(nian.PlayerId)
            ? 0f : Main.RealOptionsData.GetFloat(FloatOptionNames.PlayerSpeedMod) * speed;
        nian.MarkDirtySettings();
    }

    private static void SyncModeStatus()
    {
        SyncState();
    }

    public static string GetNameColor(PlayerControl target) => IsNian(target.PlayerId) ? "#ff3030" : "#ffffff";

    public static void ReceiveRPC(MessageReader reader)
    {
        CurrentStage = (Stage)reader.ReadByte();
        NianId = reader.ReadByte();
        NianIds.Clear();
        NianHealth.Clear();
        int nianCount = reader.ReadPackedInt32();
        for (int i = 0; i < nianCount; i++)
        {
            byte nianId = reader.ReadByte();
            NianIds.Add(nianId);
            NianHealth[nianId] = reader.ReadPackedInt32();
        }
        PlayerRoster.Clear();
        PlayerRoster.UnionWith(Main.CachedAllPlayerControls().Where(x => !NianIds.Contains(x.PlayerId) && !ChatCommands.Spectators.Contains(x.PlayerId)).Select(x => x.PlayerId));
        Health = reader.ReadPackedInt32();
        MaxHealth = reader.ReadPackedInt32();
        VigilRemaining = reader.ReadSingle();
        HuntRemaining = reader.ReadSingle();
        NianMoveLockRemaining = reader.ReadSingle();
        BriefingRemaining = reader.ReadSingle();
        // Consume the retired fields to retain the existing RPC layout.
        reader.ReadBoolean();
        int retiredCount = reader.ReadPackedInt32();
        for (int i = 0; i < retiredCount; i++) reader.ReadByte();
        HunterHealth.Clear();
        int hunterCount = reader.ReadPackedInt32();
        for (int i = 0; i < hunterCount; i++)
            HunterHealth[reader.ReadByte()] = reader.ReadPackedInt32();
        RageShields.Clear();
        if (reader.BytesRemaining > 0)
        {
            int rageCount = reader.ReadPackedInt32();
            for (int i = 0; i < rageCount; i++)
                RageShields[reader.ReadByte()] = reader.ReadPackedInt32();
        }
        DamageDealt.Clear();
        if (reader.BytesRemaining > 0)
        {
            int count = reader.ReadPackedInt32();
            for (int i = 0; i < count; i++)
                DamageDealt[reader.ReadByte()] = reader.ReadPackedInt32();
        }
        ReadItemStatuses(reader);
        ReadResultDetails(reader);
    }

    private static void SyncState()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        List<object> data = [
            (byte)CurrentStage, NianId, NianIds.Count
        ];
        foreach (byte nianId in NianIds)
        {
            data.Add(nianId);
            data.Add(NianHealth.GetValueOrDefault(nianId, MaxHealth));
        }
        data.Add(Health);
        data.Add(MaxHealth);
        data.Add(VigilRemaining);
        data.Add(HuntRemaining);
        data.Add(NianMoveLockRemaining);
        data.Add(BriefingRemaining);
        data.Add(false);
        data.Add(0);
        data.Add(HunterHealth.Count);
        foreach ((byte playerId, int health) in HunterHealth)
        {
            data.Add(playerId);
            data.Add(health);
        }
        data.Add(RageShields.Count);
        foreach ((byte playerId, int shieldHits) in RageShields)
        {
            data.Add(playerId);
            data.Add(shieldHits);
        }
        data.Add(DamageDealt.Count);
        foreach ((byte id, int damage) in DamageDealt)
        {
            data.Add(id);
            data.Add(damage);
        }
        WriteItemStatuses(data);
        WriteResultDetails(data);
        Utils.SendRPC(CustomRPC.NianHuntSync, data.ToArray());
    }

    private sealed class Firecracker : CustomNetObject
    {
        private Vector2 Direction;
        public PlayerControl Thrower;
        public byte ThrowerId;
        private float Lifetime;
        public bool Active;
        public bool IsFrozen;
        public bool IsFlashbang { get; }
        public bool Ready { get; private set; }
        protected override bool ConstantlyChangesPosition => Active;

        public Firecracker(Vector2 position, Vector2 direction, PlayerControl thrower, bool ice, bool flashbang)
        {
            IsFlashbang = flashbang;
            Reuse(position, direction, thrower, ice);
            CreateNetObject(flashbang ? FlashbangSprite : "<size=110%><color=#ffcf33>✦</color><color=#ef3434>✦</color>", position,
                onReady: () =>
                {
                    Ready = true;
                    if (!Active) TP(new(50f, 50f));
                });
        }

        public void Reuse(Vector2 position, Vector2 direction, PlayerControl thrower, bool ice)
        {
            TP(position);
            Direction = direction;
            Thrower = thrower;
            ThrowerId = thrower.PlayerId;
            IsFrozen = ice;
            Lifetime = 3f;
            Active = true;
        }

        public void SetInactive()
        {
            Active = false;
            TP(new(50f, 50f));
        }

        protected override void OnFixedUpdate()
        {
            base.OnFixedUpdate();
            if (!Active || !Ready) return;
            Lifetime -= Time.fixedDeltaTime;
            Vector2 next = Position + Direction * Time.fixedDeltaTime * 7f;
            if (Lifetime <= 0f || next.x < MapBounds.X.Left || next.x > MapBounds.X.Right || next.y < MapBounds.Y.Bottom || next.y > MapBounds.Y.Top || PhysicsHelpers.AnythingBetween(Position, next, Constants.ShipOnlyMask, false))
            {
                SetInactive();
                return;
            }
            TP(next);
        }
    }

}

internal sealed class NianHuntPlayer : RoleBase
{
    public static bool On;
    public override bool IsEnable => Options.CurrentGameMode == CustomGameMode.NianHunt;
    public override void SetupCustomOption() { }
    public override void Init() => On = false;
    public override void Add(byte playerId) => On = true;
    public override bool CanUseSabotage(PlayerControl pc) => false;
    public override bool OnVanish(PlayerControl pc)
    {
        NianHunt.OnVanish(pc);
        return false;
    }
}

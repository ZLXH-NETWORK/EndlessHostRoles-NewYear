using System.Collections.Generic;
using System.Linq;
using EHR.Modules;
using UnityEngine;

namespace EHR.Gamemodes;

public static partial class NianHunt
{
    private enum ItemKind { Cake, Ice, Envelope, Lantern, Gatling, Flashbang }

    private const float PickupRadius = 0.6f;
    private const string EnvelopeSprite = "<size=115%><color=#ffc642>▴</color><br><mark=#d71920><color=#f9c84b>◆</color></mark></size>";
    private static OptionItem ItemsEnabledOption;
    private static OptionItem ItemCountOption;
    private static OptionItem ItemIntervalOption;
    private static OptionItem CakeHealOption;
    private static OptionItem IceDurationOption;
    private static OptionItem EnvelopeDurationOption;
    private static OptionItem LanternDurationOption;
    private static OptionItem LanternSpeedOption;
    private static OptionItem FlashbangDurationOption;
    private static readonly Dictionary<ItemKind, OptionItem> ItemSpawnWeights = [];

    private static readonly List<GroundItem> GroundItems = [];
    private static readonly List<Vector2> ItemSpots = [];
    private static readonly Dictionary<SystemTypes, RoomSeal> SealedRooms = [];
    private static readonly Dictionary<byte, Vector2> LastAllowedNianPositions = [];
    private static readonly Dictionary<byte, float> NextBoundaryCorrection = [];
    private static readonly HashSet<byte> HeldIceFirecrackers = [];
    private static readonly HashSet<byte> HeldFlashbangs = [];
    private static readonly HashSet<byte> HeldEnvelopes = [];
    private static readonly Dictionary<byte, float> FrozenNians = [];
    private static readonly Dictionary<byte, float> EnvelopeNoticeUntil = [];
    private static readonly Dictionary<byte, float> CakeNoticeUntil = [];
    private static readonly Dictionary<byte, (float Until, float BaseSpeed)> LanternBoosts = [];
    private static readonly Dictionary<byte, int> DamageDealt = [];
    private static readonly Dictionary<byte, int> HunterKillsByNian = [];
    private static byte FinalBlowHunterId = byte.MaxValue;
    private static readonly Dictionary<byte, byte> SyncedItemStatuses = [];
    // The high bit means storm used for Nian, or a held flashbang for hunters.
    private const int SpecialItemStatus = 128;
    private static float TimeToItemWave;

    private static void SetupItemOptions(TabGroup tab, Color color)
    {
        const CustomGameMode mode = CustomGameMode.NianHunt;
        ItemsEnabledOption = new BooleanOptionItem(86_527_024, "NianHunt.ItemsEnabled", true, tab)
            .SetHeader(true).SetColor(color).SetGameMode(mode);
        ItemCountOption = new IntegerOptionItem(86_527_025, "NianHunt.ItemCount", new(1, 12, 1), 6, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Pieces);
        ItemIntervalOption = new FloatOptionItem(86_527_026, "NianHunt.ItemInterval", new(0.25f, 10f, 0.25f), 1f, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption);
        CakeHealOption = new IntegerOptionItem(86_527_027, "NianHunt.CakeHeal", new(1, 100, 1), 10, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Pieces);
        IceDurationOption = new FloatOptionItem(86_527_028, "NianHunt.IceDuration", new(0.5f, 15f, 0.5f), 3f, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Seconds);
        EnvelopeDurationOption = new IntegerOptionItem(86_527_029, "NianHunt.EnvelopeDuration", new(1, 30, 1), 8, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Seconds);
        LanternDurationOption = new IntegerOptionItem(86_527_030, "NianHunt.LanternDuration", new(1, 30, 1), 8, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Seconds);
        LanternSpeedOption = new FloatOptionItem(86_527_031, "NianHunt.LanternSpeed", new(1f, 2f, 0.05f), 1.25f, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Multiplier);
        FlashbangDurationOption = new FloatOptionItem(86_527_038, "NianHunt.FlashbangDuration", new(0.5f, 15f, 0.5f), 3f, tab)
            .SetGameMode(mode).SetParent(ItemsEnabledOption).SetValueFormat(OptionFormat.Seconds);

        foreach (ItemKind kind in System.Enum.GetValues<ItemKind>())
        {
            ItemSpawnWeights[kind] = new IntegerOptionItem(86_527_039 + (int)kind, $"NianHunt.SpawnWeight.{kind}", new(0, 100, 1), 100, tab)
                .SetGameMode(mode).SetParent(ItemsEnabledOption);
        }
    }

    private static void StartItemWaves()
    {
        if (!ItemsEnabledOption.GetBool() || !ShipStatus.Instance) return;
        if (!Main.LIMap)
            ItemSpots.AddRange(RandomSpawn.SpawnMap.GetSpawnMap().Positions.Values);
        else
            foreach (Vent vent in ShipStatus.Instance.AllVents)
                if (vent && vent.gameObject.activeInHierarchy)
                    ItemSpots.Add((Vector2)vent.transform.position + new Vector2(0f, 0.3636f));
        TimeToItemWave = 0f;
    }

    private static void SpawnItemWave()
    {
        foreach (GroundItem item in GroundItems) item.Retire();
        GroundItems.Clear();

        var weights = ItemSpawnWeights.Select(entry => (Kind: entry.Key, Weight: entry.Value.GetInt())).ToArray();
        int totalWeight = weights.Sum(entry => entry.Weight);
        if (totalWeight == 0) return;

        foreach (Vector2 position in ItemSpots.Distinct().OrderBy(_ => Random.value).Take(ItemCountOption.GetInt()))
        {
            int roll = Random.Range(0, totalWeight);
            foreach ((ItemKind kind, int weight) in weights)
            {
                roll -= weight;
                if (roll >= 0) continue;
                GroundItems.Add(new GroundItem(kind, position));
                break;
            }
        }
    }

    private static void UpdateItems()
    {
        if (!ItemsEnabledOption.GetBool()) return;
        float now = Time.time;

        if (FrozenNians.Count > 0)
            foreach ((byte id, float until) in FrozenNians.ToArray())
            {
                if (now < until) continue;
                FrozenNians.Remove(id);
                PlayerControl nian = Utils.GetPlayerById(id);
                if (nian && nian.IsAlive())
                {
                    ApplyNianSpeed(nian);
                    RefreshNianItemNotice(nian);
                }
            }

        ExpireNianNotices(EnvelopeNoticeUntil, now);
        ExpireNianNotices(CakeNoticeUntil, now);

        if (LanternBoosts.Count > 0)
            foreach ((byte id, var boost) in LanternBoosts.ToArray())
            {
                if (!IsItemParticipant(Utils.GetPlayerById(id))) ClearHunterItems(id);
                else if (now >= boost.Until) RemoveLanternBoost(id);
            }

        if (SealedRooms.Count > 0) UpdateRoomSeals(now);

        TimeToItemWave -= Time.fixedDeltaTime;
        if (TimeToItemWave <= 0f)
        {
            TimeToItemWave = ItemIntervalOption.GetFloat() * 60f;
            SpawnItemWave();
        }

        if (GroundItems.Count == 0) return;
        var players = Main.CachedAlivePlayerControls();
        for (int i = GroundItems.Count - 1; i >= 0; i--)
        {
            GroundItem item = GroundItems[i];
            if (!item.Ready || !item.playerControl) continue;
            foreach (PlayerControl player in players)
            {
                if (!IsItemParticipant(player) || player.inVent || player.onLadder || player.inMovingPlat
                    || !FastVector2.DistanceWithinRange(player.Pos(), item.Position, PickupRadius)
                    || PhysicsHelpers.AnythingBetween(player.Pos(), item.Position, Constants.ShipOnlyMask, false)
                    || !TryPickUpItem(player, item.Kind, now)) continue;
                GroundItems.RemoveAt(i);
                item.Retire();
                break;
            }
        }
    }

    private static bool IsItemParticipant(PlayerControl player) =>
        player && player.Data && !player.Data.Disconnected && player.IsAlive()
        && (NianIds.Contains(player.PlayerId) || PlayerRoster.Contains(player.PlayerId));

    private static bool TryPickUpItem(PlayerControl player, ItemKind kind, float now)
    {
        byte id = player.PlayerId;
        bool isNian = IsNian(id);
        if (isNian && kind != ItemKind.Cake) return false;
        switch (kind)
        {
            case ItemKind.Cake:
                var health = isNian ? NianHealth : HunterHealth;
                int max = isNian ? MaxHealth : HunterMaxHealth;
                int oldHp = health.GetValueOrDefault(id, max);
                if (oldHp >= max) return false;
                int newHp = Mathf.Min(max, oldHp + CakeHealOption.GetInt());
                health[id] = newHp;
                if (isNian)
                {
                    CakeNoticeUntil[id] = now + 2f;
                    UpdateNianNameplate(id);
                }
                else player.RpcSetName(GetNameplateText(player));
                SyncState();
                player.Notify(string.Format(Translator.GetString("NianHunt.ItemCakePicked"), newHp - oldHp));
                return true;
            case ItemKind.Ice:
                if (!HeldIceFirecrackers.Add(id)) return false;
                player.Notify(Translator.GetString("NianHunt.ItemIcePicked"));
                return true;
            case ItemKind.Envelope:
                if (!HeldEnvelopes.Add(id)) return false;
                player.Notify(Translator.GetString("NianHunt.ItemEnvelopePicked"));
                return true;
            case ItemKind.Lantern:
                bool alreadyBoosted = LanternBoosts.TryGetValue(id, out var boost);
                float baseSpeed = alreadyBoosted ? boost.BaseSpeed
                    : StormSlows.TryGetValue(id, out var slow) ? slow.NormalSpeed
                    : Main.AllPlayerSpeed.GetValueOrDefault(id, Main.RealOptionsData.GetFloat(AmongUs.GameOptions.FloatOptionNames.PlayerSpeedMod));
                LanternBoosts[id] = (now + LanternDurationOption.GetInt(), baseSpeed);
                ApplyHunterItemSpeed(id, baseSpeed);
                player.Notify(Translator.GetString("NianHunt.ItemLanternPicked"));
                return true;
            case ItemKind.Gatling:
                if (!HeldGatlings.Add(id)) return false;
                player.Notify(Translator.GetString("NianHunt.ItemGatlingPicked"));
                return true;
            case ItemKind.Flashbang:
                if (!HeldFlashbangs.Add(id)) return false;
                player.Notify(Translator.GetString("NianHunt.ItemFlashbangPicked"));
                SyncState();
                return true;
            default:
                return false;
        }
    }

    private static void FreezeNian(PlayerControl nian)
    {
        byte id = nian.PlayerId;
        FrozenNians[id] = Mathf.Max(FrozenNians.GetValueOrDefault(id), Time.time + IceDurationOption.GetFloat());
        ApplyNianSpeed(nian);
    }

    private static bool TryPlaceEnvelope(PlayerControl hunter)
    {
        Vector2 position = hunter.Pos();
        PlainShipRoom room = null;
        foreach (PlainShipRoom candidate in ShipStatus.Instance.AllRooms)
        {
            if (!candidate || candidate.RoomId is SystemTypes.Hallway or SystemTypes.Outside
                || !candidate.roomArea || !candidate.roomArea.OverlapPoint(position)) continue;
            room = candidate;
            break;
        }
        if (!room || SealedRooms.ContainsKey(room.RoomId))
        {
            hunter.Notify(Translator.GetString("NianHunt.ItemEnvelopeInvalid"));
            return false;
        }

        foreach (byte id in NianIds)
        {
            PlayerControl nian = Utils.GetPlayerById(id);
            if (IsItemParticipant(nian)) LastAllowedNianPositions.TryAdd(id, nian.Pos());
        }
        HeldEnvelopes.Remove(hunter.PlayerId);
        var seal = new RoomSeal(room.roomArea, position, Time.time + EnvelopeDurationOption.GetInt());
        SealedRooms.Add(room.RoomId, seal);
        foreach (byte id in NianIds)
        {
            PlayerControl nian = Utils.GetPlayerById(id);
            if (IsItemParticipant(nian) && seal.Area.OverlapPoint(nian.Pos()))
                MarkEnvelopeNotice(nian, seal.Until);
        }
        hunter.Notify(Translator.GetString("NianHunt.ItemEnvelopePlaced"));
        return true;
    }

    private static void UpdateRoomSeals(float now)
    {
        foreach ((SystemTypes id, RoomSeal seal) in SealedRooms.ToArray())
        {
            if (now < seal.Until && seal.Area) continue;
            SealedRooms.Remove(id);
            seal.Retire();
        }
        if (SealedRooms.Count == 0)
        {
            LastAllowedNianPositions.Clear();
            NextBoundaryCorrection.Clear();
            return;
        }
        foreach (byte id in NianIds)
        {
            PlayerControl nian = Utils.GetPlayerById(id);
            if (!IsItemParticipant(nian)) continue;
            Vector2 current = nian.Pos();
            RoomSeal crossed = GetCrossedSeal(id, current);
            if (crossed == null)
            {
                LastAllowedNianPositions[id] = current;
                continue;
            }
            MarkEnvelopeNotice(nian, Mathf.Min(crossed.Until, now + 1.5f));
            if (nian.onLadder || nian.inMovingPlat || nian.inVent || now < NextBoundaryCorrection.GetValueOrDefault(id)) continue;
            NextBoundaryCorrection[id] = now + 0.2f;
            nian.TP(LastAllowedNianPositions[id], noCheckState: true, log: false);
        }
    }

    private static bool CrossesSeal(byte id, Vector2 current) => GetCrossedSeal(id, current) != null;

    private static RoomSeal GetCrossedSeal(byte id, Vector2 current)
    {
        if (SealedRooms.Count == 0) return null;
        if (!LastAllowedNianPositions.TryGetValue(id, out Vector2 last) || (current - last).sqrMagnitude < 0.000001f) return null;
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(last, current) / 0.3f), 1, 24);
        foreach (RoomSeal seal in SealedRooms.Values)
        {
            if (!seal.Area) continue;
            bool startedInside = seal.Area.OverlapPoint(last);
            for (int step = 1; step <= steps; step++)
                if (seal.Area.OverlapPoint(Vector2.Lerp(last, current, (float)step / steps)) != startedInside)
                    return seal;
        }
        return null;
    }

    private static void MarkEnvelopeNotice(PlayerControl nian, float until)
    {
        byte id = nian.PlayerId;
        bool first = !EnvelopeNoticeUntil.TryGetValue(id, out float previous);
        EnvelopeNoticeUntil[id] = Mathf.Max(previous, until);
        if (first) RefreshNianItemNotice(nian);
    }

    private static void RefreshNianItemNotice(PlayerControl nian)
    {
        SyncState();
        SetPrivateNameplate(nian, GetNameplateText(nian, includePrivateTracking: true));
    }

    private static void ExpireNianNotices(Dictionary<byte, float> notices, float now)
    {
        if (notices.Count == 0) return;
        foreach ((byte id, float until) in notices.ToArray())
        {
            if (now < until) continue;
            notices.Remove(id);
            PlayerControl nian = Utils.GetPlayerById(id);
            if (nian && nian.IsAlive()) RefreshNianItemNotice(nian);
        }
    }

    private static void RemoveLanternBoost(byte id)
    {
        if (!LanternBoosts.Remove(id, out var boost)) return;
        ApplyHunterItemSpeed(id, boost.BaseSpeed);
    }

    private static void ClearHunterItems(byte id)
    {
        HeldIceFirecrackers.Remove(id);
        HeldFlashbangs.Remove(id);
        HeldEnvelopes.Remove(id);
        HeldGatlings.Remove(id);
        ActiveBursts.Remove(id);
        RemoveLanternBoost(id);
        RemoveStormSlow(id);
        ClearReducedVision(id);
    }

    private static void ResetItems()
    {
        ResetStormEffects();
        if (AmongUsClient.Instance.AmHost)
        {
            foreach (GroundItem item in GroundItems) item.Retire();
            foreach (RoomSeal seal in SealedRooms.Values) seal.Retire();
            foreach (byte id in LanternBoosts.Keys.ToArray()) RemoveLanternBoost(id);
        }
        GroundItems.Clear();
        ItemSpots.Clear();
        SealedRooms.Clear();
        LastAllowedNianPositions.Clear();
        NextBoundaryCorrection.Clear();
        HeldIceFirecrackers.Clear();
        HeldFlashbangs.Clear();
        HeldEnvelopes.Clear();
        FrozenNians.Clear();
        EnvelopeNoticeUntil.Clear();
        CakeNoticeUntil.Clear();
        LanternBoosts.Clear();
        SyncedItemStatuses.Clear();
        TimeToItemWave = 0f;
    }

    private static void FinalizeRoundItems()
    {
        ResetItems();
        SyncState();
    }

    private static void RecordDamage(byte id, int amount)
    {
        if (amount > 0 && DamageDealt.TryGetValue(id, out int total)) DamageDealt[id] = total + amount;
    }

    private static byte ItemStatus(byte id) => (byte)((HeldIceFirecrackers.Contains(id) ? 1 : 0)
        | (HeldEnvelopes.Contains(id) ? 2 : 0) | (LanternBoosts.ContainsKey(id) ? 4 : 0)
        | (FrozenNians.ContainsKey(id) ? 8 : 0) | (EnvelopeNoticeUntil.ContainsKey(id) ? 16 : 0)
        | (CakeNoticeUntil.ContainsKey(id) ? 32 : 0) | (HeldGatlings.Contains(id) ? 64 : 0)
        | (StormUsed.Contains(id) || HeldFlashbangs.Contains(id) ? SpecialItemStatus : 0));

    private static void WriteItemStatuses(List<object> data)
    {
        int countIndex = data.Count;
        data.Add(0);
        int count = 0;
        foreach (byte id in PlayerRoster.Concat(NianIds))
        {
            byte status = ItemStatus(id);
            if (status == 0) continue;
            data.Add(id);
            data.Add(status);
            count++;
        }
        data[countIndex] = count;
    }

    private static void ReadItemStatuses(Hazel.MessageReader reader)
    {
        SyncedItemStatuses.Clear();
        if (reader.BytesRemaining <= 0) return;
        int count = reader.ReadPackedInt32();
        for (int i = 0; i < count; i++)
            SyncedItemStatuses[reader.ReadByte()] = reader.ReadByte();
    }

    private static string GetItemStatusText(byte id)
    {
        byte status = AmongUsClient.Instance.AmHost ? ItemStatus(id) : SyncedItemStatuses.GetValueOrDefault(id);
        if (status == 0) return string.Empty;
        List<string> items = [];
        if ((status & 1) != 0) items.Add(Translator.GetString("NianHunt.ItemIceLabel"));
        if ((status & 2) != 0) items.Add(Translator.GetString("NianHunt.ItemEnvelopeLabel"));
        if ((status & 4) != 0) items.Add(Translator.GetString("NianHunt.ItemLanternLabel"));
        if ((status & 64) != 0) items.Add(Translator.GetString("NianHunt.ItemGatlingLabel"));
        if ((status & SpecialItemStatus) != 0) items.Add(Translator.GetString("NianHunt.ItemFlashbangLabel"));
        return $"\n<color=#ffce67>{string.Join(" · ", items)}</color>";
    }

    private static string GetNianItemNotice(byte id)
    {
        byte status = AmongUsClient.Instance.AmHost ? ItemStatus(id) : SyncedItemStatuses.GetValueOrDefault(id);
        string frozen = (status & 8) != 0 ? $"\n<size=70%><color=#71ddff>{Translator.GetString("NianHunt.ItemNianFrozen")}</color></size>" : string.Empty;
        string bound = (status & 16) != 0 ? $"\n<size=70%><color=#ffce67>{Translator.GetString("NianHunt.ItemNianBound")}</color></size>" : string.Empty;
        string healed = (status & 32) != 0 ? $"\n<size=70%><color=#78e493>{Translator.GetString("NianHunt.ItemNianHealed")}</color></size>" : string.Empty;
        return frozen + bound + healed;
    }

    private static void WriteResultDetails(List<object> data)
    {
        data.Add(FinalBlowHunterId);
        data.Add(HunterKillsByNian.Count);
        foreach ((byte id, int kills) in HunterKillsByNian)
        {
            data.Add(id);
            data.Add(kills);
        }
    }

    private static void ReadResultDetails(Hazel.MessageReader reader)
    {
        FinalBlowHunterId = byte.MaxValue;
        HunterKillsByNian.Clear();
        if (reader.BytesRemaining <= 0) return;
        FinalBlowHunterId = reader.ReadByte();
        int count = reader.ReadPackedInt32();
        for (int i = 0; i < count; i++)
            HunterKillsByNian[reader.ReadByte()] = reader.ReadPackedInt32();
    }

    public static string DamageSummary()
    {
        var nians = DamageDealt.Where(entry => NianIds.Contains(entry.Key)).OrderByDescending(entry => entry.Value)
            .ThenByDescending(entry => HunterKillsByNian.GetValueOrDefault(entry.Key)).ThenBy(entry => entry.Key).ToArray();
        var hunters = DamageDealt.Where(entry => !NianIds.Contains(entry.Key)).OrderByDescending(entry => entry.Value)
            .ThenBy(entry => entry.Key).ToArray();
        if (nians.Length == 0 && hunters.Length == 0) return string.Empty;

        string Name(byte id)
        {
            string name = OriginalNames.GetValueOrDefault(id) ?? Main.AllPlayerNames.GetValueOrDefault(id, id.ToString());
            return name.RemoveHtmlTags().Replace('\n', ' ').Replace('\r', ' ');
        }

        string Format(string key, params object[] values) => string.Format(Translator.GetString($"NianHunt.{key}"), values);
        List<string> lines = [];
        bool nianWon = CustomWinnerHolder.WinnerIds.Overlaps(NianIds);
        bool huntersWon = !nianWon && CustomWinnerHolder.WinnerIds.Count > 0;
        if (nianWon)
        {
            lines.Add(Format("SummaryNianWin"));
            if (nians.Length > 0) lines.Add($"<color=#ffd54a>{Format("SummaryBestNian", Name(nians[0].Key))}</color>");
        }
        else if (huntersWon)
        {
            lines.Add(Format("SummaryHuntersWin"));
            lines.Add(Format("SummaryFinalBlow", FinalBlowHunterId != byte.MaxValue
                ? Name(FinalBlowHunterId) : Format("SummaryNoPlayer")));
            if (hunters.Length > 0) lines.Add($"<color=#ffd54a>{Format("DamageMvp", Name(hunters[0].Key))}</color>");
        }

        if (!nianWon) AddHunters();
        AddNians();
        if (nianWon) AddHunters();
        return string.Join("\n", lines);

        void AddNians()
        {
            lines.Add(Format("SummaryNianTeam"));
            foreach ((byte id, int damage) in nians)
                lines.Add(Format("SummaryNianDamage", Name(id), damage, HunterKillsByNian.GetValueOrDefault(id)));
        }

        void AddHunters()
        {
            lines.Add(Format("SummaryHunterTeam"));
            foreach ((byte id, int damage) in hunters)
                lines.Add(Format("SummaryHunterDamage", Name(id), damage));
        }
    }

    private abstract class ItemVisual : CustomNetObject
    {
        private bool Retired;
        public bool Ready { get; private set; }

        protected void Spawn(string sprite, Vector2 position) =>
            CreateNetObject(sprite, position, stillNeeded: () => !Retired && CurrentStage == Stage.Hunt, onReady: () => Ready = true);

        public void Retire()
        {
            Retired = true;
            Despawn(canPool: false);
        }

        // The mode owns the item's lifetime and does not respawn it after meetings.
        public override void OnMeeting() { }
    }

    private sealed class GroundItem : ItemVisual
    {
        public readonly ItemKind Kind;

        public GroundItem(ItemKind kind, Vector2 position)
        {
            Kind = kind;
            string sprite = kind switch
            {
                ItemKind.Cake => "<size=115%><mark=#ad6935><color=#fff0ca>▰</color></mark></size>",
                ItemKind.Ice => "<size=115%><color=#71ddff>✦</color></size>",
                ItemKind.Envelope => EnvelopeSprite,
                ItemKind.Gatling => "<size=115%><color=#ffc864>✦✦✦</color></size>",
                ItemKind.Flashbang => FlashbangSprite,
                _ => "<size=115%><mark=#ee4427><color=#ffd158>●</color></mark></size>"
            };
            Spawn(sprite, position);
        }
    }

    private sealed class RoomSeal : ItemVisual
    {
        public readonly Collider2D Area;
        public readonly float Until;

        public RoomSeal(Collider2D area, Vector2 position, float until)
        {
            Area = area;
            Until = until;
            Spawn(EnvelopeSprite, position);
        }
    }
}

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Saves;
using BaseLib.Patches.Saves;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Saves.Runs;
namespace ShoujoKageki.Core.Runtime.Modules.Shine.Saves;

public sealed class CorePlayerSave : ICoreModule, IPlayerStateEvents
{
    private sealed class CardConverter : JsonConverter<SerializableCard>
    {
        public override SerializableCard Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var card = document.RootElement;
            // Historical extra_fields used reflection serialization, including object-form ModelId.
            return card.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Object
                ? JsonSerializer.Deserialize<SerializableCard>(card.GetRawText())!
                : JsonSerializer.Deserialize(card.GetRawText(), JsonSerializationUtility.GetTypeInfo<SerializableCard>())!;
        }
        public override void Write(Utf8JsonWriter writer, SerializableCard card, JsonSerializerOptions options)
            => JsonSerializer.Serialize(writer, card, JsonSerializationUtility.GetTypeInfo<SerializableCard>());
    }
    private static readonly JsonSerializerOptions Options = new() { Converters = { new CardConverter() } };
    internal const string SaveId = "ShoujoKagekiAijoCore.player-state@1";
    private sealed record Snapshot(int Format, List<SerializableCard> Cards, CoreRunRules Rules,
        List<string>? Lifecycles = null, long? ArchiveSequence = null);
    private static readonly ConditionalWeakTable<SerializablePlayer, Snapshot> DiskFallback = new();
    private static readonly ConditionalWeakTable<Player, object> Applied = new();
    private static CorePlayerSave _instance = null!;
    public event Action<Player>? Restored;
    public string Id => "player-save";
    public int Order => -450;
    public void Initialize(CoreContext context)
    {
        _instance = this;
        context.Services.Add<IPlayerStateEvents>(this);
    }

    internal static void RegisterSave()
    {
        if (!ExtendedSaveTypes.RegisterSavedValue<Player, string>(SaveId, Capture, Restore,
                (json, writer) => writer.WriteString(json), ReadNetwork))
            throw new InvalidOperationException("BaseLib did not register the Core player save value.");
    }
    private static string Capture(Player player) => JsonSerializer.Serialize(new Snapshot(1,
        ShineArchive.Snapshots(player).ToList(), ShineArchive.GetRules(player) with { NetworkFingerprint = RuntimeEntry.Fingerprint },
        ShineArchive.LifecycleIds(player).ToList(), ShineArchive.Sequence(player)), Options);
    private static Snapshot Decode(string json)
    {
        var state = JsonSerializer.Deserialize<Snapshot>(json, Options) ?? throw new InvalidDataException("Missing Core player state.");
        if (state.Format != 1 || state.Cards == null || state.Rules == null) throw new InvalidDataException("Unsupported Core player state.");
        ValidateRules(state.Rules);
        return state;
    }
    private static void ValidateRules(CoreRunRules rules)
    {
        if (rules.RulesetId != V1.Shine.RulesetId && rules.RulesetId != ShineArchive.LegacyRulesetId)
            throw new InvalidDataException($"Unsupported saved Core rules {rules.RulesetId}.");
    }
    private static string ReadNetwork(PacketReader reader)
    {
        var json = reader.ReadString();
        if (Decode(json).Rules.NetworkFingerprint != RuntimeEntry.Fingerprint)
            throw new InvalidDataException("Core network fingerprint differs from the host.");
        return json;
    }
    private static void Restore(Player player, string? json)
    {
        if (json == null) return;
        Apply(player, Decode(json)); Applied.GetOrCreateValue(player);
    }
    private static void Apply(Player player, Snapshot state)
    {
        ValidateRules(state.Rules);
        ShineArchive.SetRules(player, state.Rules);
        ShineArchive.Restore(player, state.Cards, state.Lifecycles, state.ArchiveSequence);
    }
    internal const string SaveDictionary = "save_dict_String";

    internal static string? GetSerializedSnapshot(SerializablePlayer player)
        => ExtendedSaveHandlers<Player, SerializablePlayer>.ExtendedData[player].DictForType<string>().GetValueOrDefault(SaveId);

    internal static void BindDiskSnapshot(SerializablePlayer player, JsonElement rawPlayer)
    {
        var values = ExtendedSaveHandlers<Player, SerializablePlayer>.ExtendedData[player].DictForType<string>();
        if (values.ContainsKey(SaveId)) return;
        JsonElement extra = default;
        if (rawPlayer.ValueKind == JsonValueKind.Object)
        {
            if (rawPlayer.TryGetProperty(SaveDictionary, out var saves) && saves.ValueKind == JsonValueKind.Object
                && saves.TryGetProperty(SaveId, out var snapshot) && snapshot.ValueKind == JsonValueKind.String)
            {
                var json = snapshot.GetString()!;
                DiskFallback.AddOrUpdate(player, Decode(json));
                values[SaveId] = json;
                return;
            }
            rawPlayer.TryGetProperty("extra_fields", out extra);
        }
        bool hasLegacy = extra.ValueKind == JsonValueKind.Object && extra.TryGetProperty("karen_player_disposed_pile", out _);
        var cards = new List<SerializableCard>();
        CoreRunRules rules = new(hasLegacy ? ShineArchive.LegacyRulesetId : V1.Shine.RulesetId,
            hasLegacy ? CombatCardGainRelicMode.Enabled : CombatCardGainRelicMode.ShoujoOnly, "");
        if (extra.ValueKind == JsonValueKind.Object)
        {
            if ((extra.TryGetProperty("core_player_disposed_pile", out var archive) || extra.TryGetProperty("karen_player_disposed_pile", out archive)) && archive.ValueKind != JsonValueKind.Null)
                cards = JsonSerializer.Deserialize<List<SerializableCard>>(archive.GetRawText(), Options) ?? [];
            if (extra.TryGetProperty("core_rules", out var savedRules) && savedRules.ValueKind != JsonValueKind.Null)
                rules = JsonSerializer.Deserialize<CoreRunRules>(savedRules.GetRawText()) ?? rules;
        }
        ValidateRules(rules);
        var migrated = new Snapshot(1, cards, rules with { NetworkFingerprint = RuntimeEntry.Fingerprint });
        DiskFallback.AddOrUpdate(player, migrated);
        // Canonicalized saves can be sent directly, before constructing a Player.
        values[SaveId] = JsonSerializer.Serialize(migrated, Options);
    }
    [HarmonyPatch(typeof(Player), nameof(Player.FromSerializable))]
    private static class RestoreDiskFallback
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(SerializablePlayer save, Player __result)
        {
            if (!Applied.TryGetValue(__result, out _) && DiskFallback.TryGetValue(save, out var snapshot)) Apply(__result, snapshot);
            ShineService.ObserveRestoredDeck(__result, save, "load");
            _instance.Restored?.Invoke(__result);
        }
    }
    [HarmonyPatch(typeof(Player), nameof(Player.SyncWithSerializedPlayer))]
    private static class Sync
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(Player __instance, SerializablePlayer player)
        {
            Applied.Remove(__instance);
            ExtendedSaveHandlers<Player, SerializablePlayer>.Load(player, __instance);
            if (!Applied.TryGetValue(__instance, out _) && DiskFallback.TryGetValue(player, out var snapshot)) Apply(__instance, snapshot);
            ShineService.ObserveRestoredDeck(__instance, player, "sync");
            _instance.Restored?.Invoke(__instance);
        }
    }
}

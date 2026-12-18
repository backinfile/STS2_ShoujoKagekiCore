using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using ShoujoKageki.Core.V1;

namespace ShoujoKageki.Core.Runtime.Modules.Shine;

public sealed record CoreRunRules(string RulesetId, CombatCardGainRelicMode RelicMode, string NetworkFingerprint)
{
    public CombatCardGainRelicMode? BookOfFiveRingsPatch { get; init; }
    public CombatCardGainRelicMode? LuckyFyshPatch { get; init; }
}
public static class ShineArchive
{
    public const string LegacyRulesetId = "karen-shine@legacy-1";
    private sealed class Archive
    {
        public readonly List<SerializableCard> Cards = [];
        public readonly List<string> Lifecycles = [];
        public long Sequence;
        public CoreRunRules Rules = new(V1.Shine.RulesetId, CoreApi.Configuration.Current.CombatCardGainRelicMode, RuntimeEntry.Fingerprint)
        {
            BookOfFiveRingsPatch = CoreApi.Configuration.Current.BookOfFiveRingsPatch,
            LuckyFyshPatch = CoreApi.Configuration.Current.LuckyFyshPatch
        };
    }
    public static event Action<Player>? Changed;
    private static readonly ConditionalWeakTable<Player, Archive> Data = new();
    private static Archive For(Player player) => Data.GetOrCreateValue(player);
    public static CoreRunRules GetRules(Player player) => For(player).Rules;
    public static void SetRules(Player player, CoreRunRules rules) => For(player).Rules = rules;
    internal static int Count(Player player) => For(player).Cards.Count;
    internal static int? KnownCount(Player player) => Data.TryGetValue(player, out var archive) ? archive.Cards.Count : null;
    public static IReadOnlyList<SerializableCard> Snapshots(Player player) => Array.AsReadOnly(For(player).Cards.ToArray());
    public static IReadOnlyList<CardModel> Models(Player player) => Snapshots(player).Select(save => ArchivedModel(player, save)).ToArray();
    private static CardModel ArchivedModel(Player player, SerializableCard save)
    {
        using var scope = ShineService.AllowSnapshotCopy();
        var card = CardModel.FromSerializable(save);
        card.Owner = player;
        ShineService.Instance.MarkArchived(card);
        return card;
    }
    internal static IReadOnlyList<string> LifecycleIds(Player player) => For(player).Lifecycles.ToArray();
    internal static long Sequence(Player player) => For(player).Sequence;

    public static void Restore(Player player, IEnumerable<SerializableCard> snapshots)
        => Restore(player, snapshots, null, null);

    internal static void Restore(Player player, IEnumerable<SerializableCard> snapshots,
        IReadOnlyList<string>? lifecycles, long? sequence)
    {
        var restored = snapshots.Select(save => ArchivedModel(player, save).ToSerializable()).ToArray();
        var last = sequence ?? restored.Length;
        var ids = lifecycles ?? restored.Select((_, i) => $"{player.NetId}:{i + 1}").ToArray();
        if (ids.Count != restored.Length || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count ||
            last < restored.Length || ids.Any(id => string.IsNullOrEmpty(id) ||
                id.LastIndexOf(':') < 0 || !long.TryParse(id.AsSpan(id.LastIndexOf(':') + 1), out var number) ||
                number <= 0 || number > last))
            throw new InvalidDataException("Invalid Shine archive lifecycle data.");

        var archive = For(player);
        archive.Cards.Clear();
        archive.Cards.AddRange(restored);
        archive.Lifecycles.Clear();
        archive.Lifecycles.AddRange(ids);
        archive.Sequence = last;
        Changed?.Invoke(player);
    }
    internal static string MoveFromDeck(Player player, CardModel card)
    {
        var archive = For(player);
        var save = card.ToSerializable();
        var lifecycle = $"{player.NetId}:{checked(++archive.Sequence)}";
        archive.Cards.Add(save);
        archive.Lifecycles.Add(lifecycle);
        // Observers must see the archived card already gone from the permanent deck.
        card.RemoveFromState();
        Changed?.Invoke(player);
        return lifecycle;
    }
    internal static IReadOnlyList<DepletedCard> Entries(Player player)
    {
        var archive = For(player);
        return Models(player).Select((card, i) => new DepletedCard(card.Id.ToString(), card.CurrentUpgradeLevel,
            CoreApi.Get<IShineService>().GetState(card)?.Maximum ?? 0, archive.Lifecycles[i])).ToArray();
    }
    internal static bool TryRemove(Player player, DepletedCard entry)
    {
        var archive = For(player);
        int index = archive.Lifecycles.IndexOf(entry.LifecycleId);
        if (index < 0) return false;
        archive.Cards.RemoveAt(index);
        archive.Lifecycles.RemoveAt(index);
        Changed?.Invoke(player);
        return true;
    }

    internal static CardModel Reacquire(Player player, DepletedCard entry)
    {
        var archive = For(player);
        var index = archive.Lifecycles.IndexOf(entry.LifecycleId);
        if (index < 0) throw new ArgumentException("The depleted card is not in this player's archive.", nameof(entry));
        using var scope = ShineService.AllowSnapshotCopy();
        var card = CardModel.FromSerializable(archive.Cards[index]);
        card.Owner = player;
        ShineService.Instance.ResetLifecycle(card);
        return card;
    }
}

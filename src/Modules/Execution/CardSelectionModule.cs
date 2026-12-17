using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;

namespace ShoujoKageki.Core.Runtime.Modules.Execution;

/// <summary>Native selection and synchronization with invocation-local presentation and cleanup.</summary>
public sealed class CardSelectionModule : ICoreModule, ICardSelection, ICardOptions, ICardPicking, IHandCardPicking, IFilteredHandCardPicking
{
    private static readonly AsyncLocal<LocString?> Title = new();
    public string Id => "card-selection";
    public int Order => -300;
    public void Initialize(CoreContext context)
    {
        context.Services.Add<ICardSelection>(this);
        context.Services.Add<ICardOptions>(this);
        context.Services.Add<ICardPicking>(this);
        context.Services.Add<IHandCardPicking>(this);
        context.Services.Add<IFilteredHandCardPicking>(this);
    }
    private static void ValidateRequest(PlayerChoiceContext context, Player player, CardPickRequest request)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Prompt);
        if (request.Minimum < 0 || request.Maximum < request.Minimum)
            throw new ArgumentOutOfRangeException(nameof(request));
    }
    private static void ValidateSelection(CardModel[] result, Player player, int minimum, int maximum)
    {
        // Native combat selection returns empty when the final hit ends combat.
        if (result.Length == 0 && player.PlayerCombatState != null &&
            (CombatManager.Instance.IsOverOrEnding || player.Creature.IsDead)) return;
        if (result.Length > maximum || result.Length < minimum || result.Distinct().Count() != result.Length)
            throw new InvalidOperationException("The selected cards do not match the offered selection.");
    }
    public Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player, CardPickRequest request)
        => PickFromHand(context, player, request, null);

    public async Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player,
        CardPickRequest request, Func<CardModel, bool>? filter)
    {
        ValidateRequest(context, player, request);
        var hand = player.PlayerCombatState?.Hand;
        if (hand == null || request.Maximum == 0) return [];
        var preferences = new CardSelectorPrefs(request.Prompt, request.Minimum, request.Maximum)
        {
            // Let FromHand take all matches when the minimum cannot be exceeded.
            // Otherwise a range can open a prompt with too few cards to confirm.
            RequireManualConfirmation = request.Minimum == 0
        };
        await using var choice = new ScopedChoiceContext(context);
        var result = (await CardSelectCmd.FromHand(choice, player, preferences, filter, request.Source!)).ToArray();
        // Native selection returns all matches when fewer than the minimum are available.
        int minimum = request.Minimum;
        if (result.Length < minimum)
            minimum = Math.Min(minimum, filter == null ? hand.Cards.Count : hand.Cards.Count(filter));
        ValidateSelection(result, player, minimum, request.Maximum);
        return result.Where(card => !card.HasBeenRemovedFromState && card.Owner == player &&
            ReferenceEquals(card.Pile, hand) && (filter == null || filter(card))).ToArray();
    }
    public async Task<IReadOnlyList<CardModel>> Pick(PlayerChoiceContext context, Player player,
        IEnumerable<CardModel> candidates, CardPickRequest request)
    {
        ValidateRequest(context, player, request);
        ArgumentNullException.ThrowIfNull(candidates);
        var cards = candidates.Distinct().ToArray();
        int maximum = Math.Min(request.Maximum, cards.Length);
        if (maximum == 0) return [];
        var piles = cards.ToDictionary(card => card, card => card.Pile);
        var preferences = new CardSelectorPrefs(request.Prompt, Math.Min(request.Minimum, maximum), maximum);
        await using var choice = new ScopedChoiceContext(context);
        var selected = request.PreferHand && cards.All(card => card.Pile?.Type == MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand && card.Owner == player)
            ? await CardSelectCmd.FromHand(choice, player, preferences, cards.Contains, request.Source!)
            : await CardSelectCmd.FromSimpleGrid(choice, cards, player, preferences);
        var result = selected.ToArray();
        ValidateSelection(result, player, preferences.MinSelect, preferences.MaxSelect);
        if (result.Any(card => !piles.ContainsKey(card)))
            throw new InvalidOperationException("The selected cards do not match the offered selection.");
        return result.Where(card => !card.HasBeenRemovedFromState && ReferenceEquals(card.Pile, piles[card])).ToArray();
    }
    public CardModel Create(CardModel canonical, Player owner, bool upgrade = false)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        ArgumentNullException.ThrowIfNull(owner);
        var option = CoreApi.Get<ICardSnapshots>().Capture(canonical);
        CardModelApi.AssignRecipient(option, owner);
        if (upgrade && option.IsUpgradable) CardCmd.Upgrade(option);
        return option;
    }
    Task<CardModel?> ICardOptions.Choose(PlayerChoiceContext context, IReadOnlyList<CardModel> cards,
        Player player, bool canSkip, LocString? title)
        => ChooseCore(context, cards, player, canSkip, title);

    public Task<CardModel?> Choose(PlayerChoiceContext context, IReadOnlyList<CardModel> cards,
        Player player, bool canSkip, LocString? title)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(player);
        if (cards.Count > 3) throw new ArgumentException("At most three choices are supported.", nameof(cards));
        if (cards.Count == 0) return Task.FromResult<CardModel?>(null);
        return ChooseCore(context, cards, player, canSkip, title);
    }
    private static async Task<CardModel?> ChooseCore(PlayerChoiceContext context, IReadOnlyList<CardModel> cards,
        Player player, bool canSkip, LocString? title)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(player);
        if (cards.Count == 0) return null;
        var previous = Title.Value;
        Title.Value = title;
        try
        {
            await using var choice = new ScopedChoiceContext(context);
            CardModel? selected;
            if (cards.Count <= 3)
                selected = await CardSelectCmd.FromChooseACardScreen(choice, cards, player, canSkip);
            else
            {
                var preferences = new CardSelectorPrefs(title ?? new LocString("gameplay_ui", "CORE_SELECT_OPTION"), canSkip ? 0 : 1, 1);
                selected = (await CardSelectCmd.FromSimpleGrid(choice, cards, player, preferences)).SingleOrDefault();
            }
            if (selected != null && !cards.Contains(selected))
                throw new InvalidOperationException("The selected card is not one of the offered choices.");
            if (selected == null && !canSkip)
                throw new InvalidOperationException("A required card choice returned no selection.");
            return selected;
        }
        finally { Title.Value = previous; }
    }
    [HarmonyPatch(typeof(NChooseACardSelectionScreen), "_Ready")]
    private static class ChoiceTitle
    {
        private static void Postfix(NCommonBanner ____banner)
        {
            if (Title.Value is { } title) ____banner.label.SetTextAutoSize(title.GetFormattedText());
        }
    }
}

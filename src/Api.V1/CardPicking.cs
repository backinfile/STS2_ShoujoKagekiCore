using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace ShoujoKageki.Core.V1;

public sealed record CardPickRequest
{
    public required LocString Prompt { get; init; }
    public int Minimum { get; init; } = 1;
    public int Maximum { get; init; } = 1;
    public AbstractModel? Source { get; init; }
    public bool PreferHand { get; init; } = true;
}
public interface ICardPicking
{
    Task<IReadOnlyList<CardModel>> Pick(PlayerChoiceContext context, Player player,
        IEnumerable<CardModel> candidates, CardPickRequest request);
}
public interface IHandCardPicking
{
    Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player, CardPickRequest request);
}
public interface IFilteredHandCardPicking
{
    Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player, CardPickRequest request,
        Func<CardModel, bool>? filter);
}
public static class CardPicking
{
    public static Task<IReadOnlyList<CardModel>> Pick(PlayerChoiceContext context, Player player,
        IEnumerable<CardModel> candidates, CardPickRequest request)
        => CoreApi.Get<ICardPicking>().Pick(context, player, candidates, request);

    /// <summary>Select from the player's current hand, including cards added while awaiting the choice.</summary>
    public static Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player, CardPickRequest request)
        => CoreApi.Get<IHandCardPicking>().PickFromHand(context, player, request);

    /// <summary>The native selector evaluates the filter against the current hand. It must be side-effect free.</summary>
    public static Task<IReadOnlyList<CardModel>> PickFromHand(PlayerChoiceContext context, Player player,
        CardPickRequest request, Func<CardModel, bool>? filter)
        => CoreApi.Get<IFilteredHandCardPicking>().PickFromHand(context, player, request, filter);
}

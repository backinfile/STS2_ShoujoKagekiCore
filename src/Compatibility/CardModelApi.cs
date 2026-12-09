using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace ShoujoKageki.Core.Runtime;

internal static class CardModelApi
{
    internal static void UpgradeForPreview(CardModel card) => PreviewUpgrade.Apply(card);

    private static class PreviewUpgrade
    {
        internal static readonly Action<CardModel> Apply = BindUpgrade();
    }

    private static Action<CardModel> BindUpgrade()
    {
        var current = AccessTools.DeclaredMethod(typeof(CardModel), nameof(CardModel.UpgradeInternal), [typeof(bool)]);
        if (current != null)
        {
            var upgrade = current.CreateDelegate<Action<CardModel, bool>>();
            return card => upgrade(card, true);
        }

        var legacy = AccessTools.DeclaredMethod(typeof(CardModel), nameof(CardModel.UpgradeInternal), Type.EmptyTypes)
            ?? throw new MissingMethodException(typeof(CardModel).FullName, nameof(CardModel.UpgradeInternal));
        return legacy.CreateDelegate<Action<CardModel>>();
    }

    /// <summary>Only new copies and detached snapshots enter here, before they are placed in a pile.</summary>
    internal static void AssignRecipient(CardModel snapshot, Player owner)
    {
#if STS2_CARD_LOCATION
        snapshot.GiveToAnotherPlayer(owner);
#else
        if (snapshot.Owner == owner) return;
        snapshot.Owner = null!;
        snapshot.Owner = owner;
#endif
    }
}

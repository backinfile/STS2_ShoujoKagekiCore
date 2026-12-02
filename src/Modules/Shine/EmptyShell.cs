using BaseLib.Abstracts;
using BaseLib.Utils;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace ShoujoKageki.Core.Runtime.Modules.Shine;

[Pool(typeof(TokenCardPool))]
public sealed class CoreEmptyShell() : CustomCardModel(0, CardType.Skill, CardRarity.Token, TargetType.Self, false)
{
    internal bool FromDepletedCopy { get; set; }

    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    public override string? CustomPortraitPath => V1.CoreApi.ResourceRoot + "images/cards/empty_shell.png";
    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) => Task.CompletedTask;

    [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.AutoPlay))]
    private static class AutoPlayPatch
    {
        private static readonly Action<CardModel, bool> SetIsDupe = AccessTools.MethodDelegate<Action<CardModel, bool>>(
            AccessTools.PropertySetter(typeof(CardModel), nameof(IsDupe)));

        private static bool Prefix(CardModel card, ref Task __result)
        {
            if (card is not CoreEmptyShell { FromDepletedCopy: true } shell
                || shell.Pile?.Type is not (null or PileType.Play)
                || shell.Owner is not { PlayerCombatState: not null } owner
                || owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return true;

            // Native dupes lose Exhaust and are removed after play. Keep this copy as a regular shell.
            if (shell.IsDupe)
            {
                SetIsDupe(shell, false);
                shell.AddKeyword(CardKeyword.Exhaust);
            }
            shell.FromDepletedCopy = false;
            __result = shell.Pile == null
                ? CardPileCmd.AddGeneratedCardToCombat(shell, PileType.Hand, owner)
                : CardPileCmd.Add(shell, PileType.Hand);
            return false;
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardChangedPiles))]
    private static class PileEntryPatch
    {
        private static void Prefix(CardModel card)
        {
            if (card is CoreEmptyShell shell && shell.Pile?.Type is { } pile && pile != PileType.Play)
                shell.FromDepletedCopy = false;
        }
    }
}

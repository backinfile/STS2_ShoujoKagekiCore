using System.Collections.Concurrent;
using System.Reflection.Emit;
using System.Reflection;
using System.Runtime.CompilerServices;
using BaseLib.Utils;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using ShoujoKageki.Core.V1;

namespace ShoujoKageki.Core.Runtime.Modules.Shine;

public sealed partial class ShineService : IShineService, ICoreModule
{
    public static ShineService Instance { get; private set; } = null!;
    public string Id => "shine";
    public int Order => -500;
    private static readonly SavedSpireField<CardModel, int> Remaining = new(() => -1, "core_shine_current");
    private static readonly SavedSpireField<CardModel, int> Maximum = new(() => -1, "core_shine_max");
    private static readonly SpireField<CardModel, bool> Temporary = new(() => false);
    private static readonly SavedSpireField<CardModel, bool> Depleted = new(() => false, "core_shine_depleted");
    private static readonly SavedSpireField<CardModel, bool> Pending = new(() => false, "core_shine_pending");
    private static readonly SavedSpireField<CardModel, int> LegacyRemaining = new(() => -1, "karen_shine_current");
    private static readonly SavedSpireField<CardModel, int> LegacyMaximum = new(() => -1, "karen_shine_max");
    private readonly List<Func<CardModel, bool>> _deferred = [];
    private static readonly AsyncLocal<Batch?> ActiveBatch = new();
    private static Batch? CurrentBatch => ActiveBatch.Value?.OpenBatch;
    private static readonly AsyncLocal<int> SnapshotCopyDepth = new();
    [ThreadStatic] private static int _cardReadDepth;
    private static readonly ConditionalWeakTable<CardModel, object> PermanentOrigins = new();

    public void Initialize(CoreContext context)
    {
        Instance = this;
        context.Services.Add<IShineService>(this);
        ShoujoKageki.Core.Runtime.Modules.Execution.ModelExecutionModule.RegisterNative(BeginNativePlay);
    }
    private static void InitializeState(CardModel card)
    {
        if (Maximum.Get(card) < 0)
        {
            var legacyMax = LegacyMaximum.Get(card);
            var attribute = card.GetType().GetCustomAttribute<ShineCardAttribute>();
            if (legacyMax >= 0) { Maximum.Set(card, legacyMax); Remaining.Set(card, Math.Max(0, LegacyRemaining.Get(card))); }
            else if (attribute != null) { Maximum.Set(card, attribute.Uses); Remaining.Set(card, attribute.Uses); }
        }
    }
    internal readonly record struct VisualState(int Remaining, bool PendingDepletion);
    internal VisualState? GetVisualState(CardModel card)
    {
        InitializeState(card);
        return Maximum.Get(card) < 0 ? null : new VisualState(Remaining.Get(card), Pending.Get(card));
    }
    public ShineState? GetState(CardModel card)
    {
        InitializeState(card);
        if (Maximum.Get(card) < 0) return null;
        // Deck membership takes precedence when an explicit temporary copy is acquired permanently.
        if (Temporary.Get(card) && card.IsMutable && card.Owner is { } deckOwner && deckOwner.Deck.Cards.Contains(card))
            Temporary.Set(card, false);
        var temporary = Temporary.Get(card) || !Depleted.Get(card) && !PermanentOrigins.TryGetValue(card, out _)
            && card.IsMutable && card.Owner is { } owner
            && card.DeckVersion == null && !owner.Deck.Cards.Contains(card) && card.Pile?.IsCombatPile == true;
        return new ShineState(Remaining.Get(card), Maximum.Get(card), temporary, Pending.Get(card));
    }
    public void SetState(CardModel card, int remaining, int maximum, bool temporary = false)
    {
        if (maximum < 0 || remaining < 0) throw new ArgumentOutOfRangeException(nameof(remaining));
        Maximum.Set(card, maximum);
        Remaining.Set(card, remaining);
        Temporary.Set(card, temporary);
        if (temporary) PermanentOrigins.Remove(card);
        if (remaining > 0) { Pending.Set(card, false); Depleted.Set(card, false); }
        if (remaining == 0) RememberDeckWrite(card, "set-state");
        else ForgetDeckWrite(card);
    }
    public void ChangeMaximum(CardModel card, int amount)
    {
        var state = GetState(card);
        SetState(card, Math.Max(0, (state?.Remaining ?? 0) + amount), Math.Max(0, (state?.Maximum ?? 0) + amount), state?.Temporary ?? false);
    }
    public void RestoreToMaximum(CardModel card)
    {
        if (GetState(card) is { } state) SetState(card, state.Maximum, state.Maximum, state.Temporary);
    }
    public void GrantTemporary(CardModel card, int uses)
    {
        if (uses <= 0) throw new ArgumentOutOfRangeException(nameof(uses));
        SetState(card, uses, uses, true);
    }
    public void DepleteAfterCurrentResolution(CardModel card) => Pending.Set(card, true);
    public void RegisterDeferredResolutionPredicate(Func<CardModel, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (!_deferred.Contains(predicate)) _deferred.Add(predicate);
    }
    public bool IsDeferredResolution(CardModel card) => _deferred.Any(x => x(card));
    public IReadOnlyList<DepletedCard> GetDepletedCards(Player player) => ShineArchive.Entries(player);
    public IReadOnlyList<CardModel> GetDepletedModels(Player player) => ShineArchive.Models(player);
    public CardModel Reacquire(Player player, DepletedCard card) => ShineArchive.Reacquire(player, card);
    public bool TryRemoveDepletedCard(Player player, DepletedCard card) => ShineArchive.TryRemove(player, card);
    public IAsyncDisposable BeginResolutionBatch() => BeginBatch(null);

    internal sealed class Batch(Batch? parent, PlayerChoiceContext? choice, CardModel? nativeCard) : IAsyncDisposable
    {
        public readonly Batch? Parent = parent;
        public readonly CardModel? NativeCard = nativeCard;
        public readonly HashSet<CardModel> Debited = new(ReferenceEqualityComparer.Instance);
        internal CardPlay? PendingEffect;
        public readonly HashSet<CardModel> NativePermits = new(ReferenceEqualityComparer.Instance);
        public PlayerChoiceContext? Choice = choice;
        public readonly HashSet<CardModel> Executed = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<CardModel, int> Running = new(ReferenceEqualityComparer.Instance);
        private readonly object _completionGate = new();
        private volatile bool _closed;
        public Batch? OpenBatch => _closed ? Parent?.OpenBatch : this;
        internal void Detach()
        {
            if (ReferenceEquals(ActiveBatch.Value, this)) ActiveBatch.Value = Parent?.OpenBatch;
        }
        public ValueTask DisposeAsync()
        {
            lock (_completionGate)
            {
                if (_closed) return ValueTask.CompletedTask;
                _closed = true;
            }
            Detach();
            return FlushAsync();
        }
        private bool TryCollect(Batch child)
        {
            lock (_completionGate)
            {
                if (_closed) return false;
                Executed.UnionWith(child.Executed);
                Choice ??= child.Choice;
                return true;
            }
        }
        private async ValueTask FlushAsync()
        {
            // An async child can finish after its parent has already flushed.
            for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
                if (ancestor.TryCollect(this)) return;

            List<Exception>? errors = null;
            foreach (var card in Executed)
            {
                if (!Pending.Get(card) && Instance.GetState(card) is not { Remaining: <= 0 }) continue;
                var permanent = card.DeckVersion ?? card;
                Exception? failure = null;
                try { await Instance.FinishDepletion(card, Choice); }
                catch (Exception error)
                {
                    failure = error;
                    (errors ??= []).Add(error);
                }
                ReportRetainedDeckCard(permanent, DeckObservation.Cleanup, "batch-flush", card, failure);
            }
            if (errors != null) throw new AggregateException("Card depletion cleanup failed.", errors);
        }
    }
    internal static Batch BeginBatch(PlayerChoiceContext? context, CardModel? nativeCard = null)
    {
        var batch = new Batch(CurrentBatch, context, nativeCard);
        ActiveBatch.Value = batch;
        return batch;
    }
    internal sealed record ResolutionLease(Batch Batch, CardModel Card, bool OwnBatch, bool Counted);
    private ResolutionLease Enter(CardModel card, CardResolutionKind kind, PlayerChoiceContext? choice)
    {
        var batch = CurrentBatch;
        var own = batch == null;
        batch ??= BeginBatch(choice);
        batch.Choice ??= choice;
        var running = batch.Running.GetValueOrDefault(card);
        var ancestorRunning = false;
        for (var ancestor = batch.Parent?.OpenBatch; ancestor != null; ancestor = ancestor.Parent?.OpenBatch)
            ancestorRunning |= ancestor.Running.GetValueOrDefault(card) > 0;
        var independentNativePlay = kind == CardResolutionKind.NativePlay && ReferenceEquals(batch.NativeCard, card);
        var counted = running == 0 && (!ancestorRunning || independentNativePlay) && kind != CardResolutionKind.Effect
            && (kind != CardResolutionKind.NativePlay || !IsDeferredResolution(card));
        batch.Running[card] = running + 1;
        if (counted)
        {
            batch.Executed.Add(card);
            if (batch.Debited.Add(card) && GetState(card) is { } state && !card.Keywords.Contains(CardKeyword.Eternal))
            {
                var remaining = Math.Max(0, state.Remaining - 1);
                Remaining.Set(card, remaining);
                if (remaining == 0)
                {
                    Pending.Set(card, true);
                    if (state.Remaining != 0) RememberDeckWrite(card, "debit", kind, state.Remaining);
                }
                if (!state.Temporary && card.DeckVersion is { } permanent && !ReferenceEquals(permanent, card))
                {
                    _ = GetState(permanent);
                    int before = Remaining.Get(permanent);
                    int updated = Math.Min(Math.Max(0, before), remaining);
                    Remaining.Set(permanent, updated);
                    if (updated == 0 && before != 0)
                        RememberDeckWrite(permanent, "combat-debit", kind, before, card, state.Remaining);
                }
            }
        }
        return new ResolutionLease(batch, card, own, counted);
    }
    private static Task Exit(Task task, ResolutionLease lease) => Cleanup.Complete(task, async () =>
    {
        var count = lease.Batch.Running[lease.Card] - 1;
        if (count == 0) lease.Batch.Running.Remove(lease.Card); else lease.Batch.Running[lease.Card] = count;
        if (lease.OwnBatch) await lease.Batch.DisposeAsync();
    });
    public Task ResolveAsync(CardModel card, Func<Task> resolution, CardResolutionKind kind)
        => Resolve(card, null, null, resolution, kind);
    public Task ResolveAsync(CardModel card, PlayerChoiceContext context, CardPlay play, Func<Task> resolution, CardResolutionKind kind)
        => Resolve(card, context, play, resolution, kind);
    private Task Resolve(CardModel card, PlayerChoiceContext? context, CardPlay? play, Func<Task> resolution, CardResolutionKind kind)
    {
        var lease = Enter(card, kind, context);
        Task task;
        try { task = Execute(); }
        catch (Exception error) { task = Task.FromException(error); }
        if (lease.OwnBatch) lease.Batch.Detach();
        return Exit(task, lease);
        async Task Execute()
        {
            await resolution();
            if (lease.Counted && kind != CardResolutionKind.NativePlay && play != null && context != null && card is IShineResolutionHandler handler)
                await handler.AfterShineResolution(context, play);
        }
    }
    private static readonly ConditionalWeakTable<CardModel, object> ArchivedModels = new();
    internal bool IsArchivedModel(CardModel card) => ArchivedModels.TryGetValue(card, out _);
    internal void MarkArchived(CardModel card)
    {
        ArchivedModels.GetOrCreateValue(card);
        var state = GetState(card);
        Depleted.Set(card, true);
        Pending.Set(card, false);
        Temporary.Set(card, false);
        if (state != null) Remaining.Set(card, 0);
    }
    private static void ResetUninitializedState(CardModel card)
    {
        Remaining.Set(card, -1);
        Maximum.Set(card, -1);
        LegacyRemaining.Set(card, -1);
        LegacyMaximum.Set(card, -1);
        Pending.Set(card, false);
        Depleted.Set(card, false);
        Temporary.Set(card, false);
    }
    internal void ResetLifecycle(CardModel card)
    {
        ForgetDeckWrite(card);
        ArchivedModels.Remove(card);
        PermanentOrigins.GetOrCreateValue(card);
        Depleted.Set(card, false);
        Pending.Set(card, false);
        Temporary.Set(card, false);
        if (GetState(card) is { } state) Remaining.Set(card, state.Maximum);
    }
    internal static IDisposable AllowSnapshotCopy()
    {
        SnapshotCopyDepth.Value++;
        return new SnapshotScope();
    }
    private sealed class SnapshotScope : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SnapshotCopyDepth.Value--;
        }
    }
    public CardModel Copy(CardModel card, CardCopyPurpose purpose) => CardCopyService.CopyDetached(card, purpose);
    internal void PreserveSnapshotOrigin(CardModel source, CardModel snapshot)
    {
        if (IsArchivedModel(source)) ArchivedModels.GetOrCreateValue(snapshot);
        if (GetState(source) is { Temporary: false }) PermanentOrigins.GetOrCreateValue(snapshot);
    }
    internal bool IsDepletedCopySource(CardModel card) => Depleted.Get(card) || GetState(card) is { Remaining: <= 0 };
    internal CardModel CreateEmptyShell(CardModel source) => EmptyShellFor(source, "explicit-copy");
    internal void InitializeCopy(CardModel source, CardModel copy, CardCopyPurpose purpose)
    {
        if (purpose == CardCopyPurpose.Reacquire) ResetLifecycle(copy);
        else if (GetState(source) is { } state)
            SetState(copy, state.Remaining, state.Maximum, purpose == CardCopyPurpose.TemporaryCopy || state.Temporary);
    }
    private static CardModel EmptyShellFor(CardModel source, string path)
    {
        ReportRetainedDeckCard(source, DeckObservation.Copy, path);
        var shell = (CoreEmptyShell)ModelDb.Card<CoreEmptyShell>().MutableClone();
        shell.Owner = source.Owner;
        shell.FromDepletedCopy = true;
        return shell;
    }
    internal static bool ShouldDeferResultMove(CardModel card)
    {
        var batch = CurrentBatch;
        return batch != null && batch.Executed.Contains(card) && batch.Running.GetValueOrDefault(card) == 0
            && !card.Keywords.Contains(CardKeyword.Eternal)
            && (Pending.Get(card) || Instance.GetState(card) is { Remaining: <= 0 });
    }
    private async Task FinishDepletion(CardModel card, PlayerChoiceContext? choice)
    {
        if (Depleted.Get(card) || card.Keywords.Contains(CardKeyword.Eternal)) return;
        var player = card.Owner;
        if (player == null) return;
        var permanent = card.DeckVersion ?? card;
        var isPermanent = !Temporary.Get(card) && !card.IsDupe && player.Deck.Cards.Contains(permanent);
        var combat = card.CombatState;
        Depleted.Set(card, true);
        Pending.Set(card, false);
        try
        {
            string? lifecycle = null;
            if (isPermanent)
            {
                Depleted.Set(permanent, true);
                lifecycle = ShineArchive.MoveFromDeck(player, permanent);
            }
            if (CoreApi.Get<IShinePresentation>() is ShoujoKageki.Core.Runtime.Modules.Presentation.ShinePresentation presentation) presentation.PlayDepletion(card);
            if (lifecycle != null)
            {
                var context = new ShineDepletionContext(card, permanent, player, lifecycle)
                    { ChoiceContext = choice ?? new BlockingPlayerChoiceContext(), CombatState = combat };
                var callbackChoice = context.ChoiceContext!;
                callbackChoice.PushModel(card);
                try
                {
                    if (card is IShineDepletionHandler handler) await handler.OnShineDepleted(context);
                    foreach (var listener in player.Relics.Where(x => !x.HasBeenRemovedFromState).OfType<IShineDepletionListener>().ToArray())
                        await listener.OnShineDepleted(context);
                }
                finally { callbackChoice.PopModel(card); }
            }
        }
        finally
        {
            if (!isPermanent || !ReferenceEquals(card, permanent))
            {
                if (card.Pile?.IsCombatPile == true) await CardPileCmd.RemoveFromCombat(card);
                card.RemoveFromState();
            }
        }
    }
    private static Func<Task, Task>? BeginNativePlay(CardModel card, PlayerChoiceContext choice, CardPlay play)
    {
        var batch = ActiveBatch.Value;
        if (batch == null || !batch.NativePermits.Remove(card)) return null;
        var lease = Instance.Enter(card, CardResolutionKind.NativePlay, choice);
        return task => Exit(task, lease);
    }
    internal static bool TakeEffect(CardModel card, CardPlay play)
    {
        var batch = CurrentBatch;
        if (batch == null || !ReferenceEquals(batch.NativeCard, card) || play == null
            || !ReferenceEquals(batch.PendingEffect, play)) return false;
        batch.PendingEffect = null;
        return true;
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCardPlayed))]
    private static class NativePermitPatch
    {
        private static void Postfix(CardPlay cardPlay, ref Task __result)
        {
            var batch = ActiveBatch.Value;
            if (batch?.NativeCard != cardPlay.Card) return;
            __result = Arm(__result, batch, cardPlay);
        }
        private static async Task Arm(Task task, Batch batch, CardPlay play)
        {
            await task;
            batch.PendingEffect = play;
            if (!Instance.IsDeferredResolution(play.Card)) batch.NativePermits.Add(play.Card);
        }
    }
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardPlayed))]
    private static class NativeAfterResolutionPatch
    {
        private static void Postfix(PlayerChoiceContext choiceContext, CardPlay cardPlay, ref Task __result)
        {
            if (CurrentBatch is { } batch && ReferenceEquals(batch.PendingEffect, cardPlay))
                batch.PendingEffect = null;
            if (Instance.IsDeferredResolution(cardPlay.Card) || ActiveBatch.Value?.Executed.Contains(cardPlay.Card) != true) return;
            __result = Notify(__result, choiceContext, cardPlay);
        }
        private static async Task Notify(Task task, PlayerChoiceContext context, CardPlay play)
        {
            await task;
            if (play.Card is IShineResolutionHandler handler) await handler.AfterShineResolution(context, play);
        }
    }

    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Models.Powers.SwipePower), nameof(MegaCrit.Sts2.Core.Models.Powers.SwipePower.Steal))]
    private static class StolenCardStatePatch
    {
        private static void Prefix(CardModel card)
        {
            // Native theft returns DeckVersion; retain the budget of the card actually stolen.
            if (card.DeckVersion is { } permanent && Instance.GetState(card) is { Temporary: false } state)
            {
                Instance.SetState(permanent, state.Remaining, state.Maximum);
                if (state.Remaining == 0) RememberDeckWrite(permanent, "theft", combat: card);
            }
        }
    }

    [HarmonyPatch(typeof(AbstractModel), nameof(AbstractModel.MutableClone))]
    private static class ClonePatch
    {
        private static void Postfix(AbstractModel __instance, ref AbstractModel __result)
        {
            if (__instance is not CardModel source || __result is not CardModel copy || Instance.GetState(source) is not { } state) return;
            if (source.IsMutable && (Depleted.Get(source) || state.Remaining <= 0) && SnapshotCopyDepth.Value == 0)
            {
                __result = EmptyShellFor(source, "native-clone");
                return;
            }
            Instance.SetState(copy, state.Remaining, state.Maximum, state.Temporary);
            Depleted.Set(copy, Depleted.Get(source));
            Pending.Set(copy, Pending.Get(source));
        }
    }
    [HarmonyPatch(typeof(SerializableCard), nameof(SerializableCard.Props), MethodType.Setter)]
    private static class LegacyTemporaryStatePatch
    {
        private static void Prefix(SavedProperties? __0)
            => __0?.bools?.RemoveAll(static field => field.name == "CardModel_core_shine_temporary");
    }
    [HarmonyPatch(typeof(CardModel), nameof(CardModel.FromSerializable))]
    private static class LegacyCardStatePatch
    {
        private static void Prefix(SerializableCard save, out bool __state)
        {
            _cardReadDepth++;
            __state = true;
            if (save.Id?.Entry == "KAREN_EMPTY_SHELL") save.Id = ModelDb.GetId<CoreEmptyShell>();
        }
        private static void Finalizer(bool __state)
        {
            if (__state) _cardReadDepth--;
        }
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SerializableCard save, CardModel __result)
        {
            var properties = save.Props?.ints;
            var oldCurrent = properties?.Where(x => x.name == "CardModel_karen_shine_current").Select(x => (int?)x.value).FirstOrDefault();
            var oldMaximum = properties?.Where(x => x.name == "CardModel_karen_shine_max").Select(x => (int?)x.value).FirstOrDefault();
            if (properties?.Any(x => x.name is "CardModel_core_shine_current" or "CardModel_core_shine_max") == true)
            {
                if (!oldCurrent.HasValue) LegacyRemaining.Set(__result, -1);
                if (!oldMaximum.HasValue) LegacyMaximum.Set(__result, -1);
                return;
            }
            ResetUninitializedState(__result);
            if (oldCurrent.HasValue && oldMaximum is >= 0)
                Instance.SetState(__result, Math.Max(0, oldCurrent.Value), oldMaximum.Value);
        }
    }
    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardChangedPiles))]
    private static class LegacyExhaustRestorePatch
    {
        private static void Prefix(CardModel card)
        {
            if (card.Owner is not { } owner || card.Pile?.Type != PileType.Exhaust || Pending.Get(card)) return;
            if (ShineArchive.GetRules(owner).RulesetId == ShineArchive.LegacyRulesetId) Instance.RestoreToMaximum(card);
        }
    }
    [HarmonyPatch(typeof(CardModel), nameof(CardModel.UpgradeInternal))]
    private static class UpgradePatch
    {
        private static void Postfix(CardModel __instance)
        {
            // Upgrades during a resolution must preserve the depletion already queued for that play.
            if (_cardReadDepth == 0 && !Pending.Get(__instance)) Instance.RestoreToMaximum(__instance);
        }
    }
    [HarmonyPatch]
    private static class WrapperPatch
    {
        private sealed record StateFields(FieldInfo State, FieldInfo Card, FieldInfo Choice);
        private static readonly ConcurrentDictionary<Type, StateFields> Fields = new();
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(
            AccessTools.Method(typeof(CardModel), nameof(CardModel.OnPlayWrapper)));

        private static void Prefix(object __instance, MethodBase __originalMethod, out Batch? __state)
        {
            __state = ActiveBatch.Value;
            var fields = Fields.GetOrAdd(__originalMethod.DeclaringType!, type => new StateFields(
                AccessTools.Field(type, "<>1__state"), AccessTools.Field(type, "<>4__this"), AccessTools.Field(type, "choiceContext")));
            if ((int)fields.State.GetValue(__instance)! == -1)
                BeginBatch((PlayerChoiceContext?)fields.Choice.GetValue(__instance), (CardModel)fields.Card.GetValue(__instance)!);
        }
        private static void Postfix(Batch? __state) => ActiveBatch.Value = __state;
        private static Exception? Finalizer(Exception? __exception, Batch? __state)
        {
            ActiveBatch.Value = __state;
            return __exception;
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            int results = 0, exceptions = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(AsyncTaskMethodBuilder))
                {
                    if (method.Name == nameof(AsyncTaskMethodBuilder.SetResult))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(WrapperPatch), nameof(Complete));
                        results++;
                    }
                    else if (method.Name == nameof(AsyncTaskMethodBuilder.SetException))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(WrapperPatch), nameof(Fail));
                        exceptions++;
                    }
                }
                yield return instruction;
            }
            if (results != 1 || exceptions != 1)
                throw new InvalidOperationException($"Core native resolution completion boundaries changed ({results}, {exceptions}).");
        }
        private static void Complete(ref AsyncTaskMethodBuilder builder) => Finish(ref builder, null);
        private static void Fail(ref AsyncTaskMethodBuilder builder, Exception error) => Finish(ref builder, error);
        private static void Finish(ref AsyncTaskMethodBuilder builder, Exception? error)
        {
            var completion = ActiveBatch.Value?.DisposeAsync() ?? ValueTask.CompletedTask;
            if (completion.IsCompletedSuccessfully)
            {
                completion.GetAwaiter().GetResult();
                CompleteBuilder(ref builder, error);
                return;
            }
            // Materialize the original task before copying the builder for asynchronous cleanup.
            _ = builder.Task;
            _ = FinishAsync(builder, completion, error);
        }
        private static async Task FinishAsync(AsyncTaskMethodBuilder builder, ValueTask completion, Exception? error)
        {
            try { await completion; }
            catch (Exception cleanupError) { error = Cleanup.Combine(error, cleanupError); }
            CompleteBuilder(ref builder, error);
        }
        private static void CompleteBuilder(ref AsyncTaskMethodBuilder builder, Exception? error)
        {
            if (error == null) builder.SetResult();
            else builder.SetException(error);
        }
    }
}

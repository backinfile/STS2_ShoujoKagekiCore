using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
namespace ShoujoKageki.Core.Runtime.Modules.Execution;

/// <summary>One native effect/destination adapter, preserving third-party dispatch hooks.</summary>
public sealed class CardPlayRoutingModule : ICoreModule, ICardPlayRouting, ICardEffectRouting, ICardPayloadRouting
{
    private sealed record Route(CardPayloadMiddleware Middleware, Func<CardModel, PileType?> Destination);
    private static CardPlayRoutingModule _instance = null!;
    private readonly List<Route> _routes = [];
    private static readonly ConcurrentDictionary<Type, MethodInfo> Effects = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> Destinations = new();
    public string Id => "card-play-routing";
    public int Order => -550;
    public void Initialize(CoreContext context)
    {
        _instance = this;
        context.Services.Add<ICardPlayRouting>(this);
        context.Services.Add<ICardEffectRouting>(this);
        context.Services.Add<ICardPayloadRouting>(this);
        context.ModelsReady += () =>
        {
            _modelsReady = true;
            if (_routes.Count > 0) Install();
        };
    }
    private bool _modelsReady;
    private bool _installed;
    private void Install()
    {
        if (_installed) return;
        // Effect dispatch lives on the card itself. Only the destination needs a wrapper patch.
        var harmony = new Harmony(CoreApi.ModId + ".CardRouting");
        harmony.Patch(AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel), nameof(CardModel.OnPlayWrapper))),
            transpiler: new HarmonyMethod(typeof(CardPlayRoutingModule), nameof(RouteDestination)) { priority = int.MinValue });
        _installed = true;
    }
    public IDisposable Register(CardPlayMiddleware middleware, Func<CardModel, PileType?> destination)
    {
        ArgumentNullException.ThrowIfNull(middleware);
        return Register((CardModel card, PlayerChoiceContext context, CardPlay play, CardEffectContinuation next) =>
            middleware(card, context, play, payload => next(context, payload)), destination);
    }
    public IDisposable Register(CardEffectMiddleware middleware, Func<CardModel, PileType?> destination)
    {
        ArgumentNullException.ThrowIfNull(middleware);
        return Register((CardModel card, PlayerChoiceContext context, CardPlay play, ICardEffectPayload next) =>
            middleware(card, context, play, next.Bind(card)), destination);
    }
    public ICardEffectPayload Native { get; } = new Payload([], 0, InvokeNative);
    public IDisposable Register(CardPayloadMiddleware middleware, Func<CardModel, PileType?> destination)
    {
        ArgumentNullException.ThrowIfNull(middleware);
        ArgumentNullException.ThrowIfNull(destination);
        if (_modelsReady) Install();
        var route = new Route(middleware, destination);
        _routes.Add(route);
        return new Registration(() => _routes.Remove(route));
    }
    private sealed class Registration(Action remove) : IDisposable
    {
        private Action? _remove = remove;
        public void Dispose() => Interlocked.Exchange(ref _remove, null)?.Invoke();
    }
    private static Task InvokeNative(CardModel card, PlayerChoiceContext context, CardPlay play)
        => (Task)Effects.GetOrAdd(card.GetType(), type =>
            AccessTools.Method(type, "OnPlay", [typeof(PlayerChoiceContext), typeof(CardPlay)]))
            .Invoke(card, BindingFlags.DoNotWrapExceptions, null, [context, play], null)!;
    public static Task Dispatch(CardModel card, PlayerChoiceContext context, CardPlay play)
        => Execute(card, context, play, InvokeNative);
    public static Task DispatchFromHook(Delegate original, CardModel card, PlayerChoiceContext context, CardPlay play)
        => Execute(card, context, play, (boundCard, choice, payload) => InvokeHook(original, boundCard, choice, payload));
    private static Task InvokeHook(Delegate original, CardModel card, PlayerChoiceContext context, CardPlay play)
    {
        try { return (Task)original.DynamicInvoke(card, context, play)!; }
        catch (TargetInvocationException error) when (error.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
    // When middleware proceeds immediately, let Harmony run this invocation in place.
    // A retained continuation uses the actual bound card and never reuses this frame.
    internal sealed class EffectFrame
    {
        private CardModel? _inlineCard;
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private TaskCompletionSource? _completion;
        private Task? _routed;
        internal PlayerChoiceContext? Choice { get; private set; }
        internal CardPlay? Play { get; private set; }

        internal Task Start(CardModel card, PlayerChoiceContext context, CardPlay play)
        {
            _inlineCard = card;
            try
            {
                var routed = Execute(card, context, play, Continue);
                if (_completion != null) _routed = routed;
                return routed;
            }
            finally { _inlineCard = null; }
        }

        private Task Continue(CardModel bound, PlayerChoiceContext choice, CardPlay play)
        {
            if (Environment.CurrentManagedThreadId != _thread || !ReferenceEquals(_inlineCard, bound))
                return InvokeNative(bound, choice, play);
            _inlineCard = null;
            _completion = new();
            Choice = choice;
            Play = play;
            return _completion.Task;
        }

        internal async Task Finish(Task effect)
        {
            var completion = _completion!;
            try { await effect; completion.TrySetResult(); }
            catch (OperationCanceledException e) { completion.TrySetCanceled(e.CancellationToken); }
            catch (Exception e) { completion.TrySetException(e); }
            await _routed!;
        }
        internal void Fail(Exception error) => _completion?.TrySetException(error);
    }

    internal static bool HasRoutes => _instance?._routes.Count > 0;

    private sealed class Payload(Route[] routes, int index,
        Func<CardModel, PlayerChoiceContext, CardPlay, Task> original) : ICardEffectPayload
    {
        public CardEffectContinuation Bind(CardModel card)
        {
            ArgumentNullException.ThrowIfNull(card);
            return (context, play) => index == routes.Length
                ? original(card, context, play)
                : routes[index].Middleware(card, context, play, new Payload(routes, index + 1, original));
        }
    }
    private static Task Execute(CardModel card, PlayerChoiceContext context, CardPlay play,
        Func<CardModel, PlayerChoiceContext, CardPlay, Task> original)
        => new Payload(_instance._routes.ToArray(), 0, original).Bind(card)(context, play);
    private static PileType? Destination(CardModel card)
    {
        foreach (var route in _instance._routes)
            if (route.Destination(card) is { } destination) return destination;
        return null;
    }
#if STS2_CARD_LOCATION
    public static CardLocation Result(CardModel card) => Destination(card) is { } destination
        ? new(card.Owner, destination, CardPilePosition.Bottom)
        : (CardLocation)Destinations.GetOrAdd(card.GetType(), type => AccessTools.Method(type, "GetResultLocationForCardPlay")).Invoke(card, BindingFlags.DoNotWrapExceptions, null, null, null)!;
#else
    public static PileType Result(CardModel card) => Destination(card)
        ?? (PileType)Destinations.GetOrAdd(card.GetType(), type => AccessTools.Method(type, "GetResultPileTypeForCardPlay")).Invoke(card, BindingFlags.DoNotWrapExceptions, null, null, null)!;
#endif
    private static IEnumerable<CodeInstruction> RouteDestination(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
#if STS2_CARD_LOCATION
        const string name = "GetResultLocationForCardPlay";
#else
        const string name = "GetResultPileTypeForCardPlay";
#endif
        var original = AccessTools.Method(typeof(CardModel), name);
        var replacement = AccessTools.Method(typeof(CardPlayRoutingModule), nameof(Result));
        var code = instructions.ToArray();
        int results = 0;
        foreach (var instruction in code)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            if (instruction.Calls(replacement)) results++;
        }
        if (results != 1) throw BoundaryDiagnostics.Mismatch($"Core card destination: results={results}", __originalMethod, code);
        return code;
    }
}

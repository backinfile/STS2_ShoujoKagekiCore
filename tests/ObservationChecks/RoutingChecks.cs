using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using ShoujoKageki.Core.Runtime;
using ShoujoKageki.Core.Runtime.Modules.Execution;
using ShoujoKageki.Core.Runtime.Modules.Shine;
using ShoujoKageki.Core.V1;

internal static class RoutingChecks
{
    private delegate Task Effect(CardModel card, PlayerChoiceContext choice, CardPlay play);
    private static readonly Effect Native = AccessTools.Method(typeof(CardModel), "OnPlay").CreateDelegate<Effect>();
    private static Effect? _cached;
    private static bool _fail;
    private static readonly List<string> Events = [];

    private sealed class Probe() : CardModel(0, CardType.Skill, CardRarity.Token, TargetType.Self)
    {
        public Exception? Failure;
        [MethodImpl(MethodImplOptions.NoInlining)]
        protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
        {
            await Task.Yield();
            if (Failure != null) throw Failure;
            Events.Add("effect");
        }
    }

    private static async Task External(CardModel card, PlayerChoiceContext context, CardPlay play)
    {
        Events.Add("before");
        await Task.Yield();
        await Native(card, context, play);
        Events.Add("after");
    }

    private static Task Mixed(bool useExternal, CardModel card, PlayerChoiceContext context, CardPlay play)
        => useExternal ? External(card, context, play) : Native(card, context, play);

    private static IEnumerable<CodeInstruction> Fault(IEnumerable<CodeInstruction> code)
        => _fail ? throw new InvalidOperationException("controlled rebuild failure") : code;

    public static async Task Run()
    {
        var services = new CoreServices();
        services.Add<ICoreDiscovery>(new CoreDiscovery());
        var context = new CoreContext(services, "test", "test", "");
        typeof(RuntimeEntry).GetProperty("Context")!.SetValue(null, context);
        var models = new ModelExecutionModule();
        models.Initialize(context);
        var routing = new CardPlayRoutingModule();
        routing.Initialize(context);
        var shine = new ShineService();
        shine.Initialize(context);
        shine.RegisterDeferredResolutionPredicate(_ => true);
        var method = AccessTools.Method(typeof(Probe), "OnPlay");
        using var scope = models.Register(method, _ => { Events.Add("model"); return null; });
        var wrapper = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel), "OnPlayWrapper"));
        int Count() => Harmony.GetPatchInfo(wrapper)?.Transpilers.Count(p => p.owner == CoreApi.ModId + ".CardRouting") ?? 0;
        var ready = AccessTools.Method(typeof(CoreContext), "NotifyModelsReady");
        ready.Invoke(context, null);
        if (Count() != 0) throw new Exception("Unused route installed");
        var patcher = new Harmony("Core.RoutingChecks");
        patcher.Patch(wrapper, transpiler: new HarmonyMethod(typeof(RoutingChecks), nameof(Fault)));
        ICardEffectPayload? retained = null;
        bool defer = false;
        async Task Middleware(CardModel card, PlayerChoiceContext choice, CardPlay play, ICardEffectPayload next)
        {
            Events.Add("route");
            if (defer) retained = next;
            else await next.Bind(card)(choice, play);
            Events.Add("done");
        }
        IDisposable Register() => routing.Register((CardPayloadMiddleware)Middleware, _ => null);
        _fail = true;
        try { using var failed = Register(); throw new Exception("Missing rebuild failure"); }
        catch (Exception error) when (error.GetBaseException().Message == "controlled rebuild failure") { }
        finally { _fail = false; patcher.UnpatchAll(patcher.Id); }
        if (Count() != 0) throw new Exception("Failed registration left patches");
        using var registration = Register();
        ready.Invoke(context, null);
        if (Count() != 1) throw new Exception("Duplicate destination patches");

        var source = new Probe();
        var choice = new ThrowingPlayerChoiceContext();
        CardPlay Play(CardModel card) => new() { Card = card, Target = null, ResultPile = PileType.Discard,
            Resources = default, IsAutoPlay = true, PlayIndex = 0, PlayCount = 1,
#if STS2_CARD_LOCATION
            Player = null!,
#endif
        };
        var begin = AccessTools.Method(typeof(ShineService), "BeginBatch");
        var arm = AccessTools.Method(typeof(ShineService).GetNestedType("NativePermitPatch", BindingFlags.NonPublic)!, "Postfix");
        using var batch = new BatchScope(begin.Invoke(null, [choice, source])!);
        async Task<CardPlay> Arm()
        {
            var play = Play(source);
            object?[] args = [play, Task.CompletedTask];
            arm.Invoke(null, args);
            await (Task)args[1]!;
            return play;
        }
        void Expect(string expected)
        {
            if (string.Join(",", Events) != expected) throw new Exception($"Expected {expected}, got {string.Join(",", Events)}");
            Events.Clear();
        }

        _cached = External;
        await (_cached ?? Native)(source, choice, await Arm());
        Expect("before,route,model,effect,done,after");
        _cached = null;
        await (_cached ?? Native)(source, choice, await Arm());
        Expect("route,model,effect,done");
        await Mixed(true, source, choice, await Arm());
        Expect("before,route,model,effect,done,after");
        await Mixed(false, source, choice, await Arm());
        Expect("route,model,effect,done");
        var pending = await Arm();
        await Native(source, choice, Play(source));
        Expect("model,effect");
        await Native(source, choice, pending);
        Expect("route,model,effect,done");
        await Native(source, choice, pending);
        Expect("model,effect");
        var cancelled = await Arm();
        AccessTools.Method(typeof(ShineService).GetNestedType("NativeAfterResolutionPatch", BindingFlags.NonPublic)!, "Postfix")
            .Invoke(null, [choice, cancelled, Task.CompletedTask]);
        await Native(source, choice, cancelled);
        Expect("model,effect");
        source.Failure = new IOException("controlled effect failure");
        try { await Native(source, choice, await Arm()); throw new Exception("Lost effect failure"); }
        catch (IOException error) when (ReferenceEquals(error, source.Failure)) { }
        source.Failure = null;
        Expect("route,model");
        defer = true;
        await External(source, choice, await Arm());
        Expect("before,route,done,after");
        var copy = new Probe();
        await retained!.Bind(copy)(choice, Play(copy));
        await retained.Bind(source)(choice, Play(source));
        Expect("model,effect,model,effect");
        Console.WriteLine("PASS lazy installation, retry, cached/native dispatch, order, direct call, cancellation, copy and replay");
    }

    private sealed class BatchScope(object batch) : IDisposable
    {
        public void Dispose() => AccessTools.Method(batch.GetType(), "Detach").Invoke(batch, null);
    }
}

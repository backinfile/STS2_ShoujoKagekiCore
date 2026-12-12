using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using ShoujoKageki.Core.Runtime;
using ShoujoKageki.Core.Runtime.Modules.Execution;
using ShoujoKageki.Core.V1;
using STS2RitsuLib.Cards;

internal static class RoutingChecks
{
    private delegate Task Effect(CardModel card, PlayerChoiceContext choice, CardPlay play);
    private static readonly Effect Native = AccessTools.Method(typeof(CardModel), "OnPlay").CreateDelegate<Effect>();
    private static Effect? _cached = CardOnPlayHook.RunCardOnPlayHooks;
    private static Task Wrapped(CardModel card, PlayerChoiceContext choice, CardPlay play)
    {
        var effect = _cached;
        if (effect == null) return Native(card, choice, play);
        return effect(card, choice, play);
    }
    private static Task NativeOnly(CardModel card, PlayerChoiceContext choice, CardPlay play) => Native(card, choice, play);
    private static Task Ambiguous(CardModel card, PlayerChoiceContext choice, CardPlay play)
    {
        _ = Native(card, choice, play);
        return _cached!(card, choice, play);
    }

    public static void Run(IEnumerable<string> packages)
    {
        var target = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel), "OnPlayWrapper"));
        var context = new CoreContext(new CoreServices(), "test", "test", "");
        var routing = new CardPlayRoutingModule();
        routing.Initialize(context);
        AccessTools.Method(typeof(CoreContext), "NotifyModelsReady").Invoke(context, null);
        int Count() => Harmony.GetPatchInfo(target)?.Transpilers.Count(p => p.owner == CoreApi.ModId + ".CardRouting") ?? 0;
        if (Count() != 0) throw new Exception("Unused route installed");
        int entered = 0, effects = 0;
        using var registration = routing.Register((CardPayloadMiddleware)((card, choice, play, next) =>
        {
            entered++;
            return next.Bind(card)(choice, play);
        }), _ => null);
        AccessTools.Method(typeof(CoreContext), "NotifyModelsReady").Invoke(context, null);
        if (Count() != 1) throw new Exception("Late registration did not install exactly once");
        Console.WriteLine("PASS lazy installation and late registration");

        var adapter = AccessTools.Method(typeof(CardPlayRoutingModule), "AdaptCachedEffect");
        bool Adapt(MethodInfo method) => (bool)adapter.Invoke(null, [method])!;
        if (!Adapt(AccessTools.Method(typeof(RoutingChecks), nameof(Wrapped)))
            || !Adapt(AccessTools.Method(typeof(RoutingChecks), nameof(NativeOnly)))
            || !Adapt(AccessTools.Method(typeof(BWPxing.Compatibility.CardPlayContext), "PlayWithRitsuHooks"))
            || Adapt(AccessTools.Method(typeof(RoutingChecks), nameof(Ambiguous))))
            throw new Exception("Cached delegate classification failed");
        CardOnPlayHook.Original = (_, _, _) => { effects++; return Task.CompletedTask; };
        CardOnPlayHook.SkipOriginal = true;
        Wrapped(new DeferredCard(), new ThrowingPlayerChoiceContext(), null!).GetAwaiter().GetResult();
        if (entered != 0 || effects != 0) throw new Exception("Cancelled play entered the route");
        CardOnPlayHook.SkipOriginal = false;
        Wrapped(new DeferredCard(), new ThrowingPlayerChoiceContext(), null!).GetAwaiter().GetResult();
        if (entered != 1 || effects != 1) throw new Exception($"middleware={entered}, terminal={effects}");
        Console.WriteLine("PASS native cache, wrapped Ritsu, BWPxing, ambiguous calls, cancellation and single execution");

        foreach (var path in packages)
        {
            var patch = Assembly.LoadFrom(path).GetType("STS2_Things.Hooks.CollagedCardOnPlayPatch", true)!;
            foreach (bool ritsu in new[] { false, true })
            {
                var code = PatchProcessor.GetOriginalInstructions(target);
                var effect = code.Single(i => i.Calls(AccessTools.Method(typeof(CardModel), "OnPlay")));
                if (ritsu)
                {
                    effect.opcode = OpCodes.Call;
                    effect.operand = AccessTools.Method(typeof(CardOnPlayHook), "RunCardOnPlayHooks");
                }
                var rewritten = (IEnumerable<CodeInstruction>)AccessTools.Method(patch, "Transpiler").Invoke(null, [code])!;
                if (((MethodInfo)effect.operand).DeclaringType != patch) throw new Exception("External patch did not run");
                var boundary = typeof(CardPlayRoutingModule).GetNestedType("NativeBoundary", BindingFlags.NonPublic)!;
                ((IEnumerable<CodeInstruction>)AccessTools.Method(boundary, "Transpiler").Invoke(null, [rewritten])!).ToArray();
                if (!Adapt((MethodInfo)effect.operand)) throw new Exception("Reapplying the wrapper lost its boundary");
                Console.WriteLine($"PASS {patch.Module.ModuleVersionId} {((MethodInfo)effect.operand).Name}");
            }
        }
    }
}

using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using ShoujoKageki.Core.V1;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using ShoujoKageki.Core.Runtime;
using ShoujoKageki.Core.Runtime.Modules.Execution;

int failures=0;
void Run(string name,Action< Harmony,Harmony> test){
 var a=new Harmony("Core.InitializationChecks.A");var b=new Harmony("Core.InitializationChecks.B");
 try{test(a,b);Console.WriteLine("PASS "+name);}catch(Exception e){failures++;Console.WriteLine("FAIL "+name+": "+e);}
 finally{a.UnpatchAll(a.Id);b.UnpatchAll(b.Id);}
}
Run("OBS-046 repeated destination patch",(a,b)=>{
 var target=AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel),"OnPlayWrapper"));
 a.Patch(target,transpiler:new HarmonyMethod(typeof(CardPlayRoutingModule),"RouteDestination"));
 b.Patch(target,transpiler:new HarmonyMethod(typeof(CardPlayRoutingModule),"RouteDestination"));
});
Run("OBS-052 generated callbacks are not automatic model entries",(a,b)=>{
 var services=new CoreServices();services.Add<ICoreDiscovery>(new CallbackDiscovery());services.Add<ICoreDiagnostics>(new CallbackDiagnostics());
 var context=new CoreContext(services,"test","test","");typeof(RuntimeEntry).GetProperty("Context")!.SetValue(null,context);var module=new ModelExecutionModule();module.Initialize(context);
 AccessTools.Method(typeof(ModelExecutionModule),"Install").Invoke(module,null);
 var patched=(HashSet<MethodInfo>)AccessTools.Field(typeof(ModelExecutionModule),"_patched").GetValue(module)!;
 var generated=typeof(CallbackModel).GetMethods(BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly).Where(m=>m.IsPrivate&&!m.IsVirtual&&m.IsDefined(typeof(CompilerGeneratedAttribute),false)&&m.ReturnType==typeof(Task)).ToArray();
 if(generated.Length==0||generated.Any(patched.Contains))throw new Exception("Implementation callback was patched");
 if(!patched.Contains(AccessTools.Method(typeof(CallbackModel),"AfterModifyingGoldGained")))throw new Exception("Generated native override lost");
 if(!patched.Contains(AccessTools.Method(typeof(CallbackModel),"GeneratedEntry")))throw new Exception("Generated public entry lost");
 if(!patched.Contains(typeof(CallbackModel).GetInterfaceMap(typeof(IGeneratedHook)).TargetMethods.Single()))throw new Exception("Generated interface hook lost");
 int entries=0;using var observer=module.Register((AbstractModel _,CardPlay? __)=>{entries++;return null;});
 var model=new CallbackModel();model.Entry().GetAwaiter().GetResult();if(entries!=1||model.CallbackRuns!=1)throw new Exception($"entries={entries}, callback={model.CallbackRuns}");
 try{model.ThrowsInvalid().GetAwaiter().GetResult();throw new Exception("Business exception swallowed");}catch(InvalidProgramException e)when(e.Message=="model-body"){}
});
Run("OBS-052 wrapper failure records the model target without replacing the exception", (a, b) =>
{
    var services = new CoreServices();
    var diagnostics = new CallbackDiagnostics();
    services.Add<ICoreDiscovery>(new CallbackDiscovery(typeof(WrapperFailureModel)));
    services.Add<ICoreDiagnostics>(diagnostics);
    var context = new CoreContext(services, "test", "test", "");
    typeof(RuntimeEntry).GetProperty("Context")!.SetValue(null, context);
    var module = new ModelExecutionModule();
    module.Initialize(context);
    var target = AccessTools.DeclaredMethod(typeof(WrapperFailureModel), nameof(WrapperFailureModel.Entry));
    a.Patch(target, transpiler: new HarmonyMethod(typeof(WrapperFailureModel), nameof(WrapperFailureModel.Transpiler)));
    _ = PatchProcessor.GetOriginalInstructions(target);
    WrapperFailureModel.Fail = true;
    try
    {
        AccessTools.DeclaredMethod(typeof(RuntimeEntry), "ModelsReady").Invoke(null, null);
        throw new Exception("The model-hook failure was swallowed.");
    }
    catch (TargetInvocationException invocation)
    {
        var error = invocation.InnerException;
        while (error != null && error != WrapperFailureModel.Failure) error = error.InnerException;
        if (error == null) throw new Exception("The original error was lost.", invocation);
        var message = diagnostics.Message ?? "";
        if (diagnostics.Code != "models.failed" || !message.Contains("WrapperFailureModel")
            || !message.Contains(nameof(WrapperFailureModel.Entry)) || !message.Contains(a.Id)
            || !message.Contains(target.Module.ModuleVersionId.ToString()) || !message.Contains("token=0x"))
            throw new Exception("Missing model target or patch evidence: " + message);
        if (Harmony.GetPatchInfo(target)!.Owners.Contains(ShoujoKageki.Core.V1.CoreApi.ModId + ".ModelExecution"))
            throw new Exception("A failing installation left a Core patch registered.");
    }
    finally
    {
        WrapperFailureModel.Fail = false;
    }
});
Environment.ExitCode=failures==0?0:1;
public interface IGeneratedHook {Task Execute();}
public sealed class CallbackModel:AbstractModel,IGeneratedHook {
 public override bool ShouldReceiveCombatHooks=>true;public int CallbackRuns;
 private Func<Player,decimal,Task> Callback=>async delegate {CallbackRuns++;await Task.CompletedTask;};
 public Task Entry()=>Callback(null!,1m);
 public Task ThrowsInvalid()=>Task.FromException(new InvalidProgramException("model-body"));
 [CompilerGenerated]public Task GeneratedEntry()=>Task.CompletedTask;
 [CompilerGenerated]Task IGeneratedHook.Execute()=>Task.CompletedTask;
 [CompilerGenerated]public override Task AfterModifyingGoldGained(Player player,decimal amount)=>Task.CompletedTask;
}
public sealed class CallbackDiscovery(Type? type = null):ICoreDiscovery{public IReadOnlyList<CoreModInfo> Mods=>[];public IReadOnlyList<CoreModelInfo> Models=>[new("callback","model","Fixture","1",type ?? typeof(CallbackModel))];public event Action? ModelsChanged{add{}remove{}}public void Refresh(){}}
public sealed class CallbackDiagnostics : ICoreDiagnostics
{
    public string? Code { get; private set; }
    public string? Message { get; private set; }
    public IReadOnlyList<CoreDiagnostic> Snapshot() => [];
    public event Action<CoreDiagnostic>? Reported { add { } remove { } }
    public void Report(DiagnosticSeverity severity, string source, string code, string message, Exception? error = null)
    {
        Code = code;
        Message = message;
        Console.WriteLine(code + " " + message);
    }
}

public sealed class WrapperFailureModel : AbstractModel
{
    public static bool Fail;
    public static readonly MissingMethodException Failure = new("Controlled failure when Harmony rebuilds the wrapper.");
    public override bool ShouldReceiveCombatHooks => true;
    public Task Entry() => Task.CompletedTask;

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        if (Fail) throw Failure;
        return instructions;
    }
}

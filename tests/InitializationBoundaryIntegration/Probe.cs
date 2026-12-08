using System.Reflection;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using ShoujoKageki.Core.V1;
using STS2RitsuLib.Cards;

[MegaCrit.Sts2.Core.Modding.ModInitializer(nameof(Initialize))]
public static class BoundaryFixture
{
    public static void Initialize()
    {
        CardOnPlayHook.RegisterGlobalListener(new PlayListener());
        var tree=(SceneTree)Engine.GetMainLoop();
        RenderingServer.ViewportSetUpdateMode(tree.Root.GetViewportRid(),RenderingServer.ViewportUpdateMode.Always);
        tree.ProcessFrame+=()=>RenderingServer.ForceDraw(false);
    }
}
public sealed class PlayListener : ICardOnPlayHookListener
{
    public Task<bool> BeforeCardOnPlay(BeforeCardOnPlayContext context)
    {if(BoundaryCommand.Active&&context.CardPlay.Card==BoundaryCommand.Card)BoundaryCommand.Order.Add("before");return Task.FromResult(false);}
    public Task AfterCardOnPlay(AfterCardOnPlayContext context)
    {if(BoundaryCommand.Active&&context.CardPlay.Card==BoundaryCommand.Card)BoundaryCommand.Order.Add("after");return Task.CompletedTask;}
}
public sealed class BoundaryCommand : AbstractConsoleCmd
{
    public override string CmdName=>"core_boundary";
    public override string Args=>"arm|report|status";
    public override string Description=>"Directed Core initialization boundary checks.";
    public override bool IsNetworked=>false;
    public static bool Active;
    public static CardModel? Card;
    public static readonly List<string> Order=[];
    private static IDisposable? _route,_effect;
    public override CmdResult Process(Player? player,string[] args)
    {
        var action=args.FirstOrDefault();
        if(action=="report")
        {
            Active=false;_route?.Dispose();_effect?.Dispose();
            return new(true,JsonSerializer.Serialize(new{order=Order}));
        }
        if(action=="status")
        {
            var scopes=CoreApi.Get<IModelMethodScopes>();
            var installed=(HashSet<MethodInfo>)AccessTools.Field(scopes.GetType(),"_patched").GetValue(scopes)!;
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("YuWanCard.Powers.InflationPower")).OfType<Type>().Single();
            return new(true,JsonSerializer.Serialize(new{generatedCallbackPatched=installed.Any(m=>m.DeclaringType==type&&m.Name=="<get_GoldGuard>b__6_2"),namedHookPatched=installed.Contains(AccessTools.Method(type,"AfterModifyingGoldGained")),installed=installed.Count}));
        }
        if(player==null)return new(false,"Run required");
        if(action!="arm")return new(false,"Unknown action");
        Card=PileType.Hand.GetPile(player).Cards.First(c=>c.Id.Entry=="KAREN_DEFEND");Order.Clear();Active=true;
        _route=CoreApi.Get<ICardPayloadRouting>().Register((CardPayloadMiddleware)(async(card,choice,play,next)=>{
            if(Active&&card==Card)Order.Add("middleware-before");
            await next.Bind(card)(choice,play);
            if(Active&&card==Card)Order.Add("middleware-after");
        }),_=>null);
        _effect=CoreApi.Get<IModelMethodScopes>().Register(AccessTools.Method(Card.GetType(),"OnPlay",[typeof(PlayerChoiceContext),typeof(CardPlay)]),model=>{if(Active&&ReferenceEquals(model,Card))Order.Add("effect");return null;});
        return new(true,JsonSerializer.Serialize(new{card=Card.Id.Entry}));
    }
}

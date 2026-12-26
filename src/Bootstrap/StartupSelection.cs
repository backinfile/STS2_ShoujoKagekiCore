using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;

#if CORE_SELECTOR
namespace ShoujoKageki.Core.Selector;
#else
namespace ShoujoKageki.Core.Bootstrap;
#endif

internal static class StartupSelection
{
    internal const string ModId = "ShoujoKagekiCore";
    internal const string CoordinationKey = "ShoujoKagekiAijoCore.BootstrapProtocol1";
    internal const string IdentityKey = CoordinationKey + ".ModId";
    internal const string SelectionKey = CoordinationKey + ".SelectedBundle";

    internal static bool DependsOnCore(Mod mod) => mod.manifest?.dependencies?.Any(d => d.id == ModId) == true;
    internal static bool Eligible(Mod mod) => mod.state is ModLoadState.None or ModLoadState.DisabledDuplicate;

    internal static string? DisplayName(Mod? mod)
    {
        var name = mod?.manifest?.name;
        return string.IsNullOrWhiteSpace(name) ? mod?.manifest?.id : name;
    }

    // Protocol 1's ready flag is also set by hosts that load their own extra_dlls.
    // Check the game binding, not the version on the discovered Core manifest.
    internal static Assembly RequireReadyHost(BundleCandidate selected, BundleTarget target)
    {
        var context = AssemblyLoadContext.GetLoadContext(typeof(StartupSelection).Assembly)!;
        Assembly? Bound(string relative)
        {
            var name = AssemblyName.GetAssemblyName(BundleSelection.ResolvePath(selected.Root, relative)).Name;
            return context.Assemblies.SingleOrDefault(a => !a.IsDynamic && a.GetName().Name == name);
        }
        bool Matches(Assembly? actual, string relative)
        {
            if (actual == null || string.IsNullOrEmpty(actual.Location)) return false;
            using var stream = File.OpenRead(actual.Location);
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(selected.Bundle.Files[relative], StringComparison.OrdinalIgnoreCase))
                return false;
            stream.Position = 0;
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            return actual.ManifestModule.ModuleVersionId == metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
        }

        var api = Bound(selected.Bundle.ApiAssembly);
        var runtime = Bound(target.Assembly);
        var entry = runtime?.GetType("ShoujoKageki.Core.Runtime.RuntimeEntry");
        var host = entry?.GetProperty("Context")?.GetValue(null);
        var release = host?.GetType().GetProperty("ReleaseVersion")?.GetValue(host) as string;
        var fingerprint = entry?.GetProperty("Fingerprint")?.GetValue(null) as string;
        if (AppDomain.CurrentDomain.GetData(IdentityKey) as string == ModId
            && release == selected.Bundle.ReleaseVersion && fingerprint == selected.Fingerprint
            && Matches(api, selected.Bundle.ApiAssembly) && Matches(runtime, target.Assembly)
            && api!.GetType("ShoujoKageki.Core.V1.CoreApi")?.GetProperty("IsReady")?.GetValue(null) is true)
            return runtime!;

        var owner = ModManager.Mods.FirstOrDefault(m => m.state == ModLoadState.Loaded
            && !string.IsNullOrEmpty(m.path) && !string.IsNullOrEmpty(api?.Location)
            && Path.TrimEndingDirectorySeparator(Path.GetFullPath(m.path)).Equals(
                Path.GetDirectoryName(api.Location), StringComparison.OrdinalIgnoreCase));
        var ownerId = owner?.manifest?.id;
        var ownerName = DisplayName(owner);
        var coreName = DisplayName(ModManager.Mods.FirstOrDefault(m => m.manifest?.id == ModId)) ?? ModId;
        var order = string.IsNullOrWhiteSpace(ownerId) || ownerId == ModId
            ? "请更新或移除冲突的 Core 副本"
            : $"请将「{coreName}」排在「{ownerName}」之前";
        new Logger(ModId, LogType.Generic).Error($"[Core binding] owner={ownerId}, ownerName={ownerName}, release={release}, fingerprint={fingerprint}, " +
            $"API MVID={api?.ManifestModule.ModuleVersionId}, Runtime MVID={runtime?.ManifestModule.ModuleVersionId}, expected={selected.Fingerprint}.");
        throw new InvalidOperationException($"已启动的 Core {release ?? "未知"} 与选定的 {selected.Bundle.ReleaseVersion} 不匹配。{order}并重启游戏。");
    }

    internal static (List<CoreRequirements>, string) ReadRequirements()
    {
        var requirements = new List<CoreRequirements>();
        var minimumRelease = "1.0.0";
        foreach (var role in ModManager.Mods.Where(x => x.state is ModLoadState.None or ModLoadState.Loaded && DependsOnCore(x)))
        {
            var dependency = role.manifest!.dependencies!.First(x => x.id == ModId);
            if (dependency.minVersion != null && SemVersion.Parse(dependency.minVersion).CompareTo(SemVersion.Parse(minimumRelease)) > 0) minimumRelease = dependency.minVersion;
            var path = Path.Combine(role.path, "core.requirements");
            if (!File.Exists(path)) throw new InvalidDataException($"{role.manifest.id} 缺少 core.requirements，请重新安装完整角色包。");
            var requirement = BundleSelection.Read<CoreRequirements>(path);
            if (requirement.ModId != role.manifest.id) throw new InvalidDataException($"{role.manifest.id} 的 Core 需求身份不一致。");
            requirements.Add(requirement);
        }
        return (requirements, minimumRelease);
    }

    internal static string DetectRuntimeTarget()
    {
        var choice = typeof(PlayerChoiceContext);
        var owner = choice.GetProperty("OwnerId");
        var action = choice.GetProperty("GameActionType");
        var parameters = owner == null ? new[] { typeof(PlayerChoiceOptions) } : [typeof(Player), typeof(PlayerChoiceOptions)];
        var begun = choice.GetMethod("SignalPlayerChoiceBegun", parameters);
        var ended = choice.GetMethod("SignalPlayerChoiceEnded", Type.EmptyTypes);
        if (begun is not { IsAbstract: true } || begun.ReturnType != typeof(Task)
            || ended is not { IsAbstract: true } || ended.ReturnType != typeof(Task)
            || (owner != null && (owner.PropertyType != typeof(ulong?) || owner.GetMethod is not { IsAbstract: true }
                || choice.GetProperty("ModelStack")?.PropertyType != typeof(IEnumerable<AbstractModel>)))
            || (action != null && (owner == null || Nullable.GetUnderlyingType(action.PropertyType)?.Name != "GameActionType"
                || action.GetMethod is not { IsAbstract: true })))
            throw new NotSupportedException("Unsupported PlayerChoiceContext ABI (OwnerId, GameActionType, ModelStack or choice signals).");

        var card = typeof(CardModel);
        var result = owner == null
            ? AccessTools.Method(card, "GetResultPileTypeForCardPlay", Type.EmptyTypes)
            : AccessTools.Method(card, "GetResultLocationForCardPlay", Type.EmptyTypes);
        if (result == null || (owner == null ? result.ReturnType != typeof(PileType) : result.ReturnType.Name != "CardLocation"))
            throw new NotSupportedException("Unsupported CardModel play result ABI.");
        return action != null ? "beta" : owner != null ? "main" : "stable";
    }
}

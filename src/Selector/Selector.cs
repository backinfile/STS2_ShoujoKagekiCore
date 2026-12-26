using System.Runtime.InteropServices;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using static ShoujoKageki.Core.Selector.StartupSelection;

namespace ShoujoKageki.Core.Selector;

[ModInitializer(nameof(Initialize))]
public static class Selector
{
    private static readonly Logger Log = new(BundleSelection.SelectorId, LogType.Generic);

    public static void Initialize()
    {
        lock (AppDomain.CurrentDomain)
        {
            var mods = ModManager.Mods;
            foreach (var duplicate in mods.Where(m => m.manifest?.id == BundleSelection.SelectorId
                         && m.state == ModLoadState.None).Skip(1))
                duplicate.state = ModLoadState.DisabledDuplicate;
            if (!mods.Any(m => m.manifest?.id == ModId && m.state is ModLoadState.None or ModLoadState.Loaded)) return;
            try
            {
                Select(mods);
            }
            catch (Exception error)
            {
                // An old Core can already have returned from its initializer with an unchecked ready flag.
                foreach (var mod in mods.Where(m => (m.state is ModLoadState.None or ModLoadState.Loaded)
                             && (m.manifest?.id == ModId || DependsOnCore(m)
                                 || (m.state == ModLoadState.None && m.manifest?.id == BundleSelection.ApiModId))))
                    mod.state = ModLoadState.Failed;
                Log.Error($"[Core selection] failed: {error}");
                var config = Type.GetType("BaseLib.Config.ModConfig+ModConfigLogger, BaseLib");
                (config?.GetProperty("PendingUserMessages")?.GetValue(null) as IList<string>)?.Add(
                    $"Core 版本选择失败。{error.GetBaseException().Message}");
                throw;
            }
        }
    }

    private static void Select(IReadOnlyList<Mod> mods)
    {
        var game = ReleaseInfoManager.Instance?.SemVer?.ToString() ?? "unknown";
        var baseLib = mods.First(m => m.manifest?.id == "BaseLib" && m.state == ModLoadState.Loaded);
        var (requirements, minimum) = ReadRequirements();
        var abi = DetectRuntimeTarget();
        var active = mods.SingleOrDefault(m => m.manifest?.id == ModId && m.state == ModLoadState.Loaded);
        if (active != null)
            Log.Warn("[Core selection] Core 已先于版本选择加载，本次只能验证已绑定的版本。请更新旧包或把 Core 版本选择移到 Core 和 Core API V1 前。");
        var candidates = new Dictionary<BundleCandidate, Mod>();
        foreach (var mod in mods.Where(m => m.manifest?.id == ModId && (active == null ? Eligible(m) : m == active)))
        {
            try
            {
                var candidate = BundleSelection.Validate(mod.path, mod.modSource.ToString());
                if (candidate.Bundle.ManifestLoading && candidate.Bundle.Targets.ContainsKey(abi))
                    candidates.Add(candidate, mod);
            }
            catch (Exception error) { Log.Warn($"[Core candidate rejected] {mod.modSource} {error.Message}"); }
        }
        var selected = BundleSelection.Select(candidates.Keys, requirements, game, baseLib.manifest!.version ?? "0.0.0", minimum, abi);
        if (AppDomain.CurrentDomain.GetData(CoordinationKey) as string == "ready")
            RequireReadyHost(selected, selected.Bundle.Targets[abi]);
        else if (active != null)
            throw new InvalidOperationException("先前加载的 Core 初始化失败，请更新 Core 并重启游戏。");

        if (selected.Bundle.WorkshopBranch == BundleSelection.PublicBranch)
        {
            var apiDir = Path.GetDirectoryName(BundleSelection.ResolvePath(selected.Root, selected.Bundle.ApiAssembly))!;
            var api = mods.FirstOrDefault(m => m.manifest?.id == BundleSelection.ApiModId
                && (Eligible(m) || m.state == ModLoadState.Loaded)
                && Path.TrimEndingDirectorySeparator(Path.GetFullPath(m.path)).Equals(apiDir, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("请启用选定 Core 随包的 Core API V1。");
            Activate(mods, BundleSelection.ApiModId, api);
        }
        Activate(mods, ModId, candidates[selected]);
        AppDomain.CurrentDomain.SetData(SelectionKey, selected.Fingerprint);
        Log.Info($"[Core selection] core={selected.Bundle.ReleaseVersion}, target={abi}, candidates={candidates.Count}, " +
            $"fingerprint={selected.Fingerprint}, alreadyLoaded={active != null}.");
    }

    internal static void Activate(IReadOnlyList<Mod> mods, string id, Mod winner)
    {
        var first = mods.First(m => m.manifest?.id == id);
        if (first != winner)
        {
            // Dependencies resolve the first entry by ID. Keep its slot and move the complete
            // discovered Mod (including storage and Workshop identity), never just its path.
            if (mods is not List<Mod> list || first.state != ModLoadState.None || !Eligible(winner)
                || winner.manifest?.id != id)
                throw new InvalidOperationException($"{id} 已提前绑定或加载顺序不兼容。请将 Core 版本选择排在 Core 和 Core API V1 之前并重启游戏。");
            var destination = list.IndexOf(first);
            var source = list.IndexOf(winner);
            if (source <= destination) throw new InvalidOperationException($"Invalid candidate order for {id}.");
            // ModManager is iterating this list. Only exchange two future slots, without resizing it.
            var slots = CollectionsMarshal.AsSpan(list);
            (slots[destination], slots[source]) = (winner, first);
            winner.state = ModLoadState.None;
        }
        if (winner.state is not (ModLoadState.None or ModLoadState.Loaded))
            throw new InvalidOperationException($"请启用 {id}。");
        foreach (var other in mods.Where(m => m != winner && m.manifest?.id == id && Eligible(m)))
            other.state = ModLoadState.DisabledDuplicate;
    }
}

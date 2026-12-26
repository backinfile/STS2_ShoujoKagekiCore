using MegaCrit.Sts2.Core.Modding;
using ShoujoKageki.Core.Selector;

Mod Entry(string id, ModLoadState state = ModLoadState.None) => new() { manifest = new() { id = id }, state = state };
var host = Entry("ExampleMod");
host.manifest!.name = "角色全名 ExampleMod";
if (StartupSelection.DisplayName(host) != "角色全名 ExampleMod")
    throw new InvalidOperationException("Conflict prompt must use the full manifest name.");
host.manifest.name = " ";
if (StartupSelection.DisplayName(host) != "ExampleMod")
    throw new InvalidOperationException("A blank name must fall back to the mod ID.");
Console.WriteLine("PASS conflict prompt uses the full display name or mod ID");

foreach (var id in new[] { StartupSelection.ModId, BundleSelection.ApiModId })
{
    foreach (var state in new[] { ModLoadState.None, ModLoadState.DisabledDuplicate })
    {
        var selector = Entry(BundleSelection.SelectorId);
        var loser = Entry(id);
        var winner = Entry(id, state);
        var disabled = Entry(id, ModLoadState.Disabled);
        var role = Entry("Role");
        var mods = new List<Mod> { selector, loser, role, winner, disabled };
        var visited = new List<Mod>();
        // Mirror the game's live foreach and its dependency lookup by first manifest ID.
        foreach (var mod in mods)
        {
            if (mod.state != ModLoadState.None) continue;
            if (mod == selector) Selector.Activate(mods, id, winner);
            if (mod == role && mods.First(m => m.manifest!.id == id).state != ModLoadState.Loaded)
                throw new InvalidOperationException("Role cannot resolve the selected dependency.");
            mod.state = ModLoadState.Loaded;
            visited.Add(mod);
        }
        if (!visited.SequenceEqual([selector, winner, role]) || loser.state != ModLoadState.DisabledDuplicate
            || disabled.state != ModLoadState.Disabled || mods[2] != role)
            throw new InvalidOperationException("Unexpected dependency order or duplicate state.");
    }
    foreach (var state in new[] { ModLoadState.Loaded, ModLoadState.Failed, ModLoadState.Disabled })
    {
        var first = Entry(id, state);
        var pending = Entry(id);
        var mods = new List<Mod> { first, pending };
        try { Selector.Activate(mods, id, pending); }
        catch (InvalidOperationException) when (mods[0] == first && first.state == state) { continue; }
        throw new InvalidOperationException("Replaced an ineligible entry.");
    }
    Console.WriteLine($"PASS {id} selection during native iteration and immutable entry states");
}

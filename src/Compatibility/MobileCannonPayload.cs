using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ShoujoKageki.Core.Runtime;

/// <summary>Let the mobile importer preserve the init-only setters used by Aetheroth's card methods.</summary>
internal static class MobileCannonPayload
{
    private static MethodInfo[] _setters = [];

    internal static void Install(Harmony harmony)
    {
        if (_setters.Length != 0) return;
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var filter = assemblies.FirstOrDefault(a => a.GetName().Name == "STS2Mobile")
            ?.GetType("STS2Mobile.HarmonyMethodReferenceImporterShim")
            ?.GetMethod("IsSupportedMethod", BindingFlags.Static | BindingFlags.NonPublic, [typeof(MethodBase)]);
        if (filter?.ReturnType != typeof(bool)) return;

        var payload = assemblies.FirstOrDefault(a => a.GetName().Name == "Aetheroth")
            ?.GetType("Aetheroth.AetherothCode.StarArray.CannonPayload");
        if (payload == null) return;

        // The launcher already restores modreq on both import paths, but filters out mod assemblies.
        var supported = filter.CreateDelegate<Func<MethodBase, bool>>();
        var setters = payload.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.IsSpecialName && (m.Name is "set_Kind" or "set_TitleKey")
                && m.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) && !supported(m))
            .ToArray();
        if (setters.Length == 0) return;
        harmony.Patch(filter, postfix: new HarmonyMethod(typeof(MobileCannonPayload), nameof(IncludeSetter)));
        _setters = setters;
    }

    private static void IncludeSetter(MethodBase __0, ref bool __result)
    {
        if (!__result && __0 is MethodInfo method && _setters.Contains(method)) __result = true;
    }
}

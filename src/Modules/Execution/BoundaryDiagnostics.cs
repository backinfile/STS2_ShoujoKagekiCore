using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ShoujoKageki.Core.Runtime.Modules.Execution;

internal static class BoundaryDiagnostics
{
    private const string ModelPatchContext = "ShoujoKagekiCore.ModelPatch";

    internal static void AttachModelPatchContext(Exception error, MethodInfo target)
    {
        var context = $"Model patch target={target.DeclaringType?.FullName}::{target} " +
            $"({target.Module.Assembly.GetName().FullName}, mvid={target.Module.ModuleVersionId}, token=0x{target.MetadataToken:X8}).";
        try
        {
            var entry = AccessTools.DeclaredMethod(typeof(PatchProcessor), nameof(PatchProcessor.Patch), Type.EmptyTypes);
            context += $" Target patches={DescribePatches(target)}.";
            context += $" Harmony PatchProcessor.Patch patches={DescribePatches(entry)}.";
        }
        catch (Exception inspectionError)
        {
            context += $" Patch inspection failed ({inspectionError.GetType().Name}).";
        }
        error.Data[ModelPatchContext] = context;
    }

    internal static string? GetModelPatchContext(Exception error) => error.Data[ModelPatchContext] as string;

    private static string DescribePatches(MethodBase method)
    {
        var patches = Harmony.GetPatchInfo(method);
        if (patches == null) return "[]";
        var entries = patches.Prefixes.Select(patch => DescribePatch("prefix", patch))
            .Concat(patches.Postfixes.Select(patch => DescribePatch("postfix", patch)))
            .Concat(patches.Transpilers.Select(patch => DescribePatch("transpiler", patch)))
            .Concat(patches.Finalizers.Select(patch => DescribePatch("finalizer", patch)));
        return $"[{string.Join("; ", entries)}]";
    }

    private static string DescribePatch(string kind, Patch patch)
        => $"{kind} {patch.owner}:{Describe(patch.PatchMethod)}";

    internal static InvalidOperationException Mismatch(string message, MethodBase target,
        IEnumerable<CodeInstruction> instructions)
    {
        var patches = Harmony.GetPatchInfo(target)?.Transpilers
            .Select(patch => $"{patch.owner}:{Describe(patch.PatchMethod)}:priority={patch.priority}") ?? [];
        var calls = instructions.Where(instruction => instruction.opcode == OpCodes.Call
                || instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Calli)
            .Select(instruction => instruction.operand is MethodBase method ? Describe(method) : instruction.ToString())
            .Distinct().Take(48);
        return new InvalidOperationException($"{message} Target={Describe(target)}; " +
            $"transpilers=[{string.Join("; ", patches)}]; calls=[{string.Join("; ", calls)}]; " +
            $"coreFingerprint={RuntimeEntry.Fingerprint}");
    }

    private static string Describe(MethodBase method)
        => $"{method.DeclaringType?.FullName}.{method.Name}" +
            $" ({method.Module.Assembly.GetName().Name}, mvid={method.Module.ModuleVersionId})";
}

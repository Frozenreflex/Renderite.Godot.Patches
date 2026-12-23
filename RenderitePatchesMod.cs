using System.Collections.Generic;
using System.Reflection;
using FrooxEngine;
using HarmonyLib;
using Renderite.Shared;
using ResoniteModLoader;

namespace Renderite.Godot.Patches;

public class RenderitePatchesMod : ResoniteMod
{
    public override string Name => "RenderitePatchesMod";
    public override string Author => "Frozenreflex and dfgHiatus";
    public override string Version => "1.0.1";

    public override void OnEngineInit()
    {
        var harmony = new Harmony("Renderite.Godot.Patches");
        if (Engine.Current.RenderSystem.RendererName != "Renderite.Godot")
        {
            Msg("Renderer is not Renderite.Godot, skip patch!");
            return;
        }

        harmony.PatchAll(typeof(RenderitePatchesMod).Assembly);
    }
}

[HarmonyPatch(typeof(Shader))]
public static class ShaderPatches
{
    // On .NET 11 Resonite builds, LoadTargetVariant is compiled as a runtime-async method:
    // there is no compiler-generated state machine / MoveNext, so the body lives in the method itself.
    // Older builds still use a state machine, so patch whichever exists.
    private static MethodBase TargetMethod()
    {
        var method = AccessTools.Method(typeof(Shader), "LoadTargetVariant");
        var stateMachine = method.GetCustomAttribute<System.Runtime.CompilerServices.AsyncStateMachineAttribute>();
        return stateMachine != null
            ? AccessTools.Method(stateMachine.StateMachineType, "MoveNext")
            : method;
    }

    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> LoadTargetVariantTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var codeMatcher = new CodeMatcher(instructions);

        var field = typeof(ShaderUpload).GetField(nameof(ShaderUpload.file));

        var loadThis = __originalMethod.Name == "MoveNext"
            ? CodeInstruction.LoadLocal(1)
            : CodeInstruction.LoadArgument(0);

        codeMatcher
            .MatchStartForward(CodeMatch.StoresField(field))
            .ThrowIfInvalid("Could not find store to ShaderUpload.file in Shader.LoadTargetVariant")
            .RemoveInstruction()
            .InsertAndAdvance(loadThis,
                CodeInstruction.Call(() => InsertNewPath(default, default, default)));

        return codeMatcher.Instructions();
    }

    private static void InsertNewPath(ShaderUpload upload, string originalString, Shader shader)
    {
        // ReSharper disable once PossibleInvalidOperationException
        var variant = shader.VariantIndex.Value;
        var keywords = shader.Metadata.UniqueKeywords;
        var usedKeywords = new List<string>(keywords.Count);
        for (var i = 0; i < keywords.Count; i++)
        {
            var mask = 1u << i;
            if ((variant & mask) > 0) usedKeywords.Add(keywords[i]);
        }

        upload.file = $"{shader.Metadata.SourceFile.FileName.Replace(".shader", "")} {string.Join(" ", usedKeywords)}";
    }
}
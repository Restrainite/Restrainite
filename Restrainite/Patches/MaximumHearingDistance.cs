using System.Reflection;
using System.Reflection.Emit;
using Awwdio;
using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;
using Restrainite.RestrictionTypes.Base;
using AudioOutput = FrooxEngine.AudioOutput;

namespace Restrainite.Patches;

[HarmonyPatch]
internal static class MaximumHearingDistance
{
    private static readonly MethodInfo? SphereAudioShapeUpdateMethod =
        AccessTools.Method(typeof(SphereAudioShape), nameof(SphereAudioShape.Update),
            [typeof(ChangesBatch), typeof(float), typeof(float), typeof(AudioRolloffCurve)]);

    private static readonly MethodInfo UpdateSphereAudioShapeMethod =
        AccessTools.Method(typeof(MaximumHearingDistance), nameof(UpdateSphereAudioShape));

    internal static void Initialize()
    {
        if (SphereAudioShapeUpdateMethod == null)
        {
            ResoniteMod.Error(RestrainiteMod.LogReportUrl + " Failed to find method SphereAudioShape.Update");
            RestrainiteMod.SuccessfullyPatched = false;
            return;
        }

        Restrictions.MaximumHearingDistance.OnChanged += OnChanged;
        Restrictions.AlwaysHearSelectedUsers.OnChanged += OnChanged;
    }

    private static void OnChanged(IRestriction restriction)
    {
        PreventHearing.MarkAudioOutputsDirty(restriction);
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(AudioOutput), "UpdateNativeOutput")]
    private static IEnumerable<CodeInstruction> AudioOutput_UpdateNativeOutput_Transpiler(
        IEnumerable<CodeInstruction> instructions)
    {
        var replaced = 0;
        foreach (var instruction in instructions)
        {
            if (SphereAudioShapeUpdateMethod != null && instruction.Calls(SphereAudioShapeUpdateMethod))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction)
                    .MoveBlocksFrom(instruction);
                yield return new CodeInstruction(OpCodes.Call, UpdateSphereAudioShapeMethod);
                replaced++;
                continue;
            }

            yield return instruction;
        }

        if (replaced == 1) yield break;
        ResoniteMod.Error(RestrainiteMod.LogReportUrl +
                          $" Expected one call to SphereAudioShape.Update in AudioOutput.UpdateNativeOutput, found {replaced}");
        RestrainiteMod.SuccessfullyPatched = false;
    }

    private static void UpdateSphereAudioShape(
        SphereAudioShape shape,
        ChangesBatch batch,
        float minDistance,
        float maxDistance,
        AudioRolloffCurve curve,
        AudioOutput audioOutput)
    {
        if (Restrictions.MaximumHearingDistance.IsRestricted && !IsAlwaysHearingSelectedUsers(audioOutput))
        {
            var restrictedDistance = Restrictions.MaximumHearingDistance.LowestFloat.Value;
            if (!float.IsNaN(restrictedDistance))
            {
                if (restrictedDistance < maxDistance)
                {
                    maxDistance = restrictedDistance;
                    if (minDistance > maxDistance) minDistance = maxDistance * 0.99f;
                }

                if (curve is AudioRolloffCurve.LogarithmicInfinite or AudioRolloffCurve.LogarithmicClamped)
                    curve = AudioRolloffCurve.LogarithmicFadeOff;
            }
        }

        shape.Update(batch, minDistance, maxDistance, curve);
    }

    private static bool IsAlwaysHearingSelectedUsers(AudioOutput audioOutput)
    {
        var activeUserId = audioOutput.Slot?.ActiveUser?.UserID;
        if (activeUserId is null || audioOutput.AudioTypeGroup.Value != AudioTypeGroup.Voice) return false;
        return Restrictions.AlwaysHearSelectedUsers.IsRestricted &&
               Restrictions.AlwaysHearSelectedUsers.StringSet.Contains(activeUserId);
    }
}
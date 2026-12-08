using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ModTek.Common;
using ModTek.Util;
using MonoMod.Core.Platforms;

namespace ModTek.Features.CoreClrInlining;

// Tracks Harmony wrapper builds during mod loading on CoreCLR so imperative/dynamic patches
// where a caller was patched before its callee can be surgically rebuilt after FinishedLoadingMods.
// Declarative [HarmonyPatch] targets are pre-marked earlier by CoreClrInliningPrescanner in the preloader.
internal static class CoreClrInliningFix
{
    private static readonly Dictionary<MethodBase, int> FirstPatchSeq = new();
    private static readonly Dictionary<MethodBase, int> LastBuildSeq = new();
    private static readonly Dictionary<MethodBase, MethodBase[]> CalleesOf = new();

    private static Harmony _trackerHarmony;
    private static int _seq;

    internal static void Install()
    {
        if (Environment.Version.Major < 5 || !ModTek.Config.HarmonyCoreClrInliningFix || _trackerHarmony != null)
        {
            return;
        }

        _trackerHarmony = new Harmony("io.github.mpstark.ModTek.CoreClrCompat");
        _trackerHarmony.PatchAll(typeof(UpdateWrapperPatch));
    }

    internal static void RebuildAffectedCallers()
    {
        if (_trackerHarmony == null)
        {
            return;
        }

        // Unhook first so rebuilds don't re-enter the tracker and no permanent hook remains after mod load.
        _trackerHarmony.UnpatchSelf();
        _trackerHarmony = null;

        var sw = Stopwatch.StartNew();
        var callersToRebuild = new List<MethodBase>();
        var calleesToDisable = new HashSet<MethodBase>();
        var skippedPreMarkedPairs = 0;

        foreach (var entry in CalleesOf)
        {
            var caller = entry.Key;
            var callees = entry.Value;
            if (callees.Length == 0 || !LastBuildSeq.TryGetValue(caller, out var callerLastSeq))
            {
                continue;
            }

            var needsRebuild = false;
            foreach (var callee in callees)
            {
                if (!FirstPatchSeq.TryGetValue(callee, out var calleeFirstSeq) || callerLastSeq >= calleeFirstSeq)
                {
                    continue;
                }

                if (CoreClrInliningState.PreMarkedMethods.Contains(callee))
                {
                    skippedPreMarkedPairs++;
                    continue;
                }

                calleesToDisable.Add(callee);
                needsRebuild = true;
            }

            if (needsRebuild)
            {
                callersToRebuild.Add(caller);
            }
        }

        var checkedCallers = CalleesOf.Count;
        FirstPatchSeq.Clear();
        LastBuildSeq.Clear();
        CalleesOf.Clear();

        var newlyDisabled = 0;
        foreach (var callee in calleesToDisable)
        {
            if (TryDisableInlining(callee))
            {
                newlyDisabled++;
            }
        }

        var rebuilt = 0;
        var failed = 0;
        if (callersToRebuild.Count > 0)
        {
            var rebuildHarmony = new Harmony("io.github.mpstark.ModTek.CoreClrCallerRebuild");
            foreach (var caller in callersToRebuild)
            {
                try
                {
                    rebuildHarmony.Patch(caller);
                    rebuilt++;
                }
                catch (Exception e)
                {
                    failed++;
                    Log.Main.Warning?.Log($"CoreClrInliningFix: Failed to rebuild caller {caller.DeclaringType?.FullName}.{caller.Name}.", e);
                }
            }
        }

        CoreClrInliningState.PreMarkedMethods.Clear();
        sw.Stop();
        Log.Main.Info?.Log(
            $"CoreClrInliningFix: Checked {checkedCallers} patched caller(s), rebuilt {rebuilt} affected caller(s)" +
            (failed > 0 ? $" ({failed} failed)" : string.Empty) +
            $", marked {newlyDisabled} un-prescanned callee(s), skipped {skippedPreMarkedPairs} pre-marked pair(s) ({sw.ElapsedMilliseconds} ms)."
        );
    }

    private static bool TryDisableInlining(MethodBase method)
    {
        if (method == null
            || method.IsAbstract
            || method.IsGenericMethodDefinition
            || method.DeclaringType?.IsGenericTypeDefinition == true
            || !CoreClrInliningState.PreMarkedMethods.Add(method))
        {
            return false;
        }

        try
        {
            return PlatformTriple.Current.TryDisableInlining(method);
        }
        catch (Exception e)
        {
            Log.Main.Warning?.Log($"CoreClrInliningFix: TryDisableInlining failed for {method.DeclaringType?.FullName}.{method.Name}.", e);
            return false;
        }
    }

    private static class UpdateWrapperPatch
    {
        [HarmonyPatch(typeof(PatchFunctions), nameof(PatchFunctions.UpdateWrapper))]
        [HarmonyPostfix]
        private static void Postfix(MethodBase original)
        {
            if (original == null)
            {
                return;
            }

            var seq = ++_seq;
            if (!FirstPatchSeq.ContainsKey(original))
            {
                FirstPatchSeq[original] = seq;
            }
            LastBuildSeq[original] = seq;

            if (!CalleesOf.ContainsKey(original))
            {
                CalleesOf[original] = ScanDirectCallees(original);
            }
        }
    }

    private static MethodBase[] ScanDirectCallees(MethodBase original)
    {
        try
        {
            var instructions = PatchProcessor.ReadMethodBody(original);
            if (instructions == null)
            {
                return Array.Empty<MethodBase>();
            }

            HashSet<MethodBase> callees = null;
            foreach (var kv in instructions)
            {
                if ((kv.Key == OpCodes.Call || kv.Key == OpCodes.Callvirt || kv.Key == OpCodes.Newobj)
                    && kv.Value is MethodBase callee
                    && callee != original)
                {
                    callees ??= new HashSet<MethodBase>();
                    callees.Add(callee);
                }
            }

            if (callees == null)
            {
                return Array.Empty<MethodBase>();
            }

            var result = new MethodBase[callees.Count];
            callees.CopyTo(result);
            return result;
        }
        catch
        {
            return Array.Empty<MethodBase>();
        }
    }
}

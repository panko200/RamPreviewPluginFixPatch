using HarmonyLib;
using System;
using System.Reflection;

namespace RamPreviewPluginFixPatch.Patches
{
    public static class TimelineSourcePatchEx
    {
        public static void Apply(Harmony harmony)
        {
            Type? type = PatchState.FindType("RamPreviewPlugin.TimelineSourcePatch");
            if (type == null) return;

            MethodInfo? prefixUpdate = type.GetMethod("PrefixUpdate", BindingFlags.NonPublic | BindingFlags.Static);
            if (prefixUpdate != null)
            {
                MethodInfo prefix = typeof(TimelineSourcePatchEx).GetMethod(nameof(PrefixUpdatePatch), BindingFlags.NonPublic | BindingFlags.Static)!;
                harmony.Patch(prefixUpdate, new HarmonyMethod(prefix));
            }
        }

        private static bool PrefixUpdatePatch(ref bool __result)
        {
            if (PatchState.IsBackgroundRenderingThread)
            {
                __result = true;
                return false; // Skip original PrefixUpdate if executing on background thread
            }
            return true;
        }
    }
}

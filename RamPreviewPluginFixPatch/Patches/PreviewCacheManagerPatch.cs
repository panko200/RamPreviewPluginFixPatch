using HarmonyLib;
using System;
using System.Reflection;

namespace RamPreviewPluginFixPatch.Patches
{
    public static class PreviewCacheManagerPatch
    {
        public static void Apply(Harmony harmony)
        {
            Type? type = PatchState.FindType("RamPreviewPlugin.PreviewCacheManager");
            if (type == null) return;

            MethodInfo? addCache = type.GetMethod("AddCache", BindingFlags.Public | BindingFlags.Instance);
            if (addCache != null)
            {
                MethodInfo prefix = typeof(PreviewCacheManagerPatch).GetMethod(nameof(PrefixAddCache), BindingFlags.NonPublic | BindingFlags.Static)!;
                harmony.Patch(addCache, new HarmonyMethod(prefix));
            }

            PropertyInfo? isFull = type.GetProperty("IsFull", BindingFlags.Public | BindingFlags.Instance);
            if (isFull?.GetMethod != null)
            {
                MethodInfo prefix = typeof(PreviewCacheManagerPatch).GetMethod(nameof(PrefixIsFull), BindingFlags.NonPublic | BindingFlags.Static)!;
                harmony.Patch(isFull.GetMethod, new HarmonyMethod(prefix));
            }

            MethodInfo? clear = type.GetMethod("Clear", BindingFlags.Public | BindingFlags.Instance);
            if (clear != null)
            {
                MethodInfo postfix = typeof(PreviewCacheManagerPatch).GetMethod(nameof(PostfixClear), BindingFlags.NonPublic | BindingFlags.Static)!;
                harmony.Patch(clear, postfix: new HarmonyMethod(postfix));
            }
        }

        private static bool PrefixAddCache(object __instance, long frame, int width, int height, byte[] data, ref bool __result)
        {
            try
            {
                Type type = __instance.GetType();
                PropertyInfo? totalBytesProp = type.GetProperty("TotalBytes", BindingFlags.Public | BindingFlags.Instance);
                long totalBytes = (long)(totalBytesProp?.GetValue(__instance) ?? 0L);

                long frameSize = (long)width * height * 4;
                if (totalBytes + frameSize > PatchState.Instance.MaxMemoryBytes)
                {
                    __result = false;
                    return false; // Cancel AddCache due to custom RAM limit
                }
            }
            catch { }
            return true;
        }

        private static bool PrefixIsFull(object __instance, ref bool __result)
        {
            try
            {
                Type type = __instance.GetType();
                PropertyInfo? totalBytesProp = type.GetProperty("TotalBytes", BindingFlags.Public | BindingFlags.Instance);
                long totalBytes = (long)(totalBytesProp?.GetValue(__instance) ?? 0L);

                __result = totalBytes >= PatchState.Instance.MaxMemoryBytes;
                return false; // Return custom IsFull check
            }
            catch { }
            return true;
        }

        private static void PostfixClear()
        {
            GC.Collect();
        }
    }
}

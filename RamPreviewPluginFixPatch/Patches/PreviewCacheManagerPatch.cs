using HarmonyLib;
using System;
using System.Collections;
using System.Reflection;

namespace RamPreviewPluginFixPatch.Patches
{
    public static class PreviewCacheManagerPatch
    {
        private static FieldInfo? _fCache;
        private static FieldInfo? _fLock;
        private static FieldInfo? _fTotalBytesBacking;
        private static ConstructorInfo? _ctorRawFrameData;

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
                if (_fCache == null)
                    _fCache = type.GetField("_cache", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_fLock == null)
                    _fLock = type.GetField("_lock", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_fTotalBytesBacking == null)
                    _fTotalBytesBacking = type.GetField("<TotalBytes>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

                object? lockObj = _fLock?.GetValue(__instance) ?? __instance;
                IDictionary? cacheDict = _fCache?.GetValue(__instance) as IDictionary;

                if (cacheDict == null) return true;

                lock (lockObj)
                {
                    if (cacheDict.Contains(frame))
                    {
                        __result = true;
                        return false; // Already cached
                    }

                    Type? rawFrameDataType = PatchState.FindType("RamPreviewPlugin.RawFrameData");
                    if (rawFrameDataType == null) return true;

                    if (_ctorRawFrameData == null)
                    {
                        _ctorRawFrameData = rawFrameDataType.GetConstructor(new Type[] { typeof(int), typeof(int), typeof(byte[]) });
                    }

                    if (_ctorRawFrameData == null) return true;

                    object rawFrameData = _ctorRawFrameData.Invoke(new object[] { width, height, data });
                    PropertyInfo? sizeProp = rawFrameDataType.GetProperty("Size", BindingFlags.Instance | BindingFlags.Public);
                    long size = (long)(sizeProp?.GetValue(rawFrameData) ?? ((long)width * height * 4));

                    PropertyInfo? totalBytesProp = type.GetProperty("TotalBytes", BindingFlags.Public | BindingFlags.Instance);
                    long totalBytes = (long)(totalBytesProp?.GetValue(__instance) ?? 0L);

                    if (totalBytes + size > PatchState.Instance.MaxMemoryBytes)
                    {
                        (rawFrameData as IDisposable)?.Dispose();
                        __result = false;
                        return false; // RAM limit reached
                    }

                    cacheDict[frame] = rawFrameData;
                    long newTotal = totalBytes + size;

                    if (_fTotalBytesBacking != null)
                    {
                        _fTotalBytesBacking.SetValue(__instance, newTotal);
                    }
                    else
                    {
                        PropertyInfo? pTotal = type.GetProperty("TotalBytes", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        pTotal?.SetValue(__instance, newTotal);
                    }

                    __result = true;
                    return false; // Completely replace original AddCache with custom RAM limit check
                }
            }
            catch
            {
                return true;
            }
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

using HarmonyLib;
using System;
using System.Reflection;
using YukkuriMovieMaker.Plugin;

namespace RamPreviewPluginFixPatch
{
    public class PatchPlugin : IPlugin
    {
        private static bool _isApplied = false;

        public string Name => "タドコロキャッシュ(patch)";

        public PatchPlugin()
        {
            ApplyPatches();
        }

        public static void ApplyPatches()
        {
            if (_isApplied) return;
            _isApplied = true;

            try
            {
                Harmony harmony = new Harmony("com.panko200.RamPreviewPluginFixPatch.patch");

                // Apply Harmony patches from executing assembly
                harmony.PatchAll(Assembly.GetExecutingAssembly());

                // Apply explicit patches on target RamPreviewPlugin types
                Patches.PreviewCacheManagerPatch.Apply(harmony);
                Patches.TimelineSourcePatchEx.Apply(harmony);
                Patches.TimelineVideoPlayerPatchExtensions.Apply(harmony);
                Patches.RamPreviewViewPatch.Apply(harmony);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PatchPlugin] Error applying patches: {ex}");
            }
        }
    }
}

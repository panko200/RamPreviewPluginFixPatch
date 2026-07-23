using HarmonyLib;
using SharpGen.Runtime;
using System;
using System.Numerics;
using System.Reflection;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace RamPreviewPluginFixPatch.Patches
{
    public static class TimelineVideoPlayerPatchExtensions
    {
        private static FieldInfo? _fRenderTarget;
        private static FieldInfo? _fDevicesAndContext;
        private static PropertyInfo? _pBackBuffer;
        private static PropertyInfo? _pDeviceContext;

        public static void Apply(Harmony harmony)
        {
            Type? coreType = PatchState.FindType("RamPreviewPlugin.RamPreviewCore");
            if (coreType != null)
            {
                PropertyInfo? isEnabledProp = coreType.GetProperty("IsEnabled", BindingFlags.Public | BindingFlags.Static);
                if (isEnabledProp?.SetMethod != null)
                {
                    MethodInfo postfix = typeof(TimelineVideoPlayerPatchExtensions).GetMethod(nameof(PostfixSetIsEnabled), BindingFlags.NonPublic | BindingFlags.Static)!;
                    harmony.Patch(isEnabledProp.SetMethod, postfix: new HarmonyMethod(postfix));
                }
            }

            Type? playerType = FindTimelineVideoPlayerType();
            if (playerType != null)
            {
                MethodInfo? drawMethod = AccessTools.Method(playerType, "Draw");
                if (drawMethod != null)
                {
                    MethodInfo postfix = typeof(TimelineVideoPlayerPatchExtensions).GetMethod(nameof(PostfixDrawRedBorder), BindingFlags.NonPublic | BindingFlags.Static)!;
                    harmony.Patch(drawMethod, postfix: new HarmonyMethod(postfix));
                }
            }
        }

        private static Type? FindTimelineVideoPlayerType()
        {
            Type? type = Assembly.GetEntryAssembly()?.GetType("YukkuriMovieMaker.Player.TimelineVideoPlayer");
            if (type != null) return type;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType("YukkuriMovieMaker.Player.TimelineVideoPlayer", false);
                if (type != null) return type;
            }
            return null;
        }

        private static FieldInfo? GetFieldFromHierarchy(Type? type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                FieldInfo? field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) return field;
            }
            return null;
        }

        private static void PostfixSetIsEnabled(bool value)
        {
            if (!value)
            {
                try
                {
                    Type? playerPatchType = PatchState.FindType("RamPreviewPlugin.TimelineVideoPlayerPatch");
                    playerPatchType?.GetMethod("ClearGpuCache", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, null);
                }
                catch { }
            }
        }

        private static void PostfixDrawRedBorder(object __instance)
        {
            if (!PatchState.Instance.IsRedBorderEnabled) return;

            Type? coreType = PatchState.FindType("RamPreviewPlugin.RamPreviewCore");
            bool isEnabled = (bool)(coreType?.GetProperty("IsEnabled", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? false);
            if (!isEnabled) return;

            long currentFrame = (long)(coreType?.GetProperty("CurrentFrame", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? -1L);
            if (currentFrame < 0) return;

            Type? cacheMgrType = PatchState.FindType("RamPreviewPlugin.PreviewCacheManager");
            object? cacheMgrInst = cacheMgrType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            bool hasCache = (bool)(cacheMgrType?.GetMethod("HasCache")?.Invoke(cacheMgrInst, new object[] { currentFrame }) ?? false);

            // キャッシュが存在し、実際にRAMプレビューが描画されている場合のみ赤枠を表示
            if (!hasCache) return;

            try
            {
                Type type = __instance.GetType();

                if (_fRenderTarget == null)
                    _fRenderTarget = GetFieldFromHierarchy(type, "renderTarget");
                if (_fDevicesAndContext == null)
                    _fDevicesAndContext = GetFieldFromHierarchy(type, "devicesAndContext");

                if (_fRenderTarget == null || _fDevicesAndContext == null) return;

                object? renderTarget = _fRenderTarget.GetValue(__instance);
                object? devicesContext = _fDevicesAndContext.GetValue(__instance);
                if (renderTarget == null || devicesContext == null) return;

                if (_pBackBuffer == null)
                    _pBackBuffer = renderTarget.GetType().GetProperty("BackBuffer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (_pDeviceContext == null)
                    _pDeviceContext = devicesContext.GetType().GetProperty("DeviceContext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                ID2D1Bitmap1? backBuffer = _pBackBuffer?.GetValue(renderTarget) as ID2D1Bitmap1;
                ID2D1DeviceContext? deviceContext = _pDeviceContext?.GetValue(devicesContext) as ID2D1DeviceContext;

                if ((CppObject)backBuffer != (CppObject)null && (CppObject)deviceContext != (CppObject)null)
                {
                    deviceContext!.Target = backBuffer;
                    deviceContext.BeginDraw();
                    Matrix3x2 oldTransform = deviceContext.Transform;
                    deviceContext.Transform = Matrix3x2.Identity;

                    using (ID2D1SolidColorBrush redBrush = deviceContext.CreateSolidColorBrush(new Color4(1.0f, 0.0f, 0.0f, 1.0f)))
                    {
                        SizeI pixelSize = backBuffer!.PixelSize;
                        deviceContext.DrawRectangle(new RawRectF(1.5f, 1.5f, (float)pixelSize.Width - 1.5f, (float)pixelSize.Height - 1.5f), redBrush, 3.0f);
                    }

                    deviceContext.Transform = oldTransform;
                    deviceContext.EndDraw();
                    deviceContext.Target = null;
                }
            }
            catch { }
        }
    }
}

using HarmonyLib;
using SharpGen.Runtime;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Project;

namespace RamPreviewPluginFixPatch.Patches
{
    [HarmonyPatch]
    public static class BackgroundRendererPatch
    {
        private static string _lastStatus = "";

        public static MethodBase TargetMethod()
        {
            Type? type = PatchState.FindType("RamPreviewPlugin.BackgroundRenderer");
            if (type == null)
                throw new InvalidOperationException("RamPreviewPlugin.BackgroundRenderer type not found.");

            MethodInfo? method = type.GetMethod("RenderLoop", BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
                throw new InvalidOperationException("RamPreviewPlugin.BackgroundRenderer.RenderLoop method not found.");

            return method;
        }

        [HarmonyPrefix]
        public static bool Prefix(object __instance, CancellationToken token)
        {
            RunFixedRenderLoop(__instance, token);
            return false; // Skip original memory-leaking RenderLoop
        }

        private static void SetStatus(object instance, Type bgType, string status)
        {
            if (_lastStatus == status) return;
            _lastStatus = status;

            try
            {
                PropertyInfo? prop = bgType.GetProperty("CurrentStatus", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null)
                {
                    MethodInfo? setter = prop.SetMethod;
                    if (setter != null)
                        setter.Invoke(instance, new object[] { status });
                    else
                    {
                        FieldInfo? field = bgType.GetField("<CurrentStatus>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                        field?.SetValue(instance, status);
                    }
                }
            }
            catch { }
        }

        private static void RunFixedRenderLoop(object __instance, CancellationToken token)
        {
            PatchState.IsBackgroundRenderingThread = true;

            Type bgType = __instance.GetType();
            Type? coreType = PatchState.FindType("RamPreviewPlugin.RamPreviewCore");
            Type? cacheMgrType = PatchState.FindType("RamPreviewPlugin.PreviewCacheManager");

            IDisposable? disposable1 = null;
            object? obj1 = null;
            ID2D1DeviceContext? id2D1DeviceContext = null;
            IDisposable? disposable2 = null;
            ID2D1Bitmap1? sourceBitmap = null;
            ID2D1Bitmap1? id2D1Bitmap1 = null;
            long num1 = -1;
            Timeline? timeline = null;
            Type? type1 = null;

            Action cleanupDevices = () =>
            {
                if (sourceBitmap != null) { try { sourceBitmap.Dispose(); } catch { } sourceBitmap = null; }
                if (id2D1Bitmap1 != null) { try { id2D1Bitmap1.Dispose(); } catch { } id2D1Bitmap1 = null; }
                if (id2D1DeviceContext != null) { try { id2D1DeviceContext.Dispose(); } catch { } id2D1DeviceContext = null; }
                if (disposable2 != null) { try { disposable2.Dispose(); } catch { } disposable2 = null; }
                if (obj1 != null) { try { (obj1 as IDisposable)?.Dispose(); } catch { } obj1 = null; }
                if (disposable1 != null)
                {
                    try
                    {
                        disposable1.Dispose();
                        type1?.GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public)?.Invoke(disposable1, null);
                    }
                    catch { }
                    disposable1 = null;
                }
            };

            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                type1 = assemblies.SelectMany(a =>
                {
                    try { return a.GetTypes(); } catch { return Type.EmptyTypes; }
                }).FirstOrDefault(t => t.FullName == "YukkuriMovieMaker.Commons.GraphicsDevices");

                if (type1 == null)
                {
                    SetStatus(__instance, bgType, "Error: GraphicsDevicesが見つかりません");
                }
                else
                {
                    Type? type2 = assemblies.SelectMany(a =>
                    {
                        try { return a.GetTypes(); } catch { return Type.EmptyTypes; }
                    }).FirstOrDefault(t => t.FullName == "YukkuriMovieMaker.Player.Video.TimelineSource");

                    Type? enumType = assemblies.SelectMany(a =>
                    {
                        try { return a.GetTypes(); } catch { return Type.EmptyTypes; }
                    }).FirstOrDefault(t => t.FullName == "YukkuriMovieMaker.Player.Video.TimelineSourceUsage");

                    if (type2 == null || enumType == null)
                    {
                        SetStatus(__instance, bgType, "Error: 内部クラスが見つかりません");
                    }
                    else
                    {
                        object obj2 = Enum.Parse(enumType, "Paused");

                        while (!token.IsCancellationRequested)
                        {
                            bool isEnabled = (bool)(coreType?.GetProperty("IsEnabled", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? false);
                            bool isPlaying = (bool)(coreType?.GetProperty("IsPlaying", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? false);

                            object? cacheMgrInst = cacheMgrType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                            long totalBytes = (long)(cacheMgrType?.GetProperty("TotalBytes", BindingFlags.Public | BindingFlags.Instance)?.GetValue(cacheMgrInst) ?? 0L);
                            bool isFull = totalBytes >= PatchState.Instance.MaxMemoryBytes;

                            if (!isEnabled)
                            {
                                SetStatus(__instance, bgType, "無効");
                                cleanupDevices();
                                Thread.Sleep(500);
                            }
                            else if (!PatchState.Instance.IsGenerationEnabled)
                            {
                                SetStatus(__instance, bgType, "生成停止中");
                                cleanupDevices();
                                Thread.Sleep(500);
                            }
                            else if (isPlaying)
                            {
                                SetStatus(__instance, bgType, "再生中待機...");
                                cleanupDevices();
                                Thread.Sleep(100);
                            }
                            else if (isFull)
                            {
                                PatchState.Instance.IsGenerationEnabled = false;
                                SetStatus(__instance, bgType, "⚠ メモリ上限到達 (生成自動停止)");
                                cleanupDevices();
                                Thread.Sleep(500);
                            }
                            else
                            {
                                FieldInfo? fTimeline = bgType.GetField("TargetTimeline", BindingFlags.Public | BindingFlags.Instance);
                                FieldInfo? fScenes = bgType.GetField("TargetScenes", BindingFlags.Public | BindingFlags.Instance);

                                Timeline? targetTimeline = fTimeline?.GetValue(__instance) as Timeline;
                                Scenes? targetScenes = fScenes?.GetValue(__instance) as Scenes;

                                if (targetTimeline == null || targetScenes == null)
                                {
                                    SetStatus(__instance, bgType, "待機中...");
                                    cleanupDevices();
                                    Thread.Sleep(500);
                                }
                                else if (targetTimeline.Items.Count == 0)
                                {
                                    SetStatus(__instance, bgType, "アイテムなし");
                                    cleanupDevices();
                                    Thread.Sleep(500);
                                }
                                else
                                {
                                    long num2 = (long)targetTimeline.Length;
                                    if (num2 <= 0L) num2 = 1L;

                                    MethodInfo? hasCacheMethod = cacheMgrType?.GetMethod("HasCache", BindingFlags.Public | BindingFlags.Instance);

                                    long frame1 = -1;
                                    if (PatchState.Instance.IsRangeEnabled)
                                    {
                                        long rStart = 0;
                                        long rEnd = 0;

                                        if (PatchState.Instance.CurrentRangeUnit == RangeUnit.Second)
                                        {
                                            if (targetTimeline.VideoInfo != null)
                                            {
                                                rStart = targetTimeline.VideoInfo.GetFrameFrom(TimeSpan.FromSeconds(PatchState.Instance.RangeStartSeconds));
                                                rEnd = targetTimeline.VideoInfo.GetFrameFrom(TimeSpan.FromSeconds(PatchState.Instance.RangeEndSeconds));
                                            }
                                        }
                                        else
                                        {
                                            rStart = PatchState.Instance.RangeStartFrame;
                                            rEnd = PatchState.Instance.RangeEndFrame;
                                        }

                                        if (rStart < 0L) rStart = 0L;
                                        if (rEnd >= num2) rEnd = num2 - 1L;

                                        if (rStart <= rEnd)
                                        {
                                            for (long frame = rStart; frame <= rEnd && !token.IsCancellationRequested; ++frame)
                                            {
                                                bool hasCache = (bool)(hasCacheMethod?.Invoke(cacheMgrInst, new object[] { frame }) ?? false);
                                                if (!hasCache)
                                                {
                                                    frame1 = frame;
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                    else
                                    {
                                        long num3 = (long)(coreType?.GetProperty("CurrentFrame", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? 0L);
                                        if (num3 < 0L) num3 = 0L;
                                        if (num3 >= num2) num3 = num2 - 1L;

                                        for (long index = 0; index < num2 && !token.IsCancellationRequested; ++index)
                                        {
                                            long frame2 = (num3 + index) % num2;
                                            bool hasCache = (bool)(hasCacheMethod?.Invoke(cacheMgrInst, new object[] { frame2 }) ?? false);
                                            if (!hasCache)
                                            {
                                                frame1 = frame2;
                                                break;
                                            }
                                        }
                                    }

                                    if (frame1 == -1L)
                                    {
                                        SetStatus(__instance, bgType, "キャッシュ完了");
                                        cleanupDevices();
                                        Thread.Sleep(200);
                                    }
                                    else
                                    {
                                        if (disposable1 == null)
                                        {
                                            disposable1 = (IDisposable)Activator.CreateInstance(type1)!;
                                            obj1 = type1.GetMethod("CreateContext", BindingFlags.Instance | BindingFlags.Public)?.Invoke(disposable1, null);
                                            id2D1DeviceContext = obj1?.GetType().GetProperty("DeviceContext", BindingFlags.Instance | BindingFlags.Public)?.GetValue(obj1) as ID2D1DeviceContext;
                                        }

                                        if (disposable2 == null || targetTimeline != timeline || num2 != num1)
                                        {
                                            disposable2?.Dispose();
                                            disposable2 = null;
                                            timeline = targetTimeline;
                                            num1 = num2;
                                            Scene scene = new Scene(targetTimeline, targetScenes, Array.Empty<Guid>());
                                            object? renderConfig = bgType.GetProperty("RenderConfig", BindingFlags.Public | BindingFlags.Instance)?.GetValue(__instance);

                                            disposable2 = (IDisposable)Activator.CreateInstance(type2, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[3]
                                            {
                                                obj1!,
                                                scene,
                                                renderConfig!
                                            }, CultureInfo.InvariantCulture)!;
                                        }

                                        SetStatus(__instance, bgType, $"生成中... {frame1} / {num2} F");

                                        int num4 = (int)(cacheMgrType?.GetProperty("ResolutionDivider", BindingFlags.Public | BindingFlags.Instance)?.GetValue(cacheMgrInst) ?? 1);
                                        if (num4 <= 0) num4 = 1;

                                        int width = Math.Max(1, targetTimeline.VideoInfo.Width / num4);
                                        int height = Math.Max(1, targetTimeline.VideoInfo.Height / num4);

                                        if ((CppObject)sourceBitmap == (CppObject)null || sourceBitmap!.PixelSize.Width != width || sourceBitmap.PixelSize.Height != height)
                                        {
                                            sourceBitmap?.Dispose();
                                            id2D1Bitmap1?.Dispose();
                                            BitmapProperties1 bitmapProperties1 = new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96f, 96f, BitmapOptions.Target);
                                            sourceBitmap = id2D1DeviceContext!.CreateBitmap(new SizeI(width, height), IntPtr.Zero, 0, bitmapProperties1);
                                            BitmapProperties1 bitmapProperties2 = new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96f, 96f, BitmapOptions.CannotDraw | BitmapOptions.CpuRead);
                                            id2D1Bitmap1 = id2D1DeviceContext.CreateBitmap(new SizeI(width, height), IntPtr.Zero, 0, bitmapProperties2);
                                        }

                                        MethodInfo? updateMethod = type2.GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                                        TimeSpan timeFrom = targetTimeline.VideoInfo.GetTimeFrom((int)frame1);
                                        updateMethod?.Invoke(disposable2, new object[2] { timeFrom, obj2 });

                                        ID2D1Image? image = type2.GetProperty("Output", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(disposable2) as ID2D1Image;
                                        try
                                        {
                                            if ((CppObject)image == (CppObject)null)
                                            {
                                                FieldInfo? fieldInfo1 = type2.GetField("floodOutput", BindingFlags.Instance | BindingFlags.NonPublic)
                                                                     ?? type2.GetField("output", BindingFlags.Instance | BindingFlags.NonPublic)
                                                                     ?? type2.GetField("_output", BindingFlags.Instance | BindingFlags.NonPublic);
                                                if (fieldInfo1 != null)
                                                    image = fieldInfo1.GetValue(disposable2) as ID2D1Image;
                                            }

                                            if ((CppObject)image != (CppObject)null)
                                            {
                                                id2D1DeviceContext!.Target = sourceBitmap;
                                                id2D1DeviceContext.BeginDraw();
                                                id2D1DeviceContext.Clear(new Color4(0.0f, 0.0f, 0.0f, 0.0f));
                                                Matrix3x2 transform = id2D1DeviceContext.Transform;
                                                float xScale = (float)width / (float)targetTimeline.VideoInfo.Width;
                                                float yScale = (float)height / (float)targetTimeline.VideoInfo.Height;
                                                id2D1DeviceContext.Transform = Matrix3x2.CreateScale(xScale, yScale);
                                                Vector2 vector2 = new Vector2((float)targetTimeline.VideoInfo.Width / 2f, (float)targetTimeline.VideoInfo.Height / 2f);
                                                id2D1DeviceContext.DrawImage(image!, vector2, null, InterpolationMode.Linear, CompositeMode.SourceOver);
                                                id2D1DeviceContext.Transform = transform;
                                                id2D1DeviceContext.EndDraw();
                                                id2D1DeviceContext.Target = null;
                                                id2D1Bitmap1!.CopyFromBitmap(new Int2(0, 0), sourceBitmap, new RectI(0, 0, width, height));

                                                MappedRectangle mappedRectangle = id2D1Bitmap1.Map(MapOptions.Read);
                                                try
                                                {
                                                    int pitch = mappedRectangle.Pitch;
                                                    int length = pitch * height;
                                                    byte[] numArray = new byte[length];
                                                    if (pitch == width * 4)
                                                    {
                                                        Marshal.Copy(mappedRectangle.Bits, numArray, 0, length);
                                                    }
                                                    else
                                                    {
                                                        for (int index = 0; index < height; ++index)
                                                            Marshal.Copy(mappedRectangle.Bits + (IntPtr)(index * pitch), numArray, index * width * 4, width * 4);
                                                    }

                                                    MethodInfo? addCacheMethod = cacheMgrType?.GetMethod("AddCache", BindingFlags.Public | BindingFlags.Instance);
                                                    bool added = (bool)(addCacheMethod?.Invoke(cacheMgrInst, new object[] { frame1, width, height, numArray }) ?? false);
                                                    if (!added)
                                                    {
                                                        PatchState.Instance.IsGenerationEnabled = false;
                                                        SetStatus(__instance, bgType, "⚠ メモリ上限到達 (生成自動停止)");
                                                    }
                                                }
                                                finally
                                                {
                                                    id2D1Bitmap1.Unmap();
                                                }
                                            }
                                        }
                                        finally
                                        {
                                            image?.Dispose(); // Critical Direct2D memory leak fix
                                        }

                                        Thread.Sleep(1);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatus(__instance, bgType, $"Error: {ex.GetType().Name} - {ex.Message}");
                Thread.Sleep(1000);
            }
            finally
            {
                cleanupDevices();
                PatchState.IsBackgroundRenderingThread = false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RamPreviewPluginFixPatch
{
    public enum RangeUnit
    {
        Frame,
        Second
    }

    public class PatchState : INotifyPropertyChanged
    {
        public static PatchState Instance { get; } = new PatchState();

        [ThreadStatic]
        public static bool IsBackgroundRenderingThread;

        private long _maxMemoryBytes = 4294967296L; // 4GB Default
        private bool _isGenerationEnabled = true;
        private bool _isRangeEnabled = false;
        private RangeUnit _currentRangeUnit = RangeUnit.Frame;
        private long _rangeStartFrame = 0;
        private long _rangeEndFrame = 0;
        private double _rangeStartSeconds = 0.0;
        private double _rangeEndSeconds = 0.0;
        private bool _isRedBorderEnabled = true;

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public int[] MaxMemoryOptions { get; } = new int[] { 1, 2, 4, 8, 16, 32 };
        public RangeUnit[] RangeUnitOptions { get; } = new RangeUnit[] { RangeUnit.Frame, RangeUnit.Second };

        public bool IsGenerationEnabled
        {
            get => _isGenerationEnabled;
            set
            {
                if (_isGenerationEnabled != value)
                {
                    _isGenerationEnabled = value;
                    OnPropertyChanged(nameof(IsGenerationEnabled));
                    OnPropertyChanged(nameof(GenerationButtonText));
                }
            }
        }

        public string GenerationButtonText => _isGenerationEnabled ? "⏸ 生成一時停止" : "▶ 生成スタート";

        public long MaxMemoryBytes
        {
            get => _maxMemoryBytes;
            set
            {
                if (_maxMemoryBytes != value)
                {
                    _maxMemoryBytes = value;
                    OnPropertyChanged(nameof(MaxMemoryBytes));
                    OnPropertyChanged(nameof(SelectedMaxMemoryGB));
                    TrimCacheIfNeeded();
                }
            }
        }

        public int SelectedMaxMemoryGB
        {
            get => (int)(_maxMemoryBytes / (1024L * 1024L * 1024L));
            set => MaxMemoryBytes = (long)value * 1024L * 1024L * 1024L;
        }

        public bool IsRangeEnabled
        {
            get => _isRangeEnabled;
            set
            {
                if (_isRangeEnabled != value)
                {
                    _isRangeEnabled = value;
                    OnPropertyChanged(nameof(IsRangeEnabled));
                }
            }
        }

        public RangeUnit CurrentRangeUnit
        {
            get => _currentRangeUnit;
            set
            {
                if (_currentRangeUnit != value)
                {
                    _currentRangeUnit = value;
                    OnPropertyChanged(nameof(CurrentRangeUnit));
                    OnPropertyChanged(nameof(IsUnitFrame));
                    OnPropertyChanged(nameof(IsUnitSecond));
                }
            }
        }

        public bool IsUnitFrame => CurrentRangeUnit == RangeUnit.Frame;
        public bool IsUnitSecond => CurrentRangeUnit == RangeUnit.Second;

        public long RangeStartFrame
        {
            get => _rangeStartFrame;
            set
            {
                if (_rangeStartFrame != value)
                {
                    _rangeStartFrame = value;
                    OnPropertyChanged(nameof(RangeStartFrame));
                }
            }
        }

        public long RangeEndFrame
        {
            get => _rangeEndFrame;
            set
            {
                if (_rangeEndFrame != value)
                {
                    _rangeEndFrame = value;
                    OnPropertyChanged(nameof(RangeEndFrame));
                }
            }
        }

        public double RangeStartSeconds
        {
            get => _rangeStartSeconds;
            set
            {
                if (Math.Abs(_rangeStartSeconds - value) > 0.0001)
                {
                    _rangeStartSeconds = value;
                    OnPropertyChanged(nameof(RangeStartSeconds));
                }
            }
        }

        public double RangeEndSeconds
        {
            get => _rangeEndSeconds;
            set
            {
                if (Math.Abs(_rangeEndSeconds - value) > 0.0001)
                {
                    _rangeEndSeconds = value;
                    OnPropertyChanged(nameof(RangeEndSeconds));
                }
            }
        }

        public bool IsRedBorderEnabled
        {
            get => _isRedBorderEnabled;
            set
            {
                if (_isRedBorderEnabled != value)
                {
                    _isRedBorderEnabled = value;
                    OnPropertyChanged(nameof(IsRedBorderEnabled));
                }
            }
        }

        public void TrimCacheIfNeeded()
        {
            try
            {
                Type? cacheMgrType = FindType("RamPreviewPlugin.PreviewCacheManager");
                if (cacheMgrType == null) return;

                object? instance = cacheMgrType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (instance == null) return;

                FieldInfo? lockField = cacheMgrType.GetField("_lock", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo? cacheField = cacheMgrType.GetField("_cache", BindingFlags.NonPublic | BindingFlags.Instance);
                PropertyInfo? totalBytesProp = cacheMgrType.GetProperty("TotalBytes", BindingFlags.Public | BindingFlags.Instance);

                if (cacheField == null || totalBytesProp == null) return;

                object? lockObj = lockField?.GetValue(instance) ?? instance;
                lock (lockObj)
                {
                    long totalBytes = (long)(totalBytesProp.GetValue(instance) ?? 0L);
                    if (totalBytes <= _maxMemoryBytes) return;

                    var cacheDict = cacheField.GetValue(instance) as System.Collections.IDictionary;
                    if (cacheDict == null) return;

                    List<object> keysToRemove = new List<object>();
                    foreach (System.Collections.DictionaryEntry kvp in cacheDict)
                    {
                        if (totalBytes <= _maxMemoryBytes) break;

                        keysToRemove.Add(kvp.Key);
                        object? rawFrameData = kvp.Value;
                        if (rawFrameData != null)
                        {
                            PropertyInfo? sizeProp = rawFrameData.GetType().GetProperty("Size", BindingFlags.Public | BindingFlags.Instance);
                            long frameSize = (long)(sizeProp?.GetValue(rawFrameData) ?? 0L);
                            totalBytes -= frameSize;
                            (rawFrameData as IDisposable)?.Dispose();
                        }
                    }

                    foreach (var key in keysToRemove)
                    {
                        cacheDict.Remove(key);
                    }

                    // Update TotalBytes field if private setter
                    FieldInfo? totalBytesField = cacheMgrType.GetField("<TotalBytes>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
                    totalBytesField?.SetValue(instance, totalBytes);
                }

                GC.Collect();
            }
            catch
            {
            }
        }

        public static Type? FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type? type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }
    }
}

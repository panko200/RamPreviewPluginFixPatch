using HarmonyLib;
using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace RamPreviewPluginFixPatch.Patches
{
    public static class RamPreviewViewPatch
    {
        public static void Apply(Harmony harmony)
        {
            Type? viewType = PatchState.FindType("RamPreviewPlugin.RamPreviewView");
            if (viewType == null) return;

            ConstructorInfo? ctor = viewType.GetConstructor(Type.EmptyTypes);
            if (ctor != null)
            {
                MethodInfo postfix = typeof(RamPreviewViewPatch).GetMethod(nameof(PostfixCtor), BindingFlags.NonPublic | BindingFlags.Static)!;
                harmony.Patch(ctor, postfix: new HarmonyMethod(postfix));
            }
        }

        private static void PostfixCtor(UserControl __instance)
        {
            __instance.Loaded += (s, e) => InjectCustomControls(__instance);
        }

        private static void InjectCustomControls(UserControl view)
        {
            try
            {
                if (view.Tag is string tag && tag == "PatchedUI") return;
                view.Tag = "PatchedUI";

                // Find main StackPanel inside Grid
                if (view.Content is not Grid rootGrid || rootGrid.Children.Count == 0) return;
                if (rootGrid.Children[0] is not StackPanel mainPanel) return;

                // 1. Update Title
                if (mainPanel.Children.Count > 0 && mainPanel.Children[0] is TextBlock titleTb)
                {
                    titleTb.Text = "タドコロキャッシュ(patch)";
                }

                // 2. Add 赤枠表示 CheckBox in DockPanel (Children[1])
                if (mainPanel.Children.Count > 1 && mainPanel.Children[1] is DockPanel topDock)
                {
                    var redBorderCb = new CheckBox
                    {
                        Content = "赤枠表示",
                        Foreground = Brushes.White,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(15, 0, 0, 0)
                    };
                    redBorderCb.SetBinding(CheckBox.IsCheckedProperty, new Binding("IsRedBorderEnabled")
                    {
                        Source = PatchState.Instance,
                        Mode = BindingMode.TwoWay
                    });
                    topDock.Children.Add(redBorderCb);
                }

                // 3. Add 範囲指定 DockPanel before RAM使用量 StackPanel
                var rangeCb = new CheckBox
                {
                    Content = "範囲指定",
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                };
                rangeCb.SetBinding(CheckBox.IsCheckedProperty, new Binding("IsRangeEnabled")
                {
                    Source = PatchState.Instance,
                    Mode = BindingMode.TwoWay
                });

                var rangePanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                rangePanel.SetBinding(UIElement.IsEnabledProperty, new Binding("IsRangeEnabled")
                {
                    Source = PatchState.Instance,
                    Mode = BindingMode.OneWay
                });

                var startTb = new TextBox
                {
                    Width = 50,
                    Height = 20,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    HorizontalContentAlignment = HorizontalAlignment.Center
                };
                startTb.SetBinding(TextBox.TextProperty, new Binding("RangeStartFrame")
                {
                    Source = PatchState.Instance,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });

                var textFrom = new TextBlock
                {
                    Text = " F ～ ",
                    Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var endTb = new TextBox
                {
                    Width = 50,
                    Height = 20,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    HorizontalContentAlignment = HorizontalAlignment.Center
                };
                endTb.SetBinding(TextBox.TextProperty, new Binding("RangeEndFrame")
                {
                    Source = PatchState.Instance,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });

                var textTo = new TextBlock
                {
                    Text = " F",
                    Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                    VerticalAlignment = VerticalAlignment.Center
                };

                rangePanel.Children.Add(startTb);
                rangePanel.Children.Add(textFrom);
                rangePanel.Children.Add(endTb);
                rangePanel.Children.Add(textTo);

                var rangeDock = new DockPanel
                {
                    LastChildFill = false,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                rangeDock.Children.Add(rangeCb);
                rangeDock.Children.Add(rangePanel);

                // Insert rangeDock before RAM usage StackPanel (which is currently the last element)
                int insertIdx = mainPanel.Children.Count - 1;
                if (insertIdx < 0) insertIdx = mainPanel.Children.Count;
                mainPanel.Children.Insert(insertIdx, rangeDock);

                // 4. Add RAM Limit ComboBox to RAM usage StackPanel (now last element)
                if (mainPanel.Children.Count > 0 && mainPanel.Children[mainPanel.Children.Count - 1] is StackPanel ramPanel)
                {
                    var textLimitLabel = new TextBlock
                    {
                        Text = " / 上限: ",
                        Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(10, 0, 0, 0)
                    };

                    var maxMemCombo = new ComboBox
                    {
                        Width = 70,
                        Margin = new Thickness(5, 0, 0, 0)
                    };
                    maxMemCombo.SetBinding(ComboBox.ItemsSourceProperty, new Binding("MaxMemoryOptions") { Source = PatchState.Instance });
                    maxMemCombo.SetBinding(ComboBox.SelectedItemProperty, new Binding("SelectedMaxMemoryGB") { Source = PatchState.Instance, Mode = BindingMode.TwoWay });

                    var template = new DataTemplate();
                    var textFactory = new FrameworkElementFactory(typeof(TextBlock));
                    textFactory.SetBinding(TextBlock.TextProperty, new Binding { StringFormat = "{0} GB" });
                    template.VisualTree = textFactory;
                    maxMemCombo.ItemTemplate = template;

                    ramPanel.Children.Add(textLimitLabel);
                    ramPanel.Children.Add(maxMemCombo);
                }
            }
            catch { }
        }
    }
}

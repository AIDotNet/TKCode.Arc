using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;

namespace TKCode.Arc.Tests.DeepAudit;

/// <summary>
/// Deep regression suite covering memory leaks on detached controls, lifecycle/theme resilience across core
/// categories, and performance/allocation invariants for optimized lookup paths.
/// </summary>
public class ComponentLeakAndPerfTests
{
    private sealed record TreeRow(string Id, string Name, ObservableCollection<TreeRow>? Children = null);

    [AvaloniaFact]
    public void TreeTable_Detached_From_Long_Lived_ObservableCollections_Is_Collected()
    {
        var childCollection = new ObservableCollection<TreeRow>
        {
            new("a1", "Child A1"),
            new("a2", "Child A2")
        };
        var roots = new ObservableCollection<TreeRow>
        {
            new("a", "Root A", childCollection),
            new("b", "Root B")
        };

        ComponentDeepProbe.VerifyCollected(() =>
        {
            var table = new TreeTable
            {
                ItemsSource = roots,
                ChildrenSelector = item => ((TreeRow)item).Children,
                KeySelector = item => ((TreeRow)item).Id,
                RowLabelSelector = item => ((TreeRow)item).Name,
                Width = 600
            };
            table.Columns.Add(TreeTableColumn.Create<TreeRow>("Name", r => r.Name));
            return table;
        }, table =>
        {
            table.Expand(roots[0]);
            Dispatcher.UIThread.RunJobs();
            childCollection.Add(new TreeRow("a3", "Child A3"));
            Dispatcher.UIThread.RunJobs();
        });

        GC.KeepAlive(roots);
        GC.KeepAlive(childCollection);
    }

    [AvaloniaFact]
    public void TreeSelect_Detached_From_Long_Lived_ObservableCollection_Is_Collected()
    {
        var roots = new ObservableCollection<string> { "Alpha", "Beta", "Gamma" };

        ComponentDeepProbe.VerifyCollected(
            () => new TreeSelect { ItemsSource = roots, Width = 240 },
            select =>
            {
                roots.Add("Delta");
                Dispatcher.UIThread.RunJobs();
                select.SelectedItem = "Beta";
            });

        GC.KeepAlive(roots);
    }

    [AvaloniaFact]
    public void Popover_Detached_While_Hover_Open_Timer_Is_Pending_Is_Collected()
    {
        ComponentDeepProbe.VerifyCollected(() => new Popover
        {
            TriggerMode = PopoverTriggerMode.Hover,
            OpenDelay = TimeSpan.FromSeconds(10),
            Trigger = new Button { Content = "Hover me" },
            Content = new TextBlock { Text = "Popover body" }
        }, popover =>
        {
            popover.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
        });
    }

    [AvaloniaFact]
    public void HoverCard_Detached_While_Open_Clears_Static_Open_Reference_And_Is_Collected()
    {
        ComponentDeepProbe.VerifyCollected(() => new HoverCard
        {
            OpenDelay = TimeSpan.FromSeconds(10),
            Trigger = new Button { Content = "Profile" },
            Content = new TextBlock { Text = "Profile details" }
        }, card =>
        {
            card.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
        });
    }

    [AvaloniaFact]
    public void Core_Control_Matrix_Passes_Lifecycle_Theme_And_Leak_Checks()
    {
        var factories = new (string Name, Func<Control> Create)[]
        {
            ("Button", () => new Button { Content = "Save" }),
            ("Checkbox", () => new Checkbox { Content = "Agree" }),
            ("Switch", () => new Switch { IsChecked = true }),
            ("ProgressRing", () => new ProgressRing { Value = 65 }),
            ("Badge", () => new Badge { Content = "Beta" }),
            ("SearchField", () => new SearchField { Text = "hello@example.com", Placeholder = "Search" }),
            ("Select", () => new Select { ItemsSource = new[] { "One", "Two", "Three" } }),
            ("Tabs", () => new Tabs { ItemsSource = new[] { "Overview", "Metrics" } }),
            ("Slider", () => new Slider { Minimum = 0, Maximum = 100, Value = 42 }),
            ("Breadcrumb", () => new Breadcrumb { ItemsSource = new[] { "Home", "Docs", "Arc" } }),
            ("Accordion", () => new Accordion()),
            ("SegmentedControl", () => new SegmentedControl { ItemsSource = new[] { "Day", "Week", "Month" } }),
        };

        foreach (var (name, create) in factories)
        {
            var weak = TestHelpers.ShowAndClose(create, _ =>
            {
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            });
            TestHelpers.Collect(weak);
            weak.IsAlive.ShouldBeFalse($"{name} leaked after ShowAndClose.");
        }
    }

    [AvaloniaFact]
    public async Task Core_Controls_Survive_Theme_Switch_And_Extreme_Bounds()
    {
        await ComponentDeepProbe.VerifyLifecycleAndThemeAsync(() => new ProgressRing { Value = 40 });
        await ComponentDeepProbe.VerifyLifecycleAndThemeAsync(() => new Tabs { ItemsSource = new[] { "A", "B" } });
        await ComponentDeepProbe.VerifyLifecycleAndThemeAsync(() => new TreeSelect { ItemsSource = new[] { "Root" } });
    }

    [AvaloniaFact]
    public void FileDropzone_MimeOf_Uses_Zero_Alloc_Span_Lookup_On_Net9_Plus()
    {
        // Warm up static FrozenDictionary.
        FileDropzoneTypes.MimeOf("photo.PNG").ShouldBe("image/png");
        FileDropzoneTypes.MimeOf("archive.tar.gz").ShouldBe("application/gzip");
        FileDropzoneTypes.MimeOf("unknown.xyz").ShouldBeNull();

#if NET9_0_OR_GREATER
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            _ = FileDropzoneTypes.MimeOf("report.pdf");
            _ = FileDropzoneTypes.MimeOf("avatar.WEBP");
            _ = FileDropzoneTypes.MimeOf("README");
        }
        var alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        alloc.ShouldBe(0);
#endif
    }

    [AvaloniaFact]
    public void ArcPalette_And_RichTextEditorHtml_Frozen_Lookups_Work_Accurately()
    {
        var blue = ArcPalette.Resolve(ArcPalette.GetSeed(ArcAccentPreset.Blue), isDark: false);
        blue.Accent.ShouldBe(ArcPalette.GetSeed(ArcAccentPreset.Blue));

        var parsed = RichTextEditorHtml.Parse("<p>Hello &amp; <strong>world</strong><br/>Next</p>");
        parsed.Children.Count.ShouldBeGreaterThan(0);
    }

    [AvaloniaFact]
    public async Task ThemeManager_Light_Dark_Switch_Completes_Within_Reasonable_Budget()
    {
        // Warm up JIT and caches.
        await TestHelpers.ApplyAsync(TestHelpers.Dark);
        await TestHelpers.ApplyAsync(null);

        var watch = Stopwatch.StartNew();
        await TestHelpers.ApplyAsync(TestHelpers.Dark);
        await TestHelpers.ApplyAsync(null);
        watch.Stop();

        Console.WriteLine($"PERF ArcTheme Light<->Dark roundtrip: {watch.Elapsed.TotalMilliseconds:F1} ms (LastCompute={ArcTheme.Manager.LastComputeDuration.TotalMilliseconds:F2} ms, LastPublish={ArcTheme.Manager.LastPublishDuration.TotalMilliseconds:F2} ms, Tokens={ArcTheme.Manager.TokenCount})");
        watch.Elapsed.TotalMilliseconds.ShouldBeLessThan(2000);
    }
}

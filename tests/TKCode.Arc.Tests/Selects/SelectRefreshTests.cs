using System.ComponentModel;
using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using TKCode.Arc.Localization;

namespace TKCode.Arc.Tests.Selects;

public class SelectRefreshTests
{
    private sealed class MutableItem : INotifyPropertyChanged
    {
        private string _name;

        public MutableItem(string id, string name)
        {
            Id = id;
            _name = name;
        }

        public string Id { get; }

        public string Name
        {
            get => _name;
            set
            {
                if (_name != value)
                {
                    _name = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() => Name;
    }

    [AvaloniaFact]
    public void RefreshItems_Recomputes_TextSelector_For_Select_Combobox_MultiSelect_MorphSelect_And_ChipGroup()
    {
        var prefix = "EN";
        var items = new[] { "Alpha", "Beta" };
        string Selector(object? item) => $"{prefix}:{item}";

        var select = new Select { ItemsSource = items, TextSelector = Selector, SelectedIndex = 0 };
        var combobox = new Combobox { ItemsSource = items, TextSelector = Selector, SelectedIndex = 0 };
        var multi = new MultiSelect { ItemsSource = items, TextSelector = Selector };
        var morph = new MorphSelect { ItemsSource = items, TextSelector = Selector, SelectedIndex = 0 };
        var chips = new ChipGroup { ItemsSource = items, TextSelector = Selector };

        var panel = new Avalonia.Controls.StackPanel { Children = { select, combobox, multi, morph, chips } };
        var window = TestHelpers.Show(panel);
        try
        {
            multi.Selection.Select(0);
            Dispatcher.UIThread.RunJobs();

            select.SelectedText.ShouldBe("EN:Alpha");
            combobox.SelectedText.ShouldBe("EN:Alpha");
            morph.SelectedText.ShouldBe("EN:Alpha");

            prefix = "ZH";
            select.RefreshItems();
            combobox.RefreshItems();
            multi.RefreshItems();
            morph.RefreshItems();
            chips.RefreshItems();
            Dispatcher.UIThread.RunJobs();

            select.SelectedText.ShouldBe("ZH:Alpha");
            combobox.SelectedText.ShouldBe("ZH:Alpha");
            morph.SelectedText.ShouldBe("ZH:Alpha");
            ((ISelectOptionHost)multi).Entries.TextAt(0).ShouldBe("ZH:Alpha");
            ((ISelectOptionHost)select).Entries.TextAt(1).ShouldBe("ZH:Beta");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ArcLanguage_Change_Invalidates_Cached_Select_Labels()
    {
        var original = ArcLanguage.Current;
        var select = new Select
        {
            ItemsSource = new[] { "save", "cancel" },
            TextSelector = item => $"{ArcLanguage.Current.Value}:{item}",
            SelectedIndex = 0
        };
        var window = TestHelpers.Show(select);
        try
        {
            Dispatcher.UIThread.RunJobs();
            select.SelectedText.ShouldBe($"{original.Value}:save");

            var target = original.Value.Equals("zh-CN", StringComparison.OrdinalIgnoreCase)
                ? LanguageTag.Parse("en-US")
                : LanguageTag.Parse("zh-CN");
            ArcLanguage.Set(target);
            Dispatcher.UIThread.RunJobs();

            select.SelectedText.ShouldBe($"{target.Value}:save");
            ((ISelectOptionHost)select).Entries.TextAt(1).ShouldBe($"{target.Value}:cancel");
        }
        finally
        {
            ArcLanguage.Set(original);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Item_PropertyChanged_Updates_Select_SelectedText_And_Cached_Entry()
    {
        var items = new[] { new MutableItem("1", "Draft"), new MutableItem("2", "Published") };
        var select = new Select
        {
            ItemsSource = items,
            TextSelector = item => ((MutableItem)item!).Name,
            SelectedIndex = 0
        };
        var window = TestHelpers.Show(select);
        try
        {
            Dispatcher.UIThread.RunJobs();
            select.SelectedText.ShouldBe("Draft");

            items[0].Name = "Archived";
            Dispatcher.UIThread.RunJobs();

            select.SelectedText.ShouldBe("Archived");
            ((ISelectOptionHost)select).Entries.TextAt(0).ShouldBe("Archived");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Opening_Select_Reevaluates_Dynamic_TextSelector()
    {
        var version = 1;
        var select = new Select
        {
            ItemsSource = new[] { "One", "Two" },
            TextSelector = item => $"v{version}:{item}",
            SelectedIndex = 0
        };
        var window = TestHelpers.Show(select);
        try
        {
            Dispatcher.UIThread.RunJobs();
            select.SelectedText.ShouldBe("v1:One");

            version = 2;
            select.Open();
            Dispatcher.UIThread.RunJobs();

            select.SelectedText.ShouldBe("v2:One");
            ((ISelectOptionHost)select).Entries.TextAt(1).ShouldBe("v2:Two");
        }
        finally
        {
            window.Close();
        }
    }
}

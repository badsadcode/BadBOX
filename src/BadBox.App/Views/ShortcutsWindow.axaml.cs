using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BadBox.App.Views;

/// <summary>The list of keyboard shortcuts (Help → Keyboard shortcuts).</summary>
public partial class ShortcutsWindow : Window
{
    public ShortcutsWindow() : this([]) { }

    public ShortcutsWindow(IReadOnlyList<(string Keys, string Action)> shortcuts)
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        List.RowDefinitions = new RowDefinitions(string.Join(",", shortcuts.Select(_ => "Auto")));
        for (int i = 0; i < shortcuts.Count; i++)
        {
            var keys = new TextBlock { Text = shortcuts[i].Keys, Classes = { "mono" }, FontWeight = FontWeight.Bold, FontSize = 12 };
            var action = new TextBlock { Text = shortcuts[i].Action, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(keys, i);
            Grid.SetRow(action, i);
            Grid.SetColumn(action, 1);
            List.Children.Add(keys);
            List.Children.Add(action);
        }
    }
}

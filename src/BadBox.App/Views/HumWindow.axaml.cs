using Avalonia.Controls;

namespace BadBox.App.Views;

/// <summary>The Hum to notes window. Closes with true when the user chooses to insert the notes.</summary>
public partial class HumWindow : Window
{
    public HumWindow()
    {
        InitializeComponent();
        InsertButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
    }
}

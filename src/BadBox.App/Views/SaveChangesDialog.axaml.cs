using Avalonia.Controls;
using BadBox.App.Services;

namespace BadBox.App.Views;

/// <summary>Asks Save / Don't save / Cancel. Closes with the answer; closing with the X means Cancel.</summary>
public partial class SaveChangesDialog : Window
{
    // Avalonia's XAML loader needs a parameterless constructor.
    public SaveChangesDialog() : this("Untitled") { }

    public SaveChangesDialog(string songName)
    {
        InitializeComponent();
        Question.Text = $"Save changes to \"{(string.IsNullOrWhiteSpace(songName) ? "Untitled" : songName)}\"?";
        SaveButton.Click += (_, _) => Close(SaveChoice.Save);
        DontSaveButton.Click += (_, _) => Close(SaveChoice.DontSave);
        CancelButton.Click += (_, _) => Close(SaveChoice.Cancel);
    }
}

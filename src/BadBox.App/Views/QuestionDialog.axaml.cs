using Avalonia.Controls;

namespace BadBox.App.Views;

/// <summary>A two-answer question. Closes with true (yes), false (no) or null (closed with the X: decide nothing).</summary>
public partial class QuestionDialog : Window
{
    // Avalonia's XAML loader needs a parameterless constructor.
    public QuestionDialog() : this("", "", "Yes", "No") { }

    /// <param name="no">Null for a message with a single button.</param>
    public QuestionDialog(string title, string message, string yes, string? no)
    {
        InitializeComponent();
        Title = title;
        Heading.Text = title;
        Message.Text = message;
        YesButton.Content = yes;
        NoButton.Content = no;
        NoButton.IsVisible = no is not null;
        YesButton.Click += (_, _) => Close(true);
        NoButton.Click += (_, _) => Close(false);
    }
}

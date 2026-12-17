using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using BadBox.App.Controls;
using BadBox.App.ViewModels;

namespace BadBox.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // The piano roll reports edits; the view model owns the song and applies them.
        Roll.NoteAdded += note => ViewModel?.AddNote(note);
        Roll.NoteRemoved += note => ViewModel?.RemoveNote(note);
        Roll.NoteResized += (oldNote, newNote) => ViewModel?.ResizeNote(oldNote, newNote);

        // Start with the middle of the keyboard in view rather than the top octave.
        Opened += (_, _) => RollScroller.Offset = new Vector(0, PianoRoll.RowTop(84));
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void OnCellWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is Control { DataContext: SequenceCellViewModel cell } && ViewModel is { } vm)
        {
            vm.ChangePattern(cell, e.Delta.Y > 0 ? +1 : -1);
            e.Handled = true;
        }
    }
}

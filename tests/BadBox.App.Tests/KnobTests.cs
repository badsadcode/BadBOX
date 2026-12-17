using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using BadBox.App.Controls;

namespace BadBox.App.Tests;

public class KnobTests
{
    private static (Window Window, Knob Knob, Point Centre) Show(double value = 0.5, int steps = 0)
    {
        var knob = new Knob { Value = value, Steps = steps };
        var window = new Window { Width = 200, Height = 200, Content = knob };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var centre = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), window)!.Value;
        return (window, knob, centre);
    }

    private static int _drags;

    /// <summary>Each drag starts somewhere new, so two quick drags aren't taken for a double-click (which resets).</summary>
    private static void Drag(Window window, Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var shift = new Point(++_drags % 2 == 0 ? 12 : -12, 12);
        from += shift;
        to += shift;
        window.MouseDown(from, MouseButton.Left, modifiers);
        window.MouseMove(to, modifiers);
        window.MouseUp(to, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Clicking_does_not_jump_and_dragging_up_turns_it_up()
    {
        var (window, knob, centre) = Show(0.5);

        window.MouseDown(centre + new Point(-20, 20), MouseButton.Left);
        window.MouseUp(centre + new Point(-20, 20), MouseButton.Left);
        Assert.Equal(0.5, knob.Value, 6);

        Drag(window, centre, centre - new Point(0, Knob.DragRange * 0.25));
        Assert.Equal(0.75, knob.Value, 6);

        Drag(window, centre, centre + new Point(0, Knob.DragRange)); // past the end: clamped
        Assert.Equal(0, knob.Value, 6);
    }

    [AvaloniaFact]
    public void Dragging_right_also_turns_it_up_and_shift_is_ten_times_finer()
    {
        var (window, knob, centre) = Show(0.5);

        Drag(window, centre, centre + new Point(Knob.DragRange * 0.1, 0));
        Assert.Equal(0.6, knob.Value, 6);

        Drag(window, centre, centre - new Point(0, Knob.DragRange * 0.5), RawInputModifiers.Shift);
        Assert.Equal(0.65, knob.Value, 6);
    }

    [AvaloniaFact]
    public void Wheel_and_arrow_keys_make_small_steps()
    {
        var (window, knob, centre) = Show(0.5);

        window.MouseWheel(centre, new Vector(0, 1));
        Assert.Equal(0.51, knob.Value, 6);

        knob.Focus();
        window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
        Assert.Equal(0.509, knob.Value, 6);
    }

    [AvaloniaFact]
    public void Stepped_knobs_click_from_step_to_step()
    {
        var (window, knob, centre) = Show(0, steps: 5); // 0, .25, .5, .75, 1

        Drag(window, centre, centre - new Point(0, Knob.DragRange * 0.1)); // not yet halfway to the next step
        Assert.Equal(0, knob.Value, 6);
        Drag(window, centre, centre - new Point(0, Knob.DragRange * 0.2));
        Assert.Equal(0.25, knob.Value, 6);

        window.MouseWheel(centre, new Vector(0, 1));
        Assert.Equal(0.5, knob.Value, 6);
    }
}

using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;

namespace BadBox.Midi;

/// <summary>A MIDI keyboard (or any MIDI input). Behind an interface so the app can be tested with a fake.</summary>
public interface IMidiKeyboard : IDisposable
{
    /// <summary>Connected MIDI inputs. Empty when there are none or MIDI isn't available (see <see cref="UnavailableReason"/>).</summary>
    IReadOnlyList<string> DeviceNames();

    /// <summary>Why MIDI input can't work on this computer, or null if it can.</summary>
    string? UnavailableReason { get; }

    /// <summary>The input being listened to, or null.</summary>
    string? OpenDevice { get; }

    /// <summary>Starts listening to a device (closing any other). False with a reason if it can't.</summary>
    bool Open(string name, out string error);

    void Close();

    /// <summary>A key went down: pitch (MIDI note) and velocity (1–127). Raised on a MIDI thread, not the UI thread.</summary>
    event Action<int, int>? NoteOn;

    /// <summary>A key was released (pitch). Raised on a MIDI thread.</summary>
    event Action<int>? NoteOff;
}

/// <summary>MIDI input through DryWetMIDI: works on Windows and macOS. Elsewhere it reports itself unavailable.</summary>
public sealed class DryWetMidiKeyboard : IMidiKeyboard
{
    private InputDevice? _device;

    public event Action<int, int>? NoteOn;
    public event Action<int>? NoteOff;

    public string? UnavailableReason { get; private set; }
    public string? OpenDevice => _device?.Name;

    public IReadOnlyList<string> DeviceNames()
    {
        try
        {
            UnavailableReason = null;
            return [.. InputDevice.GetAll().Select(d => d.Name).Order()];
        }
        catch (Exception ex)
        {
            // e.g. Linux, where the library has no MIDI device support.
            UnavailableReason = $"MIDI input isn't available here ({ex.GetType().Name}).";
            return [];
        }
    }

    public bool Open(string name, out string error)
    {
        Close();
        try
        {
            _device = InputDevice.GetByName(name);
            _device.EventReceived += OnEvent;
            _device.StartEventsListening();
            error = "";
            return true;
        }
        catch (Exception ex)
        {
            Close();
            error = $"Could not open {name}: {ex.Message}";
            return false;
        }
    }

    private void OnEvent(object? sender, MidiEventReceivedEventArgs e)
    {
        switch (e.Event)
        {
            // A note-on with velocity 0 is how many keyboards say "note off".
            case NoteOnEvent on when on.Velocity > 0:
                NoteOn?.Invoke(on.NoteNumber, on.Velocity);
                break;
            case NoteOnEvent on:
                NoteOff?.Invoke(on.NoteNumber);
                break;
            case NoteOffEvent off:
                NoteOff?.Invoke(off.NoteNumber);
                break;
        }
    }

    public void Close()
    {
        if (_device is null)
            return;
        _device.EventReceived -= OnEvent;
        try
        {
            _device.StopEventsListening();
        }
        catch (Exception)
        {
            // Unplugged mid-session: nothing left to stop.
        }
        _device.Dispose();
        _device = null;
    }

    public void Dispose() => Close();
}

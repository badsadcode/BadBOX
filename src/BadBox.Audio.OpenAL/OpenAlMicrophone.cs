using BadBox.Audio.Transcription;
using Silk.NET.OpenAL;
using Silk.NET.OpenAL.Extensions.EXT;

namespace BadBox.Audio.OpenAL;

/// <summary>
/// Records from the default microphone through OpenAL Soft's capture extension. A background thread collects
/// samples every ~20 ms; the recording is kept in memory (a few minutes of mono 16-bit is a few MB).
/// </summary>
public sealed unsafe class OpenAlMicrophone : IMicrophone
{
    public const int SampleRate = 44100;
    private const int DeviceBufferSamples = SampleRate; // one second of slack in OpenAL's own buffer

    private readonly object _lock = new();
    private readonly List<short> _recorded = [];
    private ALContext? _alc;
    private Capture? _capture;
    private Device* _device;
    private Thread? _thread;
    private volatile bool _running;
    private volatile float _level;

    public bool IsRecording => _running;
    public float Level => _level;

    public double Seconds
    {
        get
        {
            lock (_lock)
                return (double)_recorded.Count / SampleRate;
        }
    }

    public bool Start(out string error)
    {
        Stop();
        try
        {
            _alc ??= LoadOpenAl();
            if (_capture is null && !_alc.TryGetExtension<Capture>(null, out _capture))
            {
                error = "This computer's audio system doesn't offer microphone recording.";
                return false;
            }
            _device = _capture!.CaptureOpenDevice(null, SampleRate, BufferFormat.Mono16, DeviceBufferSamples);
            if (_device == null)
            {
                error = "No microphone found. Check that one is connected and allowed (Windows: Settings → Privacy → Microphone).";
                return false;
            }
            lock (_lock)
                _recorded.Clear();
            _capture.CaptureStart(_device);
            _running = true;
            _thread = new Thread(Collect) { IsBackground = true, Name = "BadBox microphone" };
            _thread.Start();
            error = "";
            return true;
        }
        catch (Exception ex)
        {
            error = $"Microphone unavailable: {ex.Message}";
            return false;
        }
    }

    private static ALContext LoadOpenAl()
    {
        try
        {
            return ALContext.GetApi(soft: true); // the bundled OpenAL Soft
        }
        catch (Exception)
        {
            return ALContext.GetApi(soft: false);
        }
    }

    private void Collect()
    {
        var buffer = new short[DeviceBufferSamples];
        while (_running)
        {
            Thread.Sleep(20);
            Drain(buffer);
        }
        Drain(buffer); // whatever arrived just before stopping
    }

    private void Drain(short[] buffer)
    {
        int available = 0;
        _capture!.GetContextProperty(_device, GetCaptureContextInteger.CaptureSamples, 1, &available);
        available = Math.Min(available, buffer.Length);
        if (available <= 0)
            return;
        fixed (short* pointer = buffer)
            _capture.CaptureSamples(_device, pointer, available);

        int peak = 0;
        for (int i = 0; i < available; i++)
            peak = Math.Max(peak, Math.Abs((int)buffer[i]));
        _level = Math.Max(peak / 32768f, _level * 0.8f); // falls back gently, like a meter

        lock (_lock)
            _recorded.AddRange(buffer.AsSpan(0, available));
    }

    public MonoAudio Stop()
    {
        if (_running)
        {
            _running = false;
            _thread?.Join();
            _thread = null;
            _capture!.CaptureStop(_device);
            _capture.CaptureCloseDevice(_device);
            _device = null;
            _level = 0;
        }
        lock (_lock)
            return new MonoAudio([.. _recorded.Select(s => s / 32768f)], SampleRate);
    }

    public void Dispose()
    {
        Stop();
        // Only the context: the capture extension came from it and shares its native library, so disposing
        // both frees the library twice (an exception, which would crash the app on exit).
        _alc?.Dispose();
        _alc = null;
        _capture = null;
    }
}

using Silk.NET.OpenAL;

namespace BadBox.Audio.OpenAL;

/// <summary>
/// Real-time playback through OpenAL Soft. A background thread keeps a small queue of buffers
/// filled from the <see cref="ISampleSource"/>; OpenAL plays them back-to-back.
/// </summary>
/// <remarks>
/// Latency is roughly BufferCount × BufferFrames / SampleRate (~46 ms with the defaults): short enough
/// that note previews feel immediate, long enough to survive the pump thread waking up late.
/// </remarks>
public sealed unsafe class OpenAlOutput : IAudioOutput
{
    private const int BufferCount = 4;
    private const int BufferFrames = 512;

    private readonly ALContext _alc;
    private readonly AL _al;
    private readonly Device* _device;
    private readonly Context* _context;
    private readonly uint _source;
    private readonly uint[] _buffers = new uint[BufferCount];

    private Thread? _thread;
    private volatile bool _running;
    private ISampleSource? _sampleSource;

    private OpenAlOutput(ALContext alc, AL al, Device* device, Context* context, string deviceName)
    {
        _alc = alc;
        _al = al;
        _device = device;
        _context = context;
        Name = $"OpenAL · {deviceName}";
        _source = _al.GenSource();
        for (int i = 0; i < BufferCount; i++)
            _buffers[i] = _al.GenBuffer();
    }

    public string Name { get; }
    public int SampleRate => 44100;
    public bool IsPlaying => _running;
    public double LatencySeconds => (double)BufferCount * BufferFrames / SampleRate;

    /// <summary>Opens the default audio device. Returns null and an explanation if that's not possible.</summary>
    public static OpenAlOutput? TryCreate(out string error)
    {
        try
        {
            // Prefer the bundled OpenAL Soft; fall back to a system-installed OpenAL.
            ALContext alc;
            AL al;
            try
            {
                alc = ALContext.GetApi(soft: true);
                al = AL.GetApi(soft: true);
            }
            catch (Exception)
            {
                alc = ALContext.GetApi(soft: false);
                al = AL.GetApi(soft: false);
            }

            var device = alc.OpenDevice(string.Empty);
            if (device == null)
            {
                error = "No audio device found";
                return null;
            }

            var context = alc.CreateContext(device, null);
            if (context == null || !alc.MakeContextCurrent(context))
            {
                alc.CloseDevice(device);
                error = "Could not start OpenAL on the audio device";
                return null;
            }

            string name = alc.GetContextProperty(device, GetContextString.DeviceSpecifier) ?? "default device";
            error = string.Empty;
            return new OpenAlOutput(alc, al, device, context, name);
        }
        catch (Exception ex)
        {
            error = $"Audio unavailable: {ex.Message}";
            return null;
        }
    }

    public void Start(ISampleSource source)
    {
        Stop();
        _sampleSource = source;
        _running = true;
        _thread = new Thread(Pump) { IsBackground = true, Name = "BadBox audio", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
    }

    private void Pump()
    {
        var floats = new float[BufferFrames * 2]; // interleaved stereo
        var pcm = new short[BufferFrames * 2];
        var one = new uint[1];
        var source = _sampleSource!;

        // Prime every buffer, then start playing.
        foreach (var buffer in _buffers)
            Fill(buffer, source, floats, pcm);
        _al.SourceQueueBuffers(_source, _buffers);
        _al.SourcePlay(_source);

        while (_running)
        {
            _al.GetSourceProperty(_source, GetSourceInteger.BuffersProcessed, out int processed);
            while (processed-- > 0 && _running)
            {
                _al.SourceUnqueueBuffers(_source, one);
                Fill(one[0], source, floats, pcm);
                _al.SourceQueueBuffers(_source, one);
            }

            // If we fell behind (e.g. the system was busy) OpenAL stops by itself; kick it back on.
            _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
            if (state != (int)SourceState.Playing)
                _al.SourcePlay(_source);

            Thread.Sleep(5);
        }

        _al.SourceStop(_source);
        // Detach all buffers so the next Start can queue them again.
        _al.SetSourceProperty(_source, SourceInteger.Buffer, 0);
    }

    private void Fill(uint buffer, ISampleSource source, float[] floats, short[] pcm)
    {
        source.Read(floats);
        for (int i = 0; i < floats.Length; i++)
            pcm[i] = (short)(Math.Clamp(floats[i], -1f, 1f) * short.MaxValue);
        _al.BufferData(buffer, BufferFormat.Stereo16, pcm, SampleRate);
    }

    public void Dispose()
    {
        Stop();
        _al.DeleteSource(_source);
        _al.DeleteBuffers(_buffers);
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
        _al.Dispose();
        _alc.Dispose();
    }
}

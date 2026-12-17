using BadBox.Audio.Effects;
using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// Everything one channel does to sound, block by block:
/// voices → (mono) distortion → bitcrush → pan → (stereo) chorus → delay → reverb → volume → mix bus.
/// Used for song channels (by <see cref="Sequencer"/>) and for note previews (by <see cref="LiveMixer"/>).
/// </summary>
/// <remarks>
/// Effects keep ringing after the last note (echoes, reverb tails), so a channel keeps processing until its
/// output has been silent for <see cref="TailSeconds"/>; after that it costs nothing until the next note.
/// Effect objects are created the first time they're switched on, so unused effects use no memory.
/// </remarks>
internal sealed class ChannelProcessor(int id, int sampleRate, int seed = 1)
{
    private const int MaxVoices = 64;

    /// <summary>Longest silence an effect tail can have before it's considered over (longer than the max delay time).</summary>
    private const double TailSeconds = StereoDelay.MaxSeconds + 0.5;

    private const float SilenceThreshold = 1e-5f;

    // Volume/pan changes glide over ~5 ms instead of jumping, which would click.
    private readonly float _smoothing = (float)(1 - Math.Exp(-1.0 / (0.005 * sampleRate)));
    private readonly List<Voice> _voices = new(MaxVoices);
    private readonly Random _random = new(seed); // unison start phases; seeded so renders are repeatable
    private float[] _mono = [], _left = [], _right = [];

    private Bitcrusher? _bitcrusher;
    private Chorus? _chorus;
    private StereoDelay? _delay;
    private Reverb? _reverb;

    private float _panLeft, _panRight, _targetPanLeft, _targetPanRight;
    private float _volume, _targetVolume;
    private double _lastPitch = double.NaN;
    private int _silentFrames = int.MaxValue / 2;

    public int Id { get; } = id;

    /// <summary>No notes sounding and no effect tail left: nothing to compute.</summary>
    public bool IsIdle => _voices.Count == 0 && _silentFrames >= TailSeconds * sampleRate;

    /// <summary>Sets pan and volume (0 when muted). <paramref name="snap"/> jumps there instead of gliding.</summary>
    public void SetMix(float pan, float volume, bool snap)
    {
        (_targetPanLeft, _targetPanRight) = Panning.Gains(pan, 1f);
        _targetVolume = volume;
        if (snap)
        {
            (_panLeft, _panRight, _volume) = (_targetPanLeft, _targetPanRight, _targetVolume);
        }
    }

    /// <summary>Starts a note: one voice, or several detuned copies with unison.</summary>
    /// <param name="started">If given, receives the voices started, so the caller can release them later.</param>
    public void NoteOn(Instrument instrument, int pitch, long lengthSamples, double velocity = 1, List<Voice>? started = null)
    {
        int copies = Math.Clamp(instrument.Unison.Voices, 1, UnisonSettings.MaxVoices);
        // Copies add up, so each is quieter; velocity scales the whole note.
        float gain = (float)Math.Clamp(velocity, 0, 1) / MathF.Sqrt(copies);
        for (int i = 0; i < copies; i++)
        {
            double cents = copies == 1 ? 0 : instrument.Unison.Spread * ((double)i / (copies - 1) - 0.5);
            double phase = copies == 1 ? 0 : _random.NextDouble();
            if (_voices.Count >= MaxVoices)
                _voices.RemoveAt(0); // steal the oldest voice
            var voice = new Voice(instrument, pitch, _lastPitch, lengthSamples, sampleRate, cents, gain, phase);
            _voices.Add(voice);
            started?.Add(voice);
        }
        _lastPitch = pitch;
        _silentFrames = 0;
    }

    /// <summary>Prepares the internal buffers for a block of <paramref name="frames"/>.</summary>
    public void BeginBlock(int frames)
    {
        if (_mono.Length < frames)
        {
            _mono = new float[frames];
            _left = new float[frames];
            _right = new float[frames];
        }
        _mono.AsSpan(0, frames).Clear();
    }

    /// <summary>Renders the sounding voices into part of the block (the sequencer splits blocks at note starts).</summary>
    public void RenderVoices(int start, int count)
    {
        var span = _mono.AsSpan(start, count);
        for (int v = _voices.Count - 1; v >= 0; v--)
        {
            _voices[v].Render(span);
            if (_voices[v].IsFinished)
                _voices.RemoveAt(v);
        }
    }

    /// <summary>Runs effects and adds the channel's stereo output into <paramref name="output"/> (interleaved).</summary>
    public void FinishBlock(Span<float> output, int frames, Instrument instrument, double tempo)
    {
        if (IsIdle)
        {
            (_panLeft, _panRight, _volume) = (_targetPanLeft, _targetPanRight, _targetVolume);
            return;
        }

        var effects = instrument.Effects;
        var mono = _mono.AsSpan(0, frames);
        if (effects.Distortion.Enabled)
            Distortion.Process(mono, effects.Distortion);
        if (effects.Bitcrush.Enabled)
            (_bitcrusher ??= new Bitcrusher()).Process(mono, effects.Bitcrush);

        var left = _left.AsSpan(0, frames);
        var right = _right.AsSpan(0, frames);
        for (int i = 0; i < frames; i++)
        {
            _panLeft += (_targetPanLeft - _panLeft) * _smoothing;
            _panRight += (_targetPanRight - _panRight) * _smoothing;
            left[i] = mono[i] * _panLeft;
            right[i] = mono[i] * _panRight;
        }

        if (effects.Chorus.Enabled)
            (_chorus ??= new Chorus(sampleRate)).Process(left, right, effects.Chorus);
        if (effects.Delay.Enabled)
            (_delay ??= new StereoDelay(sampleRate)).Process(left, right, effects.Delay, tempo);
        if (effects.Reverb.Enabled)
            (_reverb ??= new Reverb(sampleRate)).Process(left, right, effects.Reverb);

        float peak = 0f;
        for (int i = 0; i < frames; i++)
        {
            _volume += (_targetVolume - _volume) * _smoothing;
            float l = left[i] * _volume, r = right[i] * _volume;
            output[2 * i] += l;
            output[2 * i + 1] += r;
            peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
        }

        // Without effects, the channel is done the moment its last voice ends.
        // With effects, count how long the output has been silent, so echoes and reverb tails can finish.
        if (!effects.AnyEnabled)
            _silentFrames = _voices.Count > 0 ? 0 : int.MaxValue / 2;
        else if (_voices.Count > 0 || peak > SilenceThreshold)
            _silentFrames = 0;
        else
            _silentFrames += frames;
    }
}

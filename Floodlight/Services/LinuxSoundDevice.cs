using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NLayer;

namespace Floodlight.Services;

/// <summary>Takes the finished sound: 44100 Hz, stereo, as float.</summary>
public interface ISoundOutput
{
    bool Open();
    /// <summary>Waits until there is room for it. false = the connection is lost.</summary>
    bool Write(float[] samples);
    void Close();
}

/// <summary>PulseAudio. Systems with PipeWire understand it as well, so nearly every desktop has it.</summary>
public class PulseOutput : ISoundOutput
{
    private const string Library = "libpulse-simple.so.0";
    private const int Playback = 1, Float32 = 5;
    // A goal should not be heard too late
    private const double DelaySeconds = 0.06;

    [StructLayout(LayoutKind.Sequential)]
    private struct Format
    {
        public int Type;
        public uint Rate;
        public byte Channels;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferSizes
    {
        public uint Maximum, Target, Start, Request, Fragment;
    }

    [DllImport(Library)] private static extern IntPtr pa_simple_new([MarshalAs(UnmanagedType.LPUTF8Str)] string? server, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        int direction, [MarshalAs(UnmanagedType.LPUTF8Str)] string? device, [MarshalAs(UnmanagedType.LPUTF8Str)] string stream, in Format format, IntPtr map, in BufferSizes sizes, out int error);
    [DllImport(Library)] private static extern int pa_simple_write(IntPtr self, float[] data, nuint bytes, out int error);
    [DllImport(Library)] private static extern void pa_simple_free(IntPtr self);

    private IntPtr _connection;

    public static bool IsPossible => NativeLibrary.TryLoad(Library, out _);

    public bool Open()
    {
        var format = new Format { Type = Float32, Rate = LinuxSoundDevice.Rate, Channels = LinuxSoundDevice.Channels };
        // The largest number = the server decides
        var sizes = new BufferSizes
        {
            Maximum = uint.MaxValue, Start = uint.MaxValue, Request = uint.MaxValue, Fragment = uint.MaxValue,
            Target = (uint)(LinuxSoundDevice.Rate * DelaySeconds) * LinuxSoundDevice.Channels * sizeof(float)
        };
        _connection = pa_simple_new(null, "Floodlight", Playback, null, "Floodlight", format, IntPtr.Zero, sizes, out int error);
        if (_connection == IntPtr.Zero) Console.WriteLine($"Sounds: PulseAudio error {error}");
        return _connection != IntPtr.Zero;
    }

    public bool Write(float[] samples) => pa_simple_write(_connection, samples, (nuint)(samples.Length * sizeof(float)), out _) >= 0;

    public void Close()
    {
        if (_connection != IntPtr.Zero) pa_simple_free(_connection);
        _connection = IntPtr.Zero;
    }
}

/// <summary>Plays MP3 and wave files on Linux. Decodes and mixes them itself, only the result goes to the system.</summary>
public class LinuxSoundDevice : ISoundDevice
{
    public const int Rate = 44100, Channels = 2;
    // 20 milliseconds
    private const int StepFrames = Rate / 50;
    // The connection stays open for a while, so the next sound starts at once
    private const int QuietSteps = 250;
    private const int RetryMilliseconds = 2000;

    private readonly ISoundOutput _output;
    private readonly Dictionary<int, SoundVoice> _voices = new();
    private readonly AutoResetEvent _work = new(false);

    public LinuxSoundDevice(ISoundOutput output)
    {
        _output = output;
        new Thread(Run) { IsBackground = true, Name = "Sound output", Priority = ThreadPriority.AboveNormal }.Start();
    }

    public double Open(int id, string path)
    {
        try
        {
            var voice = new SoundVoice(SoundReader.Open(path));
            if (voice.Length <= 0)
            {
                voice.Dispose();
                return 0;
            }
            lock (_voices) _voices[id] = voice;
            return voice.Length;
        }
        catch (Exception ex)
        {
            // Any damaged file, the decoder has no exception of its own
            Console.WriteLine($"Sounds: {Path.GetFileName(path)}: {ex.Message}");
            return 0;
        }
    }

    public void Play(int id)
    {
        lock (_voices)
            if (_voices.TryGetValue(id, out var voice)) voice.IsPlaying = true;
        _work.Set();
    }

    public void SetVolume(int id, double volume)
    {
        lock (_voices)
            if (_voices.TryGetValue(id, out var voice)) voice.Volume = (float)Math.Clamp(volume, 0, 1);
    }

    public void Close(int id)
    {
        lock (_voices)
            if (_voices.Remove(id, out var voice)) voice.Dispose();
    }

    private void Run()
    {
        var mix = new float[StepFrames * Channels];
        bool isOpen = false;
        int quiet = 0;
        while (true)
        {
            try
            {
                bool isPlaying;
                lock (_voices) isPlaying = _voices.Values.Any(v => v.IsPlaying);
                quiet = isPlaying ? 0 : quiet + 1;
                if (!isPlaying && (!isOpen || quiet > QuietSteps))
                {
                    if (isOpen) _output.Close();
                    isOpen = false;
                    _work.WaitOne();
                    continue;
                }
                if (!isOpen && !(isOpen = _output.Open()))
                {
                    Thread.Sleep(RetryMilliseconds);
                    continue;
                }
                Array.Clear(mix);
                lock (_voices)
                    foreach (var voice in _voices.Values.Where(v => v.IsPlaying)) voice.AddTo(mix);
                for (int i = 0; i < mix.Length; i++) mix[i] = Math.Clamp(mix[i], -1, 1);
                if (_output.Write(mix)) continue;
                _output.Close();
                isOpen = false;
            }
            catch (Exception ex)
            {
                // A sound must never end the game
                Console.WriteLine($"Sounds: {ex.Message}");
                Thread.Sleep(RetryMilliseconds);
            }
        }
    }
}

/// <summary>One file while it is played.</summary>
public sealed class SoundVoice(SoundReader reader) : IDisposable
{
    private readonly float[] _buffer = new float[4096 / reader.Channels * reader.Channels];
    private readonly double _step = reader.Rate / (double)LinuxSoundDevice.Rate;
    private int _filled, _next;
    private bool _isOver;
    // Two neighbours in the file and the place between them, for files with another rate
    private (float Left, float Right) _before, _after;
    private double _place = 1;
    private float _volume;

    public double Length => reader.Length;
    public bool IsPlaying { get; set; }
    public float Volume { get; set; }

    public void AddTo(float[] mix)
    {
        int frames = mix.Length / LinuxSoundDevice.Channels;
        // A jump of the volume would crackle
        float change = (Volume - _volume) / frames;
        for (int i = 0; i < frames; i++)
        {
            while (_place >= 1)
            {
                _before = _after;
                _after = ReadFrame();
                _place--;
            }
            _volume += change;
            mix[i * 2] += (float)(_before.Left + (_after.Left - _before.Left) * _place) * _volume;
            mix[i * 2 + 1] += (float)(_before.Right + (_after.Right - _before.Right) * _place) * _volume;
            _place += _step;
        }
        _volume = Volume;
    }

    private (float, float) ReadFrame()
    {
        if (_next >= _filled)
        {
            if (!_isOver)
                try
                {
                    _filled = reader.Read(_buffer);
                    _filled -= _filled % reader.Channels;
                }
                catch (Exception ex)
                {
                    // Damaged in the middle: the rest stays silent
                    Console.WriteLine($"Sounds: {ex.Message}");
                    _filled = 0;
                }
            _next = 0;
            if (_isOver || _filled == 0)
            {
                (_isOver, _filled) = (true, 0);
                return (0, 0);
            }
        }
        float left = _buffer[_next], right = reader.Channels > 1 ? _buffer[_next + 1] : left;
        _next += reader.Channels;
        return (left, right);
    }

    public void Dispose() => reader.Dispose();
}

/// <summary>Reads a sound file piece by piece.</summary>
public abstract class SoundReader : IDisposable
{
    public int Rate { get; protected init; }
    public int Channels { get; protected init; }
    /// <summary>In seconds.</summary>
    public double Length { get; protected init; }

    /// <summary>Number of values, 0 = end of the file.</summary>
    public abstract int Read(float[] buffer);
    public abstract void Dispose();

    public static SoundReader Open(string path) => Path.GetExtension(path).ToLowerInvariant() == ".wav" ? new WaveReader(path) : new Mp3Reader(path);
}

public class Mp3Reader : SoundReader
{
    private readonly MpegFile _file;

    public Mp3Reader(string path)
    {
        _file = new MpegFile(path);
        (Rate, Channels, Length) = (_file.SampleRate, _file.Channels, _file.Duration.TotalSeconds);
    }

    public override int Read(float[] buffer) => _file.ReadSamples(buffer, 0, buffer.Length);
    public override void Dispose() => _file.Dispose();
}

public class WaveReader : SoundReader
{
    private const int Pcm = 1, Float = 3, Extensible = 0xFFFE;
    private readonly BinaryReader _reader;
    private readonly int _format, _bytes;
    private long _left;

    public WaveReader(string path)
    {
        _reader = new BinaryReader(File.OpenRead(path));
        try
        {
            var stream = _reader.BaseStream;
            if (ReadName() != "RIFF") throw new InvalidDataException("no wave file");
            stream.Position = 12;
            while (true)
            {
                string name = ReadName();
                long size = _reader.ReadUInt32();
                long start = stream.Position;
                if (name == "data")
                {
                    // Unfinished files have a wrong size
                    _left = Math.Min(size, stream.Length - start);
                    break;
                }
                if (name == "fmt ")
                {
                    _format = _reader.ReadUInt16();
                    Channels = _reader.ReadUInt16();
                    Rate = _reader.ReadInt32();
                    stream.Position += 6;
                    _bytes = _reader.ReadUInt16() / 8;
                    if (_format == Extensible)
                    {
                        stream.Position += 8;
                        _format = _reader.ReadUInt16();
                    }
                }
                // Always an even number
                stream.Position = start + size + size % 2;
            }
            if (Channels < 1 || Rate < 1 || !(_format == Pcm && _bytes is >= 1 and <= 4 || _format == Float && _bytes == 4)) throw new InvalidDataException("unknown wave format");
            Length = _left / (double)(Rate * (long)Channels * _bytes);
        }
        catch
        {
            _reader.Dispose();
            throw;
        }
    }

    private string ReadName() => Encoding.ASCII.GetString(_reader.ReadBytes(4));

    public override int Read(float[] buffer)
    {
        var data = _reader.ReadBytes((int)Math.Min(_left, buffer.Length * (long)_bytes));
        _left -= data.Length;
        int count = data.Length / _bytes;
        for (int i = 0; i < count; i++)
        {
            int at = i * _bytes;
            buffer[i] = _format == Float ? BitConverter.ToSingle(data, at) : _bytes switch
            {
                1 => (data[at] - 128) / 128f,
                2 => BitConverter.ToInt16(data, at) / 32768f,
                3 => (data[at] << 8 | data[at + 1] << 16 | data[at + 2] << 24) / 2147483648f,
                _ => BitConverter.ToInt32(data, at) / 2147483648f
            };
        }
        return count;
    }

    public override void Dispose() => _reader.Dispose();
}

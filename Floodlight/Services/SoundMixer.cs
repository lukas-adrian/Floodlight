using System;
using System.Collections.Generic;
using System.Linq;

namespace Floodlight.Services;

/// <summary>What really makes the noise.</summary>
public interface ISoundDevice
{
    /// <summary>Length in seconds, 0 = the file cannot be played.</summary>
    double Open(int id, string path);
    void Play(int id);
    void SetVolume(int id, double volume);
    void Close(int id);
}

public enum SoundChannel
{
    // The first two run without end
    Music,
    Stadium,
    Fans,
    Event,
    Preview
}

/// <summary>
/// Plays several sounds at once. Nothing starts or ends abruptly: every sound is faded in and out,
/// and in an endless channel the next one already begins while the last one gets quieter.
/// </summary>
public class SoundMixer(ISoundDevice device, Random random)
{
    private const double LoopFade = 2.5;
    private const double FanFade = 1.5;
    private const double StartFade = 0.12;
    private const double StopFade = 1.2;
    private const double SkipFade = 0.8;
    // A busy computer must not make the volume jump
    private const double LongestStep = 0.04;
    private const int MostEvents = 3;
    // Shorter ones in an endless channel are little jokes between the songs. They are not mixed with them, nobody would hear their start
    private const double ShortSeconds = 12;

    private class Voice
    {
        public int Id { get; init; }
        public SoundChannel Channel { get; init; }
        public double Length { get; init; }
        public double Level { get; init; }
        public double FadeOut { get; init; }
        public double Time { get; set; }
        // 0 to 1, moves with Speed per second
        public double Gain { get; set; }
        public double Speed { get; set; }
        public bool IsEnding { get; set; }
        public bool IsWaiting { get; set; }
        public bool IsSilent { get; set; }
    }

    private class Loop
    {
        public List<string> Files { get; init; } = [];
        public double Level { get; init; }
        public string Last { get; set; } = "";
        // Everything is played once before something comes again
        public List<string> Rest { get; set; } = [];
    }

    // Now and then one of these instead of the normal files
    private readonly Dictionary<SoundChannel, (List<string> Files, double Chance)> _extras = new();
    private readonly List<Voice> _voices = [];
    private readonly Dictionary<SoundChannel, Loop> _loops = new();
    private int _lastId;

    // 0 to 1, from the settings
    public double SoundVolume { get; set; } = 0.8;
    public double MusicVolume { get; set; } = 0.5;

    // During a match there is no music
    public bool IsMatch { get; set; }

    public bool IsIdle => _voices.Count == 0 && !_loops.Keys.Any(CanRun);
    public bool IsPlaying(SoundChannel channel) => _voices.Any(v => v.Channel == channel && !v.IsEnding);

    private double GetVolume(SoundChannel channel) => channel switch { SoundChannel.Music => MusicVolume, SoundChannel.Preview => 1, _ => SoundVolume };

    private bool CanRun(SoundChannel channel) => _loops[channel].Files.Count > 0 && GetVolume(channel) > 0
        // The song after a victory comes first
        && (channel != SoundChannel.Music || !IsMatch && !_voices.Any(v => v.Channel is SoundChannel.Fans or SoundChannel.Event or SoundChannel.Preview));

    /// <summary>The files of an endless channel. An empty list ends it.</summary>
    public void SetLoop(SoundChannel channel, List<string> files, double level = 1)
    {
        if (_loops.TryGetValue(channel, out var old) && old.Files.SequenceEqual(files)) return;
        _loops[channel] = new Loop { Files = files.ToList(), Level = level };
        Stop(channel, LoopFade);
    }

    /// <summary>For special days. What is playing goes on to its end.</summary>
    public void SetExtra(SoundChannel channel, List<string> files, double chance) => _extras[channel] = (files.ToList(), chance);

    public void Play(SoundChannel channel, string path, double level = 1)
    {
        if (GetVolume(channel) <= 0) return;
        // A goal is more important than a song
        if (channel == SoundChannel.Event) Stop(SoundChannel.Fans, StopFade);
        if (channel is SoundChannel.Fans or SoundChannel.Preview) Stop(channel, StopFade);
        foreach (var voice in _voices.Where(v => v.Channel == SoundChannel.Event && !v.IsEnding).SkipLast(MostEvents - 1).ToList())
            if (channel == SoundChannel.Event) End(voice, StopFade);
        Start(channel, path, level, channel == SoundChannel.Fans ? FanFade / 2 : StartFade, FanFade);
    }

    public void Stop(SoundChannel channel, double seconds = StopFade)
    {
        foreach (var voice in _voices.Where(v => v.Channel == channel && !v.IsEnding)) End(voice, seconds);
    }

    /// <summary>The next file of an endless channel. The present one gets quieter meanwhile.</summary>
    public void Skip(SoundChannel channel) => Stop(channel, SkipFade);

    /// <summary>File that is running in an endless channel, otherwise empty.</summary>
    public string GetPresent(SoundChannel channel) => IsPlaying(channel) && _loops.TryGetValue(channel, out var loop) ? loop.Last : "";

    private static void End(Voice voice, double seconds)
    {
        voice.IsEnding = true;
        // Also one that is still getting louder needs the whole time from where it is
        voice.Speed = -Math.Max(voice.Gain, 0.05) / Math.Max(0.05, seconds);
    }

    private bool Start(SoundChannel channel, string path, double level, double fadeIn, double fadeOut)
    {
        int id = ++_lastId;
        double length = device.Open(id, path);
        if (length <= 0) return false;
        // Short sounds keep a middle part with full volume
        (fadeIn, fadeOut) = (Math.Min(fadeIn, length / 4), Math.Min(fadeOut, length / 3));
        bool isShort = channel == SoundChannel.Music && length < ShortSeconds;
        if (isShort) (fadeIn, fadeOut) = (Math.Min(0.05, length / 4), Math.Min(0.6, length / 3));
        var voice = new Voice { Id = id, Channel = channel, Length = length, Level = level, FadeOut = fadeOut, Speed = 1 / fadeIn, IsWaiting = isShort && _voices.Any(v => v.Channel == channel) };
        _voices.Add(voice);
        device.SetVolume(id, 0);
        if (!voice.IsWaiting) device.Play(id);
        return true;
    }

    /// <summary>Has to be called many times per second.</summary>
    public void Tick(double seconds)
    {
        foreach (var voice in _voices.ToList())
        {
            if (voice.IsWaiting && !voice.IsEnding)
            {
                if (_voices.Any(v => v != voice && v.Channel == voice.Channel)) continue;
                voice.IsWaiting = false;
                device.Play(voice.Id);
            }
            voice.Time += seconds;
            voice.Gain = Math.Clamp(voice.Gain + voice.Speed * Math.Min(seconds, LongestStep), 0, 1);
            // Silent just before the end, also when this was called too late
            if (!voice.IsEnding && voice.Time >= voice.Length - voice.FadeOut) End(voice, voice.Length - voice.Time - 0.15);
            if (voice.IsSilent)
            {
                device.Close(voice.Id);
                _voices.Remove(voice);
            }
            // Quiet first, closed one step later
            else if (voice.IsEnding && voice.Gain <= 0 || voice.Time >= voice.Length)
            {
                (voice.IsSilent, voice.IsEnding) = (true, true);
                device.SetVolume(voice.Id, 0);
            }
            // With this curve two sounds together stay as loud as one
            else device.SetVolume(voice.Id, Math.Sin(voice.Gain * Math.PI / 2) * voice.Level * GetVolume(voice.Channel));
        }

        foreach (var (channel, loop) in _loops)
        {
            if (!CanRun(channel))
            {
                Stop(channel, LoopFade);
                continue;
            }
            if (IsPlaying(channel)) continue;
            if (_extras.TryGetValue(channel, out var extra) && random.NextDouble() < extra.Chance && extra.Files.Where(f => f != loop.Last).ToList() is { Count: > 0 } special)
            {
                loop.Last = special[random.Next(special.Count)];
                if (!Start(channel, loop.Last, loop.Level, LoopFade, LoopFade)) extra.Files.Remove(loop.Last);
                continue;
            }
            if (loop.Rest.Count == 0) loop.Rest = loop.Files.ToList();
            // Also not twice in a row when the list starts again
            var files = loop.Rest.Count == 1 ? loop.Rest : loop.Rest.Where(f => f != loop.Last).ToList();
            loop.Last = files[random.Next(files.Count)];
            loop.Rest.Remove(loop.Last);
            // Otherwise a broken file would be tried again and again
            if (!Start(channel, loop.Last, loop.Level, LoopFade, LoopFade)) loop.Files.Remove(loop.Last);
        }
    }

    public void CloseAll()
    {
        foreach (var voice in _voices) device.Close(voice.Id);
        _voices.Clear();
    }
}

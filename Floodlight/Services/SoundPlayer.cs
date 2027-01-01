using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Floodlight.Core.Models;
using Floodlight.Core.Services;

namespace Floodlight.Services;

/// <summary>MP3 and wave files with the player of Windows itself. All calls have to come from the same thread.</summary>
public class WindowsSoundDevice : ISoundDevice
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciSendStringW")]
    private static extern int Send(string command, StringBuilder? answer, int size, IntPtr window);

    public double Open(int id, string path)
    {
        if (Send($"open \"{path}\" type mpegvideo alias s{id}", null, 0, IntPtr.Zero) != 0) return 0;
        var answer = new StringBuilder(32);
        Send($"set s{id} time format milliseconds", null, 0, IntPtr.Zero);
        if (Send($"status s{id} length", answer, answer.Capacity, IntPtr.Zero) == 0 && int.TryParse(answer.ToString(), out int length) && length > 0) return length / 1000.0;
        Close(id);
        return 0;
    }

    public void Play(int id) => Send($"play s{id}", null, 0, IntPtr.Zero);
    public void SetVolume(int id, double volume) => Send($"setaudio s{id} volume to {(int)Math.Round(Math.Clamp(volume, 0, 1) * 1000)}", null, 0, IntPtr.Zero);
    public void Close(int id) => Send($"close s{id}", null, 0, IntPtr.Zero);
}

/// <summary>All sounds of the game and the editor. On Windows and Linux, silent everywhere else.</summary>
public static class SoundPlayer
{
    private const int TickMilliseconds = 15;
    // The noise of the stadium stays behind the fans
    private const double StadiumLevel = 0.45;

    private static readonly BlockingCollection<Action<SoundMixer>> Orders = new();
    private static readonly object Lock = new();
    private static Thread? _thread;

    /// <summary>Another one for tests.</summary>
    public static Func<ISoundDevice>? CreateDevice { get; set; } = OperatingSystem.IsWindows() ? () => new WindowsSoundDevice()
        : OperatingSystem.IsLinux() && PulseOutput.IsPossible ? () => new LinuxSoundDevice(new PulseOutput()) : null;

    /// <summary>Some files have to be converted first. Not in the thread of the sounds, it would stutter.</summary>
    private static void Prepare(List<string> files, Action<List<string>> then)
    {
        if (CreateDevice == null) return;
        if (!files.Any(SoundConverter.IsNeeded)) then(files);
        else _ = Task.Run(() => then(files.Select(SoundConverter.GetPlayable).OfType<string>().ToList()));
    }

    private static void Do(Action<SoundMixer> order)
    {
        if (CreateDevice == null) return;
        lock (Lock)
            if (_thread == null)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "Sounds", Priority = ThreadPriority.AboveNormal };
                // Otherwise Windows does not load its player
                if (OperatingSystem.IsWindows()) _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
        Orders.Add(order);
    }

    private static void Run()
    {
        var mixer = new SoundMixer(CreateDevice!(), new Random());
        var watch = Stopwatch.StartNew();
        double last = 0;
        while (true)
        {
            try
            {
                // Without a sound the thread sleeps
                if (Orders.TryTake(out var order, mixer.IsIdle ? Timeout.Infinite : TickMilliseconds))
                {
                    if (mixer.IsIdle) last = watch.Elapsed.TotalSeconds;
                    order(mixer);
                }
                double now = watch.Elapsed.TotalSeconds;
                bool wasPreview = mixer.IsPlaying(SoundChannel.Preview);
                mixer.Tick(now - last);
                last = now;
                _song = mixer.GetPresent(SoundChannel.Music);
                if (wasPreview && !mixer.IsPlaying(SoundChannel.Preview)) PreviewEnded?.Invoke();
            }
            catch (Exception ex)
            {
                // A sound must never end the game
                Console.WriteLine($"Sounds: {ex.Message}");
            }
        }
    }

    /// <summary>In percent.</summary>
    public static void SetVolume(int sounds, int music)
    {
        bool isOn = music > 0;
        (bool wasOn, _isMusicOn) = (_isMusicOn, isOn);
        Do(m => (m.SoundVolume, m.MusicVolume) = (sounds / 100.0, music / 100.0));
        if (wasOn != isOn) MusicSwitched?.Invoke();
    }

    public static void SetVolume(GlobalSettings settings) =>
        SetVolume(settings.IsSoundOn ? settings.SoundVolume : 0, settings.IsMusicOn ? settings.MusicVolume : 0);

    private static bool _isMusicOn = true;
    /// <summary>The music was switched on or off.</summary>
    public static event Action? MusicSwitched;

    /// <summary>The music of the menus. It waits while a match is running.</summary>
    public static void StartMusic()
    {
        var files = SoundLibrary.GetStandard(SoundKind.Music);
        lock (Lock) _music = _music.Union(files).ToList();
        Prepare(files, list => Do(m => m.SetLoop(SoundChannel.Music, list)));
    }

    // Christmas songs are nice, but not only
    private const double ChristmasChance = 0.3;
    private static bool? _isChristmas;

    /// <summary>Day of the game, in the main menu the real one. From December 6th to 26th there are Christmas songs now and then.</summary>
    public static void SetDate(DateTime day)
    {
        bool isChristmas = day is { Month: 12, Day: >= 6 and <= 26 };
        if (isChristmas == _isChristmas) return;
        _isChristmas = isChristmas;
        var files = isChristmas ? SoundLibrary.GetStandard(SoundKind.MusicChristmas) : [];
        lock (Lock) _music = _music.Union(files).ToList();
        Prepare(files, list => Do(m => m.SetExtra(SoundChannel.Music, list, ChristmasChance)));
    }

    // Written by the thread of the sounds
    private static volatile string _song = "";
    // A converted file has another name
    private static List<string> _music = [];

    public static bool HasMusic => _isMusicOn && CreateDevice != null && SoundLibrary.GetStandard(SoundKind.Music).Count > 0;

    /// <summary>Name of the file, empty while there is no music.</summary>
    public static string SongTitle => _song is not { Length: > 0 } song ? ""
        : Path.GetFileNameWithoutExtension(_music.Find(f => SoundConverter.GetPlayable(f) == song) ?? song);

    public static void NextSong() => Do(m => m.Skip(SoundChannel.Music));

    // Counts the matches that were left: a sound that is still being converted must not start afterwards
    private static volatile int _visit;

    public static void StartMatch(Team home)
    {
        var files = SoundLibrary.Get(home, SoundKind.Stadium);
        Do(m => m.IsMatch = true);
        Prepare(files, list => Do(m =>
        {
            // It can be over already
            if (m.IsMatch) m.SetLoop(SoundChannel.Stadium, list, StadiumLevel);
        }));
        // A goal must be heard at once
        var others = SoundLibrary.ClubKinds.SelectMany(k => SoundLibrary.Get(home, k)).Where(SoundConverter.IsNeeded).ToList();
        if (others.Count > 0) Prepare(others, _ => { });
    }

    public static void EndMatch() => Do(m =>
    {
        m.IsMatch = false;
        m.SetLoop(SoundChannel.Stadium, []);
    });

    /// <summary>Another page than the match and its report. The song after the match ends there too.</summary>
    public static void LeaveMatch()
    {
        _visit++;
        Do(m =>
        {
            if (m.IsMatch) m.SetLoop(SoundChannel.Stadium, []);
            m.IsMatch = false;
            m.Stop(SoundChannel.Fans);
            m.Stop(SoundChannel.Event);
        });
    }

    public static void Play(IEnumerable<SoundCue> cues)
    {
        int visit = _visit;
        foreach (var cue in cues)
            Prepare([cue.Path], list => Do(m =>
            {
                if (list.Count == 0 || visit != _visit) return;
                bool isSong = cue.Kind is SoundKind.Chant or SoundKind.Entrance or SoundKind.Victory or SoundKind.Defeat;
                // Nobody starts to sing in the middle of another song or while everybody cheers
                if (cue.Kind == SoundKind.Chant && (m.IsPlaying(SoundChannel.Fans) || m.IsPlaying(SoundChannel.Event))) return;
                m.Play(isSong ? SoundChannel.Fans : SoundChannel.Event, list[0], cue.Level);
            }));
    }

    /// <summary>The file was played to its end or stopped. Comes from the thread of the sounds.</summary>
    public static event Action? PreviewEnded;

    /// <summary>To listen to a file in the editor. null = stop.</summary>
    public static void Preview(string? path)
    {
        if (path == null) Do(m => m.Stop(SoundChannel.Preview, 0.1));
        else Prepare([path], list =>
        {
            if (list.Count == 0) PreviewEnded?.Invoke();
            else Do(m => m.Play(SoundChannel.Preview, list[0]));
        });
    }
}

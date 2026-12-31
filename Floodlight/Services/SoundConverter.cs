using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Floodlight.Services;

/// <summary>
/// Turns m4a into wave files, because the player of Windows only knows mp3 and wave. Ogg is not possible: Windows can only read it in programs from its store.
/// Media Foundation does the work, it is a part of Windows. The results stay in the temporary folder.
/// </summary>
public static class SoundConverter
{
    private static readonly string[] Types = [".m4a"];
    private static readonly object Lock = new();
    private static readonly HashSet<string> Broken = [];

    private static string Folder => Path.Combine(Path.GetTempPath(), "Floodlight", "Sounds");

    public static bool IsNeeded(string path) => Types.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>A file that can be played: the same one or the wave file made of it. null = Windows cannot read it. Can take a moment.</summary>
    public static string? GetPlayable(string path)
    {
        if (!IsNeeded(path)) return path;
        if (!OperatingSystem.IsWindows()) return null;
        lock (Lock)
        {
            try
            {
                var info = new FileInfo(path);
                string key = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
                if (Broken.Contains(key)) return null;
                string target = Path.Combine(Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24] + ".wav");
                if (File.Exists(target)) return target;
                Directory.CreateDirectory(Folder);
                string unfinished = target + ".new";
                if (!WriteWave(info.FullName, unfinished))
                {
                    Broken.Add(key);
                    return null;
                }
                File.Move(unfinished, target, overwrite: true);
                return target;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
            {
                Console.WriteLine($"Sounds: {ex.Message}");
                return null;
            }
        }
    }

    // --- Media Foundation ---

    private const int Version = 0x00020070;
    private const uint AudioStream = 0xFFFFFFFD, AllStreams = 0xFFFFFFFE;
    private const int EndOfStream = 2;

    // Places in the tables of the interfaces, the first three belong to IUnknown
    private const int GetUInt32 = 7, SetUInt32 = 21, SetGuid = 24;
    private const int SetStreamSelection = 4, GetCurrentMediaType = 6, SetCurrentMediaType = 7, ReadSample = 9;
    private const int ConvertToContiguousBuffer = 41;
    private const int LockBuffer = 3, UnlockBuffer = 4;

    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

    [DllImport("mfplat.dll")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);

    private delegate int GetUInt32Call(IntPtr self, in Guid key, out int value);
    private delegate int SetUInt32Call(IntPtr self, in Guid key, int value);
    private delegate int SetGuidCall(IntPtr self, in Guid key, in Guid value);
    private delegate int SetStreamCall(IntPtr self, uint stream, int isSelected);
    private delegate int GetTypeCall(IntPtr self, uint stream, out IntPtr type);
    private delegate int SetTypeCall(IntPtr self, uint stream, IntPtr reserved, IntPtr type);
    private delegate int ReadCall(IntPtr self, uint stream, int control, out int actual, out int flags, out long time, out IntPtr sample);
    private delegate int GetPointerCall(IntPtr self, out IntPtr result);
    private delegate int LockCall(IntPtr self, out IntPtr data, out int size, out int length);
    private delegate int SimpleCall(IntPtr self);

    private static T Get<T>(IntPtr self, int place) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), place * IntPtr.Size));

    private static void Release(IntPtr self)
    {
        if (self != IntPtr.Zero) Marshal.Release(self);
    }

    private static bool WriteWave(string source, string target)
    {
        if (MFStartup(Version, 0) < 0) return false;
        IntPtr reader = IntPtr.Zero, wanted = IntPtr.Zero, real = IntPtr.Zero;
        try
        {
            if (MFCreateSourceReaderFromURL(source, IntPtr.Zero, out reader) < 0 || MFCreateMediaType(out wanted) < 0) return false;
            Get<SetGuidCall>(wanted, SetGuid)(wanted, MajorType, Audio);
            Get<SetGuidCall>(wanted, SetGuid)(wanted, SubType, Pcm);
            Get<SetUInt32Call>(wanted, SetUInt32)(wanted, Bits, 16);
            Get<SetStreamCall>(reader, SetStreamSelection)(reader, AllStreams, 0);
            if (Get<SetStreamCall>(reader, SetStreamSelection)(reader, AudioStream, 1) < 0) return false;
            if (Get<SetTypeCall>(reader, SetCurrentMediaType)(reader, AudioStream, IntPtr.Zero, wanted) < 0) return false;
            if (Get<GetTypeCall>(reader, GetCurrentMediaType)(reader, AudioStream, out real) < 0) return false;
            var get = Get<GetUInt32Call>(real, GetUInt32);
            if (get(real, Channels, out int channels) < 0 || get(real, Rate, out int rate) < 0 || get(real, Bits, out int bits) < 0) return false;

            using var writer = new BinaryWriter(File.Create(target));
            WriteHeader(writer, channels, rate, bits, 0);
            int length = CopySamples(reader, writer);
            if (length <= 0) return false;
            writer.Seek(0, SeekOrigin.Begin);
            WriteHeader(writer, channels, rate, bits, length);
            return true;
        }
        finally
        {
            Release(real);
            Release(wanted);
            Release(reader);
            MFShutdown();
        }
    }

    /// <summary>Number of bytes, -1 = the file is damaged.</summary>
    private static int CopySamples(IntPtr reader, BinaryWriter writer)
    {
        var read = Get<ReadCall>(reader, ReadSample);
        int total = 0;
        while (true)
        {
            if (read(reader, AudioStream, 0, out _, out int flags, out _, out IntPtr sample) < 0) return -1;
            // Without a sample there was only a message
            if (sample != IntPtr.Zero)
            {
                IntPtr buffer = IntPtr.Zero;
                try
                {
                    if (Get<GetPointerCall>(sample, ConvertToContiguousBuffer)(sample, out buffer) < 0) return -1;
                    if (Get<LockCall>(buffer, LockBuffer)(buffer, out IntPtr data, out _, out int length) < 0) return -1;
                    var bytes = new byte[length];
                    Marshal.Copy(data, bytes, 0, length);
                    Get<SimpleCall>(buffer, UnlockBuffer)(buffer);
                    writer.Write(bytes);
                    total += length;
                }
                finally
                {
                    Release(buffer);
                    Release(sample);
                }
            }
            if ((flags & EndOfStream) != 0) return total;
        }
    }

    private static void WriteHeader(BinaryWriter writer, int channels, int rate, int bits, int length)
    {
        int block = channels * bits / 8;
        writer.Write("RIFF"u8);
        writer.Write(36 + length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(rate);
        writer.Write(rate * block);
        writer.Write((short)block);
        writer.Write((short)bits);
        writer.Write("data"u8);
        writer.Write(length);
    }
}

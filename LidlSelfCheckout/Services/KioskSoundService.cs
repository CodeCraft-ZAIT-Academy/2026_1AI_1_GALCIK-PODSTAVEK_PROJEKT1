using System.IO;
using System.Media;

namespace LidlSelfCheckout.Services;

/// <summary>
/// Generates authentic retail self-checkout tones (laser scanner beep, error buzz, payment chime)
/// in memory using PCM WAV synthesis with zero external audio file dependencies.
/// </summary>
public sealed class KioskSoundService
{
    private readonly byte[] _scanBeepWav;
    private readonly byte[] _errorBuzzWav;
    private readonly byte[] _successChimeWav;
    private readonly byte[] _softClickWav;
    private readonly byte[] _fatalCrashWav;

    public bool IsMuted { get; set; }

    public KioskSoundService()
    {
        _scanBeepWav = BuildToneWav(new[] { (2480.0, 82, 0.34) });
        _errorBuzzWav = BuildToneWav(new[] { (310.0, 110, 0.36), (0.0, 45, 0.0), (260.0, 140, 0.36) });
        _successChimeWav = BuildToneWav(new[] { (880.0, 80, 0.28), (1174.66, 120, 0.30) });
        _softClickWav = BuildToneWav(new[] { (1320.0, 22, 0.14) });
        _fatalCrashWav = BuildToneWav(new[] { (240.0, 160, 0.42), (0.0, 35, 0.0), (180.0, 180, 0.42), (0.0, 35, 0.0), (115.0, 340, 0.45) });
    }

    public void PlayScanBeep() => PlayWavAsync(_scanBeepWav);
    public void PlayErrorTone() => PlayWavAsync(_errorBuzzWav);
    public void PlaySuccessChime() => PlayWavAsync(_successChimeWav);
    public void PlayTap() => PlayWavAsync(_softClickWav);
    public void PlayFatalCrashTone() => PlayWavAsync(_fatalCrashWav);

    private void PlayWavAsync(byte[] wavBytes)
    {
        if (IsMuted) return;

        Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wavBytes);
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch
            {
                // Silently ignore audio playback errors if no sound device is present
            }
        });
    }

    private static byte[] BuildToneWav((double FreqHz, int DurationMs, double Volume)[] segments)
    {
        const int sampleRate = 22050;
        const short bitsPerSample = 16;
        const short channels = 1;

        var pcm = new List<short>();
        foreach (var (freq, durationMs, vol) in segments)
        {
            int count = (int)(sampleRate * (durationMs / 1000.0));
            int fadeSamples = Math.Min(count / 6, 140);

            for (int i = 0; i < count; i++)
            {
                if (freq <= 0 || vol <= 0)
                {
                    pcm.Add(0);
                    continue;
                }

                double env = 1.0;
                if (i < fadeSamples) env = i / (double)fadeSamples;
                else if (i > count - fadeSamples) env = (count - i) / (double)fadeSamples;

                double t = i / (double)sampleRate;
                double sample = Math.Sin(2.0 * Math.PI * freq * t) * 0.85
                              + Math.Sin(2.0 * Math.PI * freq * 2.0 * t) * 0.15;

                short val = (short)Math.Clamp(sample * env * vol * short.MaxValue, short.MinValue, short.MaxValue);
                pcm.Add(val);
            }
        }

        int dataSize = pcm.Count * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * (bitsPerSample / 8));
        bw.Write((short)(channels * (bitsPerSample / 8)));
        bw.Write(bitsPerSample);
        bw.Write("data"u8);
        bw.Write(dataSize);

        foreach (short s in pcm) bw.Write(s);
        return ms.ToArray();
    }
}

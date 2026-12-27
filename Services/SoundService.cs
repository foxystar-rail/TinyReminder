using System.IO;
using System.Media;
using System.Runtime.InteropServices;

namespace TinyReminder.Services;

public static class SoundService
{
    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint uType);

    private static readonly string[] Candidates =
    {
        @"C:\Windows\Media\Windows Notify.wav",
        @"C:\Windows\Media\Windows Ding.wav",
        @"C:\Windows\Media\notify.wav",
        @"C:\Windows\Media\ding.wav"
    };

    public static void Play()
    {
        try
        {
            var path = Candidates.FirstOrDefault(File.Exists);
            if (path != null)
            {
                using var player = new SoundPlayer(path);
                player.Play();
                return;
            }

            SystemSounds.Asterisk.Play();
            MessageBeep(0x00000040);
        }
        catch
        {
            try { MessageBeep(0x00000040); } catch { }
        }
    }
}

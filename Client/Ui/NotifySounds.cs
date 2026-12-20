using System.IO;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace AionDPS.Ui;

/// <summary>The short notification sounds (assets/sounds/*.wav) of the timetable reminders: the list for the settings and playing one at a volume on the chosen audio output.</summary>
public static class NotifySounds
{
    /// <summary>The ids of the sounds, in the order the settings offer them.</summary>
    public static readonly string[] All = { "chime", "bell", "ping", "blip", "drop", "horn", "warhorn", "fanfare", "blades", "roar", "bounce" };

    private static readonly List<MediaPlayer> Playing = new();

    static NotifySounds() => AudioOutput.Resetting += StopAll;

    private static void StopAll()
    {
        MediaPlayer[] all;
        lock (Playing)
        {
            all = Playing.ToArray();
            Playing.Clear();
        }

        foreach (var player in all)
        {
            try
            {
                player.Pause();
                player.Dispose();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // already gone
            }
        }
    }

    /// <summary>Plays a sound (volume 0 to 100); an unknown id plays nothing.</summary>
    public static void Play(string id, int volume)
    {
        if (All.Contains(id))
        {
            PlayFile(id, volume);
        }
    }

    /// <summary>The Hidden Cube arrival chime (three rising notes, unlike any radar beep): not one of the sounds to choose from, it always goes with the cube sound.
    /// The idea is Stacy's (her fork, 17 October 2026).</summary>
    public static void PlayCubeArrival(int volume) => PlayFile("cube-arrival", volume);

    /// <summary>The Hidden Cube "out of sight" sound (three falling notes, made by Tools/make_cube_left_sound.py): a cube went out of range, the player moves away from it.</summary>
    public static void PlayCubeLeft(int volume) => PlayFile("cube-left", volume);

    /// <summary>An enemy came into view in the Abyss (two short falling notes, made by Tools/make_pvp_sounds.py).</summary>
    public static void PlayPvpNear(int volume) => PlayFile("pvp-near", volume);

    /// <summary>An enemy marked the player as target in the Abyss (three quick low-high beeps, made by Tools/make_pvp_sounds.py).</summary>
    public static void PlayPvpTargeted(int volume) => PlayFile("pvp-targeted", volume);

    private static void PlayFile(string id, int volume)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "assets", "sounds", id + ".wav");
        if (!File.Exists(path) || volume <= 0)
        {
            return;
        }

        string device = AudioOutput.DeviceId;
        _ = Task.Run(async () =>
        {
            try
            {
                var player = new MediaPlayer { Volume = Math.Clamp(volume, 0, 100) / 100.0 };
                void Done()
                {
                    lock (Playing)
                    {
                        Playing.Remove(player);
                    }

                    player.Dispose();
                }

                player.MediaEnded += (_, _) => Done();
                player.MediaFailed += (_, _) => Done();
                lock (Playing)
                {
                    Playing.Add(player); // kept until it ends, else it would be collected mid-sound
                }

                await AudioOutput.ApplyAsync(player, device);
                player.Source = MediaSource.CreateFromUri(new Uri(path));
                player.Play();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // no audio device: the meter goes on without the sound
            }
        });
    }
}

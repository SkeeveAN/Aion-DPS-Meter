using Windows.Devices.Enumeration;
using Windows.Media.Devices;
using Windows.Media.Playback;

namespace AionDPS.Ui;

/// <summary>One audio output the system offers, as the settings list it.</summary>
public sealed record AudioDevice(string Id, string Name);

/// <summary>The audio output all sounds of the meter (voice and notification sounds) play on: the chosen device, else the Windows default.</summary>
public static class AudioOutput
{
    /// <summary>The chosen device (<c>DeviceInformation.Id</c>); empty = the Windows default device. Set when the settings are loaded or saved.</summary>
    public static string DeviceId { get; set; } = "";

    /// <summary>Raised by <see cref="Reset"/>: whoever holds a player stops and drops it (the next sound builds a new one on the device as it is now).</summary>
    public static event Action? Resetting;

    /// <summary>The "audio restart": stops everything that plays or waits to play and drops all players, so the next sound opens its output again
    /// (the Windows default as it is now, or the chosen device if it is connected). Nothing of the meter has to be restarted for it.</summary>
    public static void Reset()
    {
        Resetting?.Invoke();
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>The audio outputs the system has; empty when they cannot be listed. Asked without blocking: the window thread goes on while Windows answers.</summary>
    public static async Task<IReadOnlyList<AudioDevice>> DevicesAsync()
    {
        try
        {
            var found = await Task.Run(async () => await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector()));
            return found.Select(d => new AudioDevice(d.Id, d.Name)).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Array.Empty<AudioDevice>();
        }
    }

    /// <summary>Points a player at a device (empty or gone = it stays on the Windows default).</summary>
    public static async Task ApplyAsync(MediaPlayer player, string deviceId)
    {
        if (deviceId.Length == 0)
        {
            return;
        }

        try
        {
            player.AudioDevice = await DeviceInformation.CreateFromIdAsync(deviceId);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // the device is not connected (any more): the Windows default plays it
        }
    }
}

using System.IO;
using System.Text.Json;

namespace AionDPS.Upload;

/// <summary>
/// The boss fights on their way to the server. Each one is written to the disk before it is sent and deleted once the server has it (or has refused it), so a server that cannot be reached,
/// an update or a closed program loses none: what is left goes with a later try. Before, a fight was given up after four tries within six minutes (2026-12-27: a whole afternoon's fights lost).
/// </summary>
internal sealed class FightOutbox(string folder)
{
    /// <summary>A fight nobody took for this long is given up.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(14);

    private const int MaxFights = 300;

    private readonly SemaphoreSlim _busy = new(1, 1);

    public bool IsEmpty => Files().Count == 0;

    /// <summary>The waiting fights, oldest first (the name starts with the time of the fight).</summary>
    private List<string> Files() =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList() : new List<string>();

    /// <summary>Takes a fight in; the same fight a second time takes the place of the first. False when the disk refuses.</summary>
    public bool Keep(EncounterUploadRequest fight)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"{fight.StartedAt.ToUniversalTime():yyyyMMdd-HHmmssfff}-{fight.BossNpcId ?? 0}.json");
            File.WriteAllBytes(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(fight, UploadClient.JsonOptions));
            File.Move(path + ".tmp", path, overwrite: true);
            List<string> all = Files();
            foreach (string old in all.Take(Math.Max(0, all.Count - MaxFights)))
            {
                File.Delete(old);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Sends what waits, oldest first, and stops at the first fight that does not get through (<paramref name="mayPass"/> tells such an error from a refusal). Only one run at a time:
    /// a call beside a running one returns at once, the running one takes the new fights along.</summary>
    public async Task SendAsync(Func<EncounterUploadRequest, Task<UploadResult>> send, Func<string?, bool> mayPass, Action<EncounterUploadRequest, UploadResult> done)
    {
        if (!_busy.Wait(0))
        {
            return;
        }

        try
        {
            while (Files().FirstOrDefault() is { } file)
            {
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (DateTime.UtcNow - written > KeepFor || Read(file) is not { } fight)
                {
                    File.Delete(file);
                    continue;
                }

                // The version that sends it, not the one that recorded it: after an update the server would turn the fight away and tell this client that it is too old.
                UploadResult result = await send(fight with { ClientVersion = Update.AppVersion.Text });
                done(fight, result);
                if (!result.Success && mayPass(result.Error))
                {
                    return;
                }

                // Kept again with more in it while it was being sent: that one goes too.
                if (File.GetLastWriteTimeUtc(file) == written)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.AutoUploadLog.Write($"waiting fights: {ex.Message}"); // tried again with the next round
        }
        finally
        {
            _busy.Release();
        }
    }

    private static EncounterUploadRequest? Read(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<EncounterUploadRequest>(File.ReadAllBytes(file), UploadClient.JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

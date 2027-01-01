using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;

namespace AionDPS.Ui;

/// <summary>One boss fight of the last instance with the players' rows as they were counted (kept after the meter is cleared for the next instance).</summary>
public sealed class BossSnapshot
{
    public int TargetId { get; init; }

    public string Name { get; init; } = "";

    public DateTime Start { get; init; }

    public DateTime End { get; init; }

    public double Seconds { get; init; }

    public bool Killed { get; init; }

    public bool Wiped { get; init; }

    /// <summary>The last attempt is still being fought.</summary>
    public bool Running { get; init; }

    public long Total { get; init; }

    public IReadOnlyList<PlayerRow> Rows { get; init; } = Array.Empty<PlayerRow>();

    /// <summary>The own character and the group among the rows, by object id: who is who is forgotten with the next map, the widget's choice "you / your group / all" still has to work.</summary>
    public IReadOnlyCollection<int> Own { get; init; } = Array.Empty<int>();

    public IReadOnlyCollection<int> Group { get; init; } = Array.Empty<int>();

    /// <summary>The rows of the choice "Self", "Group" or everybody.</summary>
    public IReadOnlyList<PlayerRow> RowsOf(string scope) => scope switch
    {
        "Self" => Rows.Where(r => Own.Contains(r.ObjectId)).ToList(),
        "Group" => Rows.Where(r => Own.Contains(r.ObjectId) || Group.Contains(r.ObjectId)).ToList(),
        _ => Rows,
    };

    /// <summary>The number of the fight on aiondps.com, once the upload answered with it.</summary>
    public long? EncounterId { get; set; }

    public string Link => EncounterId is long id ? "https://aiondps.com/encounters/" + id : "";
}

/// <summary>
/// The bosses of the last instance, newest on top. Filled while the meter counts and kept when it is cleared (leaving the instance, the Clear button), until
/// the next instance has a boss fight of its own: the right list of the live meter page shows them.
/// </summary>
public sealed class LastInstanceStore
{
    private string _signature = "";
    private readonly Dictionary<(int Target, DateTime Start), long> _ids = new();

    public string Title { get; private set; } = "";

    public IReadOnlyList<BossSnapshot> Bosses { get; private set; } = Array.Empty<BossSnapshot>();

    /// <summary>Something that is shown changed (a new boss, new numbers, a link).</summary>
    public event Action? Changed;

    public void Replace(string title, List<BossSnapshot> bosses)
    {
        foreach (BossSnapshot boss in bosses)
        {
            if (_ids.TryGetValue((boss.TargetId, boss.Start), out long id))
            {
                boss.EncounterId = id;
            }
        }

        string keys = string.Join(";", bosses.Select(b => b.TargetId + "@" + b.Start.Ticks));
        string signature = keys + "|" + string.Join(";", bosses.Select(b => b.Total + "/" + b.Killed + "/" + b.Running + "/" + b.EncounterId + "/" + b.Rows.Count));
        if (signature == _signature)
        {
            return;
        }

        // the title is the place of the first sight of these bosses: it stays while the same bosses are updated (the zone may already have changed when the meter is cleared)
        if (Title.Length == 0 || !_signature.StartsWith(keys + "|", StringComparison.Ordinal))
        {
            Title = title;
        }

        _signature = signature;
        Bosses = bosses;
        _unsaved = true;
        Changed?.Invoke();
    }

    /// <summary>The upload of a boss fight answered with its number: the fight that started nearest to <paramref name="startedAt"/> (within five minutes) gets the link.</summary>
    public void SetEncounterId(DateTime startedAt, long id)
    {
        // the upload names its start in UTC, the card holds the time of the first hit as the meter read it (local time): both in UTC, or the link never found its boss
        DateTime wanted = startedAt.ToUniversalTime();
        BossSnapshot? match = Bosses.OrderBy(b => Math.Abs((b.Start.ToUniversalTime() - wanted).TotalSeconds)).FirstOrDefault();
        if (match is null || Math.Abs((match.Start.ToUniversalTime() - wanted).TotalSeconds) > 300)
        {
            return;
        }

        _ids[(match.TargetId, match.Start)] = id;
        match.EncounterId = id;
        _signature += "+" + id;
        _unsaved = true;
        Changed?.Invoke();
    }

    private sealed record RowDto(int Id, string Name, string Class, long Damage, double? Dps, int? Power, int Level, string Faction);

    private sealed record BossDto(int Target, string Name, DateTime Start, DateTime End, double Seconds, bool Killed, bool Wiped, long Total, long? Encounter, List<RowDto> Rows, List<int> Own, List<int> Group);

    private sealed record FileDto(string Title, List<BossDto> Bosses);

    private bool _unsaved;

    private DateTime _savedAt;

    /// <summary>Writes the bosses to <paramref name="path"/>, so that they are still there after an update or a new start; nothing when nothing changed, and at most every ten seconds unless <paramref name="now"/>.</summary>
    public void Save(string path, bool now)
    {
        if (!_unsaved || (!now && (DateTime.UtcNow - _savedAt).TotalSeconds < 10))
        {
            return;
        }

        _savedAt = DateTime.UtcNow;
        var file = new FileDto(Title, Bosses.Take(30).Select(b => new BossDto(b.TargetId, b.Name, b.Start, b.End, b.Seconds, b.Killed, b.Wiped, b.Total, b.EncounterId,
            b.Rows.Select(r => new RowDto(r.ObjectId, r.Name, r.ClassName, r.Damage, r.Dps, r.CombatPower, r.Level, r.Faction)).ToList(), b.Own.ToList(), b.Group.ToList())).ToList());
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(file));
            File.Move(path + ".tmp", path, overwrite: true);
            _unsaved = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a virus scanner holds the file for a moment: the next second tries it again
        }
    }

    /// <summary>Takes the bosses of the last run of the program; a missing or broken file leaves the list empty.</summary>
    public void Load(string path, bool showCombatPower)
    {
        FileDto? file;
        try
        {
            file = File.Exists(path) ? JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            CrashLog.Write("the last instance could not be read", ex);
            return;
        }

        if (file?.Bosses is not { Count: > 0 } stored || stored.Any(b => b?.Rows is null || b.Own is null || b.Group is null))
        {
            return;
        }

        foreach (BossDto boss in stored.Where(b => b.Encounter is not null))
        {
            _ids[(boss.Target, boss.Start)] = boss.Encounter!.Value;
        }

        Replace(file.Title ?? "", stored.Select(b => new BossSnapshot
        {
            TargetId = b.Target, Name = b.Name ?? "", Start = b.Start, End = b.End, Seconds = b.Seconds, Killed = b.Killed, Wiped = b.Wiped, Total = b.Total, Own = b.Own, Group = b.Group,
            Rows = Ranked(b.Rows.Select(r => new PlayerRow(r.Id)
            {
                Name = r.Name ?? "", ClassName = r.Class ?? "?", Damage = r.Damage, Dps = r.Dps, CombatPower = r.Power, Level = r.Level, Faction = r.Faction ?? "", ShowCombatPower = showCombatPower,
            }).ToList()),
        }).ToList());
        _unsaved = false;
    }

    /// <summary>Gives the rows (the most damage first) their rank, their share of the damage and the length of their bar.</summary>
    public static List<PlayerRow> Ranked(List<PlayerRow> rows)
    {
        long total = rows.Sum(r => r.Damage), max = rows.Count > 0 ? rows.Max(r => r.Damage) : 0;
        int rank = 0;
        foreach (PlayerRow row in rows)
        {
            row.Rank = ++rank;
            row.SharePercent = total > 0 ? 100.0 * row.Damage / total : 0;
            row.FillPercent = max > 0 ? 100.0 * row.Damage / max : 0;
        }

        return rows;
    }
}

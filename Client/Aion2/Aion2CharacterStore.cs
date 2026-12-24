using System.IO;
using System.Text.Json;

namespace AionDPS.Aion2;

/// <summary>The local player's character data as kept on disk: what the last login/zone change sent.</summary>
public sealed class Aion2SavedCharacter
{
    public string Name { get; set; } = "";
    public int ClassCode { get; set; }
    public int Level { get; set; }
    public int ServerId { get; set; }
    public DateTime SavedAt { get; set; }
    public List<SavedItem> Equipment { get; set; } = new();
    public List<SavedSkill> Skills { get; set; } = new();
    public int ActivePreset { get; set; } = 1;
    public List<SavedPreset> Presets { get; set; } = new();
    public List<SavedBoard> Daevanion { get; set; } = new();
    public List<SavedSpecies> Species { get; set; } = new();
    public List<SavedTitle> Titles { get; set; } = new();
    public List<SavedPet> Pets { get; set; } = new();
    // Souls given for pets not owned yet (pet id -> count).
    public Dictionary<int, int> PetsStarted { get; set; } = new();
    // The Pantheon (setups per preset and the registered decorations); null = never seen.
    public SavedPantheon? Pantheon { get; set; }
    // The action bars (page 1..3 = skill preset 1..3, filled slots only); null = never seen.
    public List<SavedActionPage>? ActionBars { get; set; }
    // The ability macros (page 1..3 = skill preset 1..3, steps in order); null = never seen.
    public List<SavedMacroPage>? Macros { get; set; }
    // Base attributes / Lord values (id 1..17), wing + skin and the summoned pet; null = never seen.
    public Dictionary<int, int>? Attributes { get; set; }
    // Every value of the stat frame (the stat window: attack, damage boni, rates); null = never seen.
    public Dictionary<int, int>? Stats { get; set; }
    // How many titles, wings and teleporters the character owns (keys titles, wings, teleporters); null = never seen.
    public Dictionary<string, int>? Owned { get; set; }
    public int? WingId { get; set; }
    public int? WingSkinId { get; set; }
    public int? ActivePet { get; set; }

    public sealed record SavedPet(int Id, int Level, int Progress);

    public sealed record SavedItem(int Slot, int ItemId, int Enchant, IReadOnlyList<Aion2Stone>? Stones = null, IReadOnlyList<Aion2RolledStat>? Stats = null, int GodstoneId = 0, IReadOnlyList<Aion2SkillBonus>? SkillBonuses = null, Aion2ArcanaDetails? Arcana = null, int ItemLevel = 0);

    public sealed record SavedSkill(int Id, int Level, int BaseLevel, bool Stigma = false, bool Equipped = false, int[]? Stones = null);

    /// <summary>A skill preset of the character as last seen (the active one is also what <see cref="Skills"/> holds).</summary>
    public sealed record SavedPreset(int Index, DateTime SeenAt, List<SavedSkill> Skills);

    public sealed record SavedBoard(int Board, List<int> Nodes);

    public sealed record SavedSpecies(int Id, int Level, long Progress, List<SavedEffect> Effects);

    public sealed record SavedEffect(int Page, int Slot, int Stat, long Value, int Kind = 0);

    public sealed record SavedTitle(int Slot, int TitleId);

    public sealed record SavedPantheonSlot(int Slot, int Id);

    public sealed record SavedPantheonPreset(int Preset, List<SavedPantheonSlot> Slots);

    public sealed record SavedPantheon(List<SavedPantheonPreset> Presets, List<int> Owned);

    public sealed record SavedActionSlot(int Slot, int Skill, List<int> Fallbacks);

    public sealed record SavedActionPage(int Page, List<SavedActionSlot> Slots);

    public sealed record SavedMacroStep(int Slot, int DelayMs);

    public sealed record SavedMacroPage(int Page, List<SavedMacroStep> Steps);
}

/// <summary>
/// Keeps the local player's character data in %AppData%\Aion DPS Meter\aion2-character.json, so the
/// Character view and the profile upload have data even when the meter is started in the middle of
/// a session - the game only sends it at login and on a zone change. A new login or zone change
/// replaces the file. A missing or unreadable file simply means "nothing saved".
/// </summary>
public static class Aion2CharacterStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath => Path.Combine(
        Environment.GetEnvironmentVariable("AIONDPS_DATA_DIR") is { Length: > 0 } testDir // tests only: a throw-away data folder
            ? testDir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aion DPS Meter"),
        "aion2-character.json");

    /// <summary>The character windows of other players, next to the own character file.</summary>
    public static string InspectedPathFor(string characterPath) => Path.Combine(Path.GetDirectoryName(characterPath)!, "aion2-inspected.json");

    /// <summary>Character windows opened in the last 30 days (at most 300), so a restart or an update does not
    /// lose what was read before it was uploaded.</summary>
    public static List<Aion2InspectedPlayer> LoadInspected(string path)
    {
        try
        {
            var list = File.Exists(path) ? JsonSerializer.Deserialize<List<Aion2InspectedPlayer>>(File.ReadAllText(path)) : null;
            return (list ?? new()).Where(p => p.ReceivedAt > DateTime.Now.AddDays(-30)).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public static void SaveInspected(string path, IReadOnlyList<Aion2InspectedPlayer> players)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(players.OrderByDescending(p => p.ReceivedAt).Take(300).ToList(), Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A convenience only.
        }
    }

    public static Aion2SavedCharacter? Load(string path)
    {
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<Aion2SavedCharacter>(File.ReadAllText(path)) is { } saved ? OwnClassOnly(saved) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The file of one character, null when there is none.</summary>
    public static Aion2SavedCharacter? Load(string characterPath, string name, int serverId) => Load(FileFor(characterPath, new Aion2SavedCharacter { Name = name, ServerId = serverId }));

    /// <summary>Up to 2.14.1 a login left the presets and boards of the character played before in the file of the next one. The numbers of the presets are the other one's then, too.</summary>
    private static Aion2SavedCharacter OwnClassOnly(Aion2SavedCharacter saved)
    {
        if (Protocol.Aion2SkillNames.ClassFromCode(saved.ClassCode) is { } own)
        {
            if (saved.Presets.Any(p => p.Skills.All(k => Protocol.Aion2SkillNames.ClassOf(k.Id) != own)))
            {
                saved.Presets.Clear();
                saved.ActivePreset = 1;
            }

            saved.Daevanion.RemoveAll(b => b.Board / 10 != Protocol.Aion2SkillNames.ClassIdOfCode(saved.ClassCode));
        }

        return saved;
    }

    /// <summary>The folder with one file per character the tool has seen (name and server), so the Character view can show every one of them offline.
    /// The main file next to it stays the last character played (what the rest of the tool reads).</summary>
    public static string FolderFor(string characterPath) => Path.Combine(Path.GetDirectoryName(characterPath)!, "characters");

    private static string FileFor(string characterPath, Aion2SavedCharacter c)
    {
        string name = string.Concat(c.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'));
        return Path.Combine(FolderFor(characterPath), $"{c.ServerId}_{name}.json");
    }

    /// <summary>Every character kept in the folder, the most recently saved first.</summary>
    public static List<Aion2SavedCharacter> LoadAll(string characterPath)
    {
        var all = new List<Aion2SavedCharacter>();
        try
        {
            if (Directory.Exists(FolderFor(characterPath)))
            {
                foreach (string file in Directory.GetFiles(FolderFor(characterPath), "*.json"))
                {
                    if (Load(file) is { Name.Length: > 0 } c)
                    {
                        all.Add(c);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return all.OrderByDescending(c => c.SavedAt).ToList();
    }

    private static IReadOnlyList<Aion2SavedCharacter> _saved = Array.Empty<Aion2SavedCharacter>();
    private static string _savedStamp = "";

    /// <summary>Every character kept on this computer, for the pages that show them (UI thread). The files are read again only when one of them changed.</summary>
    public static IReadOnlyList<Aion2SavedCharacter> Saved()
    {
        try
        {
            string folder = FolderFor(DefaultPath);
            string stamp = Directory.Exists(folder) ? string.Join("|", Directory.GetFiles(folder, "*.json").Select(f => f + File.GetLastWriteTimeUtc(f).Ticks)) : "";
            if (stamp != _savedStamp)
            {
                _saved = LoadAll(DefaultPath);
                _savedStamp = stamp;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // what was read last stays
        }

        return _saved;
    }

    /// <summary>Writes the character into its own file when that is missing (the file of the last character played from before the folder existed).</summary>
    public static void EnsureCopy(string characterPath, Aion2SavedCharacter character)
    {
        if (character.Name.Length > 0 && !File.Exists(FileFor(characterPath, character)))
        {
            WriteFile(FileFor(characterPath, character), character);
        }
    }

    public static void Save(string path, Aion2SavedCharacter character)
    {
        WriteFile(path, character);
        if (character.Name.Length > 0)
        {
            WriteFile(FileFor(path, character), character);
        }
    }

    private static void WriteFile(string path, Aion2SavedCharacter character)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Write-then-replace: a crash mid-write must not leave a half file behind.
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(character, Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Saving is a convenience; the meter itself keeps working without it.
        }
    }
}

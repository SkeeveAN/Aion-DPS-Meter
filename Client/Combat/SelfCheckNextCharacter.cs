using System.IO;
using AionDPS.Aion2;

namespace AionDPS.Combat;

/// <summary>The characters of one player log in one after the other: what the login of the next one does not send must not stay from the one before.
/// Order and pauses are those of the logins of 2026-12-24 (titles, login state, boards and gear first, the skill list with the record about five seconds later, the stat table after it).</summary>
internal static class SelfCheckNextCharacter
{
    private const int Keen = 11020000, Rage = 11390000, Tenacious = 11380000, Lunge = 11400000, Brawl = 19010000;

    private sealed record Who(string Name, int ClassCode, int Preset, int[] Skills, int[] Stigmas, int Board, int Titles, Dictionary<int, int> Stats, int Wing = 0, int Level = 45, int ItemLevel = 3653);

    private static readonly Who Aahz = new("Aahz", 6, 2, new[] { Keen, Rage, Lunge }, new[] { Rage, Lunge }, 11, 3, new() { [1] = 120, [3] = 24, [102] = 550 }, 5);
    private static readonly Who DonBruce = new("DonBruce", 46, 1, new[] { Brawl }, Array.Empty<int>(), 0, 1, new() { [1] = 66 });
    private static readonly Who Twin = new("Twin", 6, 2, new[] { Keen }, Array.Empty<int>(), 0, 1, new() { [1] = 50 });

    private sealed class Game
    {
        private DateTime _clock = new(2026, 12, 24, 9, 45, 0, DateTimeKind.Utc);
        private readonly Dictionary<string, Aion2SavedCharacter> _files = new();

        public Game() => Directory = new Aion2EntityDirectory { Clock = () => _clock, SavedOf = (name, _) => _files.GetValueOrDefault(name) };

        public Aion2EntityDirectory Directory { get; }

        public int BestItemLevel { get; set; } = 3654;

        /// <summary>Returns whether nothing could be saved between the first lists and the record.</summary>
        public bool Login(Who who, int loading = 6)
        {
            _clock += TimeSpan.FromMinutes(2);
            Directory.SetLocalTitles(Enumerable.Range(1, who.Titles).Select(slot => new Aion2TitleSlot(slot, 1_000_000 + who.ClassCode)).ToList());
            _clock += TimeSpan.FromMilliseconds(10);
            Directory.BeginLogin(who.Preset);
            Directory.SetActionBars(new Dictionary<int, IReadOnlyList<Aion2ActionSlot>> { [who.Preset] = who.Skills.Select((id, slot) => new Aion2ActionSlot(slot, id, Array.Empty<int>())).ToList() });
            Directory.SetPantheonPreset(who.Preset, new[] { new Aion2PantheonSlot(1, who.ClassCode) });
            Directory.SetLocalEquipment(new[] { new Aion2EquippedItem(1, 110150026) });
            if (who.Board > 0)
            {
                Directory.SetLocalDaevanion(new[] { new Aion2DaevanionBoard(who.Board, new[] { who.Board * 10_000 + 113 }) });
            }

            bool closed = Directory.ToSaved() is null;
            _clock += TimeSpan.FromSeconds(loading);
            closed &= Directory.ToSaved() is null;
            Directory.SetLocalSkills(who.Skills.Select(id => new Aion2SkillEntry(id, 10, 10)).ToList());
            Directory.SetLocalStigmas(who.Stigmas.ToHashSet(), who.Stigmas.ToHashSet());
            Directory.SetLocalCharacter(new Aion2CharacterInfo(331, who.Name, who.ClassCode, who.Level, Array.Empty<Aion2EquippedItem>(), _clock, ItemLevel: who.ItemLevel, BestItemLevel: BestItemLevel));
            if (who.Wing > 0)
            {
                Directory.SetLocalWing(new Aion2Wing(who.Wing, 0));
            }

            _clock += TimeSpan.FromMilliseconds(400);
            Directory.SetLocalAttributes(who.Stats.Where(k => k.Key <= 17).ToDictionary(k => k.Key, k => k.Value));
            Directory.SetLocalStats(who.Stats);
            Save();
            return closed;
        }

        public void Save()
        {
            if (Directory.ToSaved() is { } file)
            {
                _files[Directory.LocalCharacter!.Name] = file;
            }
        }

        public Aion2SavedCharacter File(string name) => _files[name];
    }

    public static bool Run()
    {
        Console.WriteLine("[selftest] Aion 2 next character (nothing of the one before stays):");
        var game = new Game();
        Aion2EntityDirectory now = game.Directory;
        game.Login(Aahz);
        now.SwitchPreset(1);
        now.SetLocalSkills(new[] { new Aion2SkillEntry(Keen, 17, 10), new Aion2SkillEntry(Tenacious, 5, 5), new Aion2SkillEntry(Lunge, 20, 20) });
        now.SwitchPreset(2);
        game.Save();
        string Presets() => string.Join(" ", now.LocalPresets.Select(p => $"{p.Index}{(p.Active ? "*" : "")}:{string.Join(",", p.Skills.Select(k => k.SkillId / 10000).OrderBy(k => k))}"));
        const string both = "1:1102,1138,1140 2*:1102,1139,1140";
        bool two = Presets() == both;

        // A zone change brings the login frames again. Not every one of them (here the boards): what is missing stays, it is the same character. The stat table always comes whole.
        game.Login(Aahz with { Board = 0, Stats = new() { [1] = 120 } });
        bool zone = Presets() == both && now.LocalDaevanion.Count == 1 && now.LocalTitles.Count == 3 && now.LocalWing is not null;
        bool table = now.LocalAttributes![1] == 120 && now.LocalAttributes[3] == 0 && now.LocalStats!.Count == 1;
        game.Login(Aahz);

        // The next character is another class without boards, with one title and no wing.
        bool closed = game.Login(DonBruce, loading: 40);
        bool presets = now.ActivePreset == 1 && Presets() == "1*:1901";
        bool lists = now.LocalDaevanion.Count == 0 && now.LocalTitles.Count == 1 && now.LocalWing is null && now.LocalPantheon!.Presets.Keys.SequenceEqual(new[] { 1 })
            && now.LocalAttributes![1] == 66 && now.LocalAttributes[3] == 0 && now.LocalStats!.Count == 1;

        // Back to the first one: the preset he did not wear at the login comes from his own file.
        game.Login(Aahz);
        bool back = Presets() == both && now.LocalDaevanion.Count == 1;
        game.Login(Twin);
        bool twin = Presets() == "2*:1102" && now.LocalSkills.Count == 1;

        // The tool starts with the file of the character played last, another one logs in.
        var started = new Game();
        started.Directory.RestoreFrom(Saved(game, Aahz));
        started.Login(DonBruce);
        bool restart = started.Directory.LocalPresets.Count == 1 && started.Directory.LocalSkills.Count == 1 && started.Directory.LocalDaevanion.Count == 0 && started.Directory.LocalStats!.Count == 1;

        // An event lets the first one play as level 1 with other skills under his own name (2026-12-30): his file, his lists and his other preset stay, and afterwards he is back.
        var party = new Game();
        party.Login(Aahz);
        party.Directory.SwitchPreset(1);
        party.Directory.SetLocalSkills(new[] { new Aion2SkillEntry(Keen, 17, 10), new Aion2SkillEntry(Tenacious, 5, 5), new Aion2SkillEntry(Lunge, 20, 20) });
        party.Directory.SwitchPreset(2);
        party.Save();
        Who small = Aahz with { Preset = 1, Skills = new[] { Brawl }, Stigmas = Array.Empty<int>(), Board = 0, Titles = 1, Stats = new() { [1] = 1 }, Wing = 0, Level = 1, ItemLevel = 1 };
        now = party.Directory;
        bool Own() => Presets() == both && now.LocalCharacter!.Level == 45 && now.LocalStats!.Count == 3 && now.LocalDaevanion.Count == 1 && now.LocalTitles.Count == 3 && now.LocalWing is not null;
        party.Login(small);
        bool standIn = Own() && now.ToSaved() is null && now.LocalCharacter!.Restored && now.IsLocalPlayer(331) && party.File("Aahz").Level == 45;
        party.Login(small); // the record comes a second time when the round begins
        standIn &= Own() && now.ToSaved() is null;
        party.Login(Aahz);
        standIn &= Own() && now.ToSaved() is { Level: 45 };
        party.BestItemLevel = 1; // deleted and made again under the same name: no better item level, so it is he himself
        party.Login(small);
        bool again = now.LocalCharacter!.Level == 1 && now.ToSaved() is { Level: 1 };
        now = game.Directory;

        Console.WriteLine($"  -> two presets of the first character are known: {two}");
        Console.WriteLine($"  -> a zone change keeps what its frames leave out: {zone}");
        Console.WriteLine($"  -> the stat table replaces the one before, a value that is gone is gone: {table}");
        Console.WriteLine($"  -> nothing is saved between the first frames of a login and the record, however long the loading takes: {closed}");
        Console.WriteLine($"  -> the next character has his own preset only: {presets}");
        Console.WriteLine($"  -> and no board, title, wing, Pantheon setup or stat of the one before: {lists}");
        Console.WriteLine($"  -> back on the first one his other preset is there again: {back}");
        Console.WriteLine($"  -> a second character of the same class has only the skills his own list names: {twin}");
        Console.WriteLine($"  -> the file loaded at the start gives nothing to another character: {restart}");
        Console.WriteLine($"  -> an event's level 1 stand-in changes nothing of the character: {standIn}, one made again under the same name is taken over: {again}");
        return standIn & again & two & zone & table & closed & presets & lists & back & twin & restart & OldFile() & LoginName();
    }

    private static Aion2SavedCharacter Saved(Game game, Who who)
    {
        game.Login(who);
        return game.Directory.ToSaved()!;
    }

    /// <summary>The login a legion member shares carries the name of the character that logged in, not of the one before.</summary>
    private static bool LoginName()
    {
        var list = new DateTime(2026, 12, 30, 22, 26, 3);
        Aion2.Capture.LoginCapture.Enabled = true;
        Aion2.Capture.LoginCapture.LoginStarted(list);
        Aion2.Capture.LoginCapture.NoteCharacter("Aahz", list.AddMinutes(-10)); // his record still stands when the first lists of the next one report a change
        Aion2.Capture.LoginCapture.Flush(force: true);
        bool waits = Aion2.Capture.LoginCapture.Next() is null;
        Aion2.Capture.LoginCapture.NoteCharacter("DonBruce", list.AddSeconds(4));
        Aion2.Capture.LoginCapture.Flush(force: true);
        bool right = Aion2.Capture.LoginCapture.Next() is { Name: "DonBruce" };
        Aion2.Capture.LoginCapture.Enabled = false;
        Console.WriteLine($"  -> a shared login waits for the record of its own character: {waits}, and has its name: {right}");
        return waits && right;
    }

    /// <summary>Files written before this was right hold presets and boards of another class.</summary>
    private static bool OldFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "aiondps-old-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            static List<Aion2SavedCharacter.SavedSkill> List(int id) => new() { new(id, 10, 10) };
            var file = new Aion2SavedCharacter { Name = "", ClassCode = 46, Level = 45, Skills = List(Brawl), ActivePreset = 2 };
            file.Presets.AddRange(new Aion2SavedCharacter.SavedPreset[] { new(1, DateTime.Now, List(Keen)), new(2, DateTime.Now, List(Brawl)) });
            file.Daevanion.AddRange(new Aion2SavedCharacter.SavedBoard[] { new(11, new() { 110113 }), new(111, new() { 1110113 }) });
            Aion2CharacterStore.Save(path, file);
            bool clean = Aion2CharacterStore.Load(path) is { } read && read.Presets.Count == 0 && read.ActivePreset == 1 && read.Daevanion.Select(b => b.Board).SequenceEqual(new[] { 111 });
            Console.WriteLine($"  -> an older file is read without the presets and boards of another class: {clean}");
            return clean;
        }
        finally
        {
            File.Delete(path);
        }
    }
}

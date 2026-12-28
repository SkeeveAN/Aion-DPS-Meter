using System.IO;
using AionDPS.Aion2;
using AionDPS.Aion2.Capture;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>The replay map: position frames of the debug recordings, the walks kept without jumps, the size of a boss skill's area learnt from who it hit, and the replay put together.</summary>
public static class SelfCheckReplay
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Replay map (positions, areas learnt, the replay itself):");
        var entities = new Aion2EntityDirectory();
        var decoder = new Aion2FrameDecoder(Aion2Protocol.Load(), entities);
        DateTime at = new(2026, 10, 13, 20, 0, 0);
        bool ok = true;

        // real position frames of other entities: the entity, then the place in centimetres (the offset differs by family)
        decoder.Decode(Convert.FromHexString("1A37804F0000A6823B479193B546000C0347B35C"), at);
        decoder.Decode(Convert.FromHexString("1F37D11302294C854758C39B4640B7F9464449F7A2EFC2A6A6B4440FF07CC401"), at);
        decoder.Decode(Convert.FromHexString("3C37D19A010376D23A477104B046004003471446E9C2070201A4AAF500EFA6F65FA403"), at);
        var a = entities.Combat.PositionAt(10112, at);
        var b = entities.Combat.PositionAt(2513, at);
        var c = entities.Combat.PositionAt(19793, at);
        bool frames = a is { } pa && Math.Abs(pa.X - 48002.65) < 1 && Math.Abs(pa.Y - 23241.78) < 1
            && b is { } pb && Math.Abs(pb.X - 68249.3) < 2 && Math.Abs(pb.Y - 19937.67) < 2
            && c is { } pc && Math.Abs(pc.X - 47826.46) < 1 && Math.Abs(pc.Y - 22530.22) < 1;
        Console.WriteLine($"  -> position frames of three families give the place of entities that are not the local player: {frames}");
        ok &= frames;

        // a wrong reading is no jump; a real one counts once the next reading agrees
        var state = new Aion2CombatState();
        state.NotePosition(at, 7, 0, 100);
        state.NotePosition(at.AddMilliseconds(400), 7, 200, 100);
        state.NotePosition(at.AddMilliseconds(800), 7, 50000, 50000); // a wrong reading
        state.NotePosition(at.AddMilliseconds(1200), 7, 400, 100);
        state.NotePosition(at.AddMilliseconds(1600), 7, 60000, 100); // a jump ...
        state.NotePosition(at.AddMilliseconds(2000), 7, 60100, 100); // ... that the next reading confirms
        FightExtras kept = state.Slice(at, at.AddSeconds(3), _ => "x", _ => true);
        var xs = kept.Tracks!.Single().X;
        bool jumps = xs.SequenceEqual(new[] { 0, 200, 400, 60000, 60100 });
        Console.WriteLine($"  -> a wrong reading (50,000 m away for a moment) is dropped, a real jump kept once confirmed: {jumps}");
        ok &= jumps;

        // the own bars: the block of a real character record (27 December 2026), and what a stats frame changes in it
        byte[] record = Convert.FromHexString("00ec624600009b4372dc01dac302dac302760e0000760e000000000000000000007056020070560200b0040000f049020001000000a0860100a086010090940d0090940d000108");
        Aion2OwnVitals? own = Aion2OwnVitals.TryRead(record, 7);
        bool bars = own is { Hp: 41434, HpMax: 41434, Mp: 3702, MpMax: 3702, Stamina: 153200, StaminaMax: 153200 }
            && Aion2OwnVitals.TryRead(record.AsSpan(0, record.Length - 8), 7) is null // cut off: nothing instead of a guess
            && own.With(new (byte, uint)[] { (1, 3454), (3, 18200), (6, 890000) }, 31379, null) is { Hp: 31379, HpMax: 41434, Mp: 3454, Stamina: 18200 }
            && Aion2OwnVitals.Bar(null, 3702) == (3702, 3702) && Aion2OwnVitals.Bar(3702, 2000) == (3702, 3702) && Aion2OwnVitals.Bar(5, null) == (5, 5) && Aion2OwnVitals.Bar(null, null) is null;
        var whose = new Aion2EntityDirectory();
        whose.NoteOwnVitals(9, Array.Empty<(byte, uint)>(), 100, 100); // a frame without the small values can be anyone's
        bars &= whose.OwnVitals is null;
        whose.NoteOwnVitals(7, new (byte, uint)[] { (8, 3702) }, null, null);
        whose.NoteOwnVitals(9, Array.Empty<(byte, uint)>(), 100, 100);
        whose.NoteOwnVitals(7, Array.Empty<(byte, uint)>(), 500, null);
        bars &= whose.OwnVitals is { Entity: 7, Hp: 500, MpMax: 3702 };
        var arranged = new Ui.MeterSettings();
        IReadOnlyList<string> dropped = Array.Empty<string>();
        int drops = 0;
        var list = new Ui.DragRows(order => { dropped = order; drops++; });
        foreach (string id in Ui.OwnBarsView.Ids)
        {
            list.Add(id, new System.Windows.Controls.Border { Height = 40 });
        }

        list.Measure(new System.Windows.Size(300, 400));
        list.Arrange(new System.Windows.Rect(0, 0, 300, 120));
        list.Grab(2, 100);
        list.DragTo(85); // less than half a row: nothing moves
        list.Drop();
        bars &= drops == 0 && list.Order.SequenceEqual(Ui.OwnBarsView.Ids);
        list.Grab(2, 100);
        list.DragTo(50);
        list.DragTo(-500); // far above the list: the first place
        list.Drop();
        bars &= drops == 1 && dropped.SequenceEqual(new[] { "stamina", "hp", "mp" });
        arranged.OwnBarsOrder = dropped.ToList();
        arranged = System.Text.Json.JsonSerializer.Deserialize<Ui.MeterSettings>(System.Text.Json.JsonSerializer.Serialize(arranged))!;
        bars &= Ui.OwnBarsView.OrderOf(arranged).SequenceEqual(new[] { "stamina", "hp", "mp" }); // kept in the file
        arranged.OwnBarsOrder = new List<string> { "mp", "x", "mp" };
        bars &= Ui.OwnBarsView.OrderOf(arranged).SequenceEqual(new[] { "mp", "hp", "stamina" }); // a damaged list is mended
        Console.WriteLine($"  -> the own bars read hit points, MP and stamina from the character record and the stats frame, and nobody else's, and keep the chosen order: {bars}");
        ok &= bars;

        // the voice: several casters with the same attack are one announcement, everything else is said
        var echo = new Ui.CastSpeech.EchoFilter();
        bool voice = !echo.IsEcho("circle", false, false, "1", at)
            && echo.IsEcho("circle", false, false, "2", at) // two in the same moment
            && echo.IsEcho("circle", false, false, "3", at.AddSeconds(1.2))
            && !echo.IsEcho("circle", true, false, "4", at.AddSeconds(1.2)) // aimed at the player
            && !echo.IsEcho("circle", false, true, "5", at.AddSeconds(1.2)) // lethal
            && !echo.IsEcho("line", false, false, "6", at.AddSeconds(1.2))
            && !echo.IsEcho("circle", false, false, "7", at.AddSeconds(1.6)) // the series goes on: heard again
            && !echo.IsEcho("circle", false, false, "7", at.AddSeconds(2.0)); // the same caster attacks again
        Console.WriteLine($"  -> the voice says the same attack of several casters once, and never holds back one on you, a lethal one or the caster's next: {voice}");
        ok &= voice;

        // the area of a boss skill: how far from where it was wound up the players stood that it hit
        const int boss = 100, skill = 1236440;
        state = new Aion2CombatState();
        int[] reaches = { 300, 350, 400, 450, 500, 320, 380 };
        for (int i = 0; i < reaches.Length; i++)
        {
            DateTime t0 = at.AddSeconds(i * 10);
            state.NotePosition(t0, 1, 1000 + reaches[i], 1000);
            state.NotePosition(t0.AddSeconds(1.5), 1, 1000 + reaches[i], 1000);
            state.NoteWindup(new CastNotice(boss, skill, 1, t0, 1000, 0, 1000, 1000, 0, true));
            state.NoteHit(t0.AddMilliseconds(1300), boss, 1, skill, 500, targetIsPlayer: true, targetIsLocal: false);
        }

        int? radius = state.LessonOf(skill)?.RadiusCm;
        bool area = radius is int r && r is > 400 and < 700;
        Console.WriteLine($"  -> the area of a skill is learnt from where its hits landed (radius {radius} cm for hits at 3-5 m): {area}");
        ok &= area;

        // the replay put together
        var track = new PositionTrack(1, at, new[] { 0, 5000, 10000 }, new[] { 0, 1000, 1000 }, new[] { 0, 0, 1000 });
        var bossTrack = new PositionTrack(boss, at, new[] { 0, 10000 }, new[] { 500, 500 }, new[] { 500, 500 });
        var extras = new FightExtras(Array.Empty<SkillUse>(), Array.Empty<BuffEvent>(), new[] { new StaggerEvent(at.AddSeconds(8), boss, 0, 0, true) }, new Dictionary<int, string>(),
            new[] { track, bossTrack }, new[] { new WindupRecord(at.AddSeconds(2), boss, skill, 1, 1500, 90, 500, 500, true) }, new[] { new DeathRecord(at.AddSeconds(9), 1) }, null);
        var hits = new[] { new DamageEvent(at.AddSeconds(3.7), boss, 1, 800, false, "Slam", SkillId: skill) };
        ReplayData data = ReplayBuilder.Build("Test", extras, hits, at, at.AddSeconds(10), id => id == boss ? ("Boss", "", false) : ("Me", "Cleric", true), _ => 650, _ => "Slam");
        var entity = data.Entities.Single(e => e.Id == 1);
        bool halfway = entity.At(at, 2.5) is { } mid && Math.Abs(mid.X - 500) < 0.1 && Math.Abs(mid.Y) < 0.1; // between the readings at 0 s and 5 s
        bool put = data.HasData && data.Entities.Count == 2 && data.Areas.Count == 1 && data.Areas[0].RadiusCm == 650 && Math.Abs(data.Areas[0].End - 3.5) < 0.01
            && data.Hits.Count == 1 && data.Deaths.Count == 1 && data.Staggers.Count == 1 && halfway;
        Console.WriteLine($"  -> a walk is drawn straight between two readings ({halfway}); the replay has the group, the boss, its area, the hit, the death and the stagger: {put}");
        ok &= put;

        // another monster the group fought is an "add": a marker of its own, no area, no health
        const int add = 300;
        var addTrack = new PositionTrack(add, at, new[] { 0, 4000 }, new[] { 100, 300 }, new[] { 100, 100 });
        var withAdd = extras with { Tracks = new[] { track, bossTrack, addTrack } };
        ReplayData addData = ReplayBuilder.Build("Test", withAdd, hits, at, at.AddSeconds(10), id => id == boss ? ("Boss", "", false) : id == add ? ("Imp", "", false) : ("Me", "Cleric", true), _ => 650, _ => "Slam", id => id == add);
        bool adds = addData.Entities.Single(e => e.Id == add).Role == ReplayRole.Add && addData.Entities.Single(e => e.Id == boss).Role == ReplayRole.Boss && addData.Areas.Count == 1;
        Console.WriteLine($"  -> another monster of the fight is an add (no area of its own, the boss stays the boss): {adds}");
        ok &= adds;

        // an add that never moved has one point (where it appeared): it stands there until it dies
        const int still = 301;
        var stillTrack = new PositionTrack(still, at.AddSeconds(-20), new[] { 0 }, new[] { 700 }, new[] { 300 });
        var withStill = extras with { Tracks = new[] { track, bossTrack, stillTrack }, Deaths = new[] { new DeathRecord(at.AddSeconds(6), still) } };
        ReplayData stillData = ReplayBuilder.Build("Test", withStill, hits, at, at.AddSeconds(10), id => id == boss ? ("Boss", "", false) : id == still ? ("Imp", "", false) : ("Me", "Cleric", true), _ => 650, _ => "Slam", id => id == still);
        ReplayEntity imp = stillData.Entities.Single(e => e.Id == still);
        bool stays = imp.Static && imp.At(at, 1) is { X: 700 } && imp.At(at, 5.9) is { Y: 300 } && imp.At(at, 6.1) is null && stillData.Entities.Count == 3;
        Console.WriteLine($"  -> a monster that never moved stands where it appeared until it dies: {stays}");
        ok &= stays;

        // the own character: between two readings (0 s and 5 s) the spot is an estimate, within 1.5 s of one it is not, and nobody else's ever is
        ReplayData selfData = ReplayBuilder.Build("Test", extras, hits, at, at.AddSeconds(10), id => id == boss ? ("Boss", "", false) : ("Me", "Cleric", true), _ => 650, _ => "Slam", null, id => id == 1);
        ReplayEntity me = selfData.Entities.Single(e => e.Id == 1);
        bool estimates = me.IsSelf && me.EstimatedAt(at, 2.5) && !me.EstimatedAt(at, 0.5) && !me.EstimatedAt(at, 4.0) && !me.EstimatedAt(at, 5) && !selfData.Entities.Single(e => e.Id == boss).EstimatedAt(at, 2.5);
        Console.WriteLine($"  -> the own character's spot between two readings is marked as an estimate: {estimates}");
        ok &= estimates;

        // the upload for the replay: the own path and the monsters' always, another player's only with the switch; the paths other clients sent fill the map
        var palTrack = new PositionTrack(2, at, new[] { 0, 5000 }, new[] { 10, 20 }, new[] { 30, 40 });
        var shared = extras with { Tracks = new[] { track, palTrack, bossTrack } };
        Func<int, (string, string, bool)> who = id => id == boss ? ("Boss", "", false) : id == 2 ? ("Pal", "Chanter", true) : ("Me", "Cleric", true);
        ReplayData sharedData = ReplayBuilder.Build("Test", shared, hits, at, at.AddSeconds(10), who, _ => 650, _ => "Slam", null, id => id == 1);
        var without = AionDPS.Upload.ReplayUploadBuilder.Tracks(sharedData, includeOthers: false);
        var with = AionDPS.Upload.ReplayUploadBuilder.Tracks(sharedData, includeOthers: true);
        bool upload = without.Select(t => t.Name).OrderBy(n => n).SequenceEqual(new[] { "Boss", "Me" }) && with.Select(t => t.Name).OrderBy(n => n).SequenceEqual(new[] { "Boss", "Me", "Pal" })
            && with.Single(t => t.Name == "Pal") is { Kind: "player", ClassName: "Chanter", IsSelf: false } && with.Single(t => t.Name == "Boss") is { Kind: "boss", ClassName: null }
            && with.Single(t => t.Name == "Me").IsSelf && with.All(t => t.StartedAt.Kind == DateTimeKind.Utc);
        long startMs = new DateTimeOffset(at.ToUniversalTime()).ToUnixTimeMilliseconds();
        var fromOthers = new[]
        {
            new AionDPS.Upload.ServerReplayTrack("player", "Me", "Cleric", startMs, new[] { 2500, 7500 }, new[] { 250, 750 }, new[] { 0, 500 }, 2),
            new AionDPS.Upload.ServerReplayTrack("add", "Imp", null, startMs, new[] { 0 }, new[] { 700 }, new[] { 300 }, 1),
        };
        ReplayData filled = ReplayMerge.Apply(sharedData, fromOthers);
        ReplayEntity meFilled = filled.Entities.Single(e => e.Id == 1);
        bool merged = meFilled.Track.T.Length == 5 && meFilled.At(at, 2.5) is { X: 250 } && !meFilled.EstimatedAt(at, 2.5) && filled.Entities.Count == sharedData.Entities.Count + 1
            && filled.Entities.Single(e => e.Name == "Imp").Role == ReplayRole.Add && ReferenceEquals(ReplayMerge.Apply(sharedData, Array.Empty<AionDPS.Upload.ServerReplayTrack>()), sharedData);
        Console.WriteLine($"  -> the upload for the replay leaves other players' paths out without the switch ({upload}); the paths other clients sent fill the map ({merged})");
        ok &= upload && merged;

        // the paths are put together by the name the fight has (the boss's English one); on the map the boss and a player without a name are called as the program's language has it
        ReplayData named = ReplayBuilder.Build("Test", extras, hits, at, at.AddSeconds(10), id => id == boss ? ("Talisra of the Void", "", false) : ("Player #12", "Cleric", true), _ => 650, _ => "Slam");
        ReplayData both = ReplayMerge.Apply(named, new[] { new AionDPS.Upload.ServerReplayTrack("boss", "Talisra of the Void", null, startMs, new[] { 5000 }, new[] { 500 }, new[] { 500 }, 1) });
        string program = Ui.LocalizationManager.Instance.Language;
        Ui.LocalizationManager.Instance.Language = "de";
        string onMap = string.Join(", ", both.Entities.Select(e => e.ShownName).OrderBy(n => n, StringComparer.Ordinal));
        Ui.LocalizationManager.Instance.Language = program;
        bool oneBoss = both.Entities.Single(e => e.Role == ReplayRole.Boss) is { Name: "Talisra of the Void", Track.T.Length: 3 } && onMap == "Spieler #12, Talisra der Leere";
        Console.WriteLine($"  -> the boss of the other clients' paths is the own one, on the map it has the name of the program's language ({onMap}): {oneBoss}");
        ok &= oneBoss;

        // the program ended while it wrote: the line is cut off, and what a later run appended hangs on to it
        string[] lines = Enumerable.Range(1, 4).Select(i => SegmentRecording.Serialize(new TcpSegment(at.AddSeconds(i), "1.2.3.4:13328", "10.0.0.2:5000", (uint)i, new byte[] { 1, 2, 3 }, true))).ToArray();
        string cutFile = Path.Combine(Path.GetTempPath(), "aiondps-cut-" + Guid.NewGuid().ToString("N") + ".jsonl");
        File.WriteAllText(cutFile, $"{lines[0]}\n{lines[1][..83]}{lines[1]}\n{lines[2]}\n{lines[3][..83]}");
        string got;
        try
        {
            got = string.Join(" ", SegmentRecording.Read(cutFile).Select(s => s.Sequence));
        }
        catch (System.Text.Json.JsonException)
        {
            got = "crash";
        }

        File.Delete(cutFile);
        Console.WriteLine($"  -> a recording that breaks off in the middle of a line gives everything else in it: {got == "1 3"}");
        ok &= got == "1 3";
        return ok;
    }
}

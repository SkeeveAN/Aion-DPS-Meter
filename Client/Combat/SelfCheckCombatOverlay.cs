using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>The frames behind the combat overlay (casts, whom an entity aims at, effects, maximum hit points), as the game sent
/// them in the debug recordings of 2026-10-12 - the bytes are copied from there.</summary>
public static class SelfCheckCombatOverlay
{
    private static byte[] Hex(string hex) => Convert.FromHexString(hex);

    /// <summary>What the Ludra guide announces next, on the casts of real fights: by her hit points, by what she did before, and nothing any more when it did not come.</summary>
    private static bool RunBossGuide()
    {
        DateTime start = DateTime.Now;
        (string First, bool Likely, double Seconds)? Next(double hp, double later, params (int Skill, double At)[] casts)
        {
            var dir = new Aion2EntityDirectory();
            const int Ludra = 69594;
            dir.RegisterNpc(Ludra, 2301014);
            AionDPS.Ui.BossForecast.Reset();
            dir.HitPoints.Note(Ludra, start, 1_000_000);
            dir.HitPoints.Note(Ludra, start.AddMilliseconds(1), (long)(hp * 10_000));
            DateTime now = start;
            foreach ((int skill, double at) in casts)
            {
                now = start.AddSeconds(at);
                dir.Combat.NoteWindup(new CastNotice(Ludra, skill, 0, now, 1500, 0, 0, 0, 0, false));
                AionDPS.Ui.BossForecast.Build(dir, now);
            }

            var row = AionDPS.Ui.BossForecast.Build(dir, now.AddSeconds(later)).FirstOrDefault(r => r.SecondsLeft is not null);
            return row is null ? null : (row.Title, row.Likely, row.SecondsLeft!.Value);
        }

        string Title(string mechanic) => AionDPS.Ui.LocalizationManager.Instance[$"Guide.Ludra.{mechanic}.T"];
        const int Sides = 1803140, Zikel = 1803390, Orbs = 1803200, Line = 1803110, Bingo = 1803010;
        bool sides = Next(92, 1, (Sides, 0))?.First == Title("leap") && Next(87, 1, (Sides, 0))?.First == Title("attack-1") && Next(84, 1, (Sides, 0)) is { } shrink && shrink.First == Title("shrink") && Math.Abs(shrink.Seconds - 10.45) < 0.1;
        bool zikel = Next(38, 1, (Orbs, 0), (Zikel, 55))?.First == Title("orbs") && Next(32, 1, (Orbs, 0), (Zikel, 55))?.First == Title("colors") && Next(38, 1, (Zikel, 0)) is { Likely: true } none && none.First == Title("tornados");
        bool retry = Next(40, 30, (Bingo, 0), (Line, 8.4), (Line, 17.1)) is { } later && later.First == Title("zikel") && Math.Abs(later.Seconds - 2.1) < 0.1;
        bool gone = Next(84, 20, (Sides, 0)) is null;

        // the one going on counts down to its damage, not to the end of its cast, and is ticked off only then
        AionDPS.Ui.GuideEntry? Going(int skill, double later)
        {
            var dir = new Aion2EntityDirectory();
            dir.RegisterNpc(69594, 2301014);
            AionDPS.Ui.BossForecast.Reset();
            dir.Combat.NoteWindup(new CastNotice(69594, skill, 0, start, 1500, 0, 0, 0, 0, false));
            AionDPS.Ui.BossForecast.Build(dir, start);
            return AionDPS.Ui.BossForecast.BuildGuide(dir, start.AddSeconds(later)).FirstOrDefault(g => g.Kind == AionDPS.Ui.GuideKind.Now);
        }

        const int RunOut = 1803230;
        bool impact = Going(RunOut, 0.1)?.Row.WholeSeconds == 5 && Going(RunOut, 4.4)?.Row.WholeSeconds == 1 && Going(RunOut, 4.6) is null
            && Going(Orbs, 1) is { Row.WholeSeconds: null } && Going(Orbs, 2.2) is null
            && Going(1803310, 1)?.Row.WholeSeconds == 1 && Going(1803310, 3) is { Row.WholeSeconds: null } && Going(1803310, 4.4) is null; // two rings: "now" until the second
        AionDPS.Ui.BossForecast.Reset();
        Console.WriteLine($"  -> Ludra guide: after the stomp by her hit points: {sides}; after Zikel orbs, colors or tornados: {zikel}; Zikel late, the next moment counts: {retry}; what did not come is dropped: {gone}; now counts down to the damage: {impact}");
        return sides && zikel && retry && gone && impact;
    }

    /// <summary>What the Ludra guide says to do is read in a second or not at all: in every language each line is whole in the overlay as it comes (done, going on now, coming and only probable, tied to her
    /// hit points), what to do now is written larger than what comes, and the player's font size reaches every text.</summary>
    private static bool RunGuideTexts()
    {
        const double Frame = 2 * (1 + 2 + 12); // the overlay's border, its padding and the one of the panel in it, left and right
        var everything = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
        AionDPS.Ui.LocalizationManager loc = AionDPS.Ui.LocalizationManager.Instance;
        string language = loc.Language;
        AionDPS.Ui.BossGuide guide = AionDPS.Ui.BossGuides.All.First(g => g.Id == "Ludra");
        double room = AionDPS.Ui.WidgetKind.SizeOf(AionDPS.Ui.LudraGuideView.Id).Width - Frame;
        var announced = guide.Next.Values.SelectMany(rules => rules).Select(rule => rule.Mechanic).ToHashSet();
        var cut = new List<string>();
        bool larger = true, scaled = true;
        foreach (string spoken in AionDPS.Ui.LocalizationManager.SupportedLanguages.Select(l => l.Code))
        {
            loc.Language = spoken;
            foreach (string mechanic in guide.Mechanics.Select(m => m.Id))
            {
                AionDPS.Ui.GuideEntry Line(AionDPS.Ui.GuideKind kind, double? seconds, string badge = "", bool likely = false) =>
                    new(new AionDPS.Ui.ForecastRowData(AionDPS.Ui.BossGuides.Title(guide, mechanic), AionDPS.Ui.BossGuides.Action(guide, mechanic), badge, seconds, false, likely), kind);
                var lines = new List<AionDPS.Ui.GuideEntry> { Line(AionDPS.Ui.GuideKind.Now, 9), Line(AionDPS.Ui.GuideKind.Past, null) };
                if (announced.Contains(mechanic))
                {
                    lines.Add(Line(AionDPS.Ui.GuideKind.Next, 59, likely: true));
                }

                lines.AddRange(guide.Gates.Where(g => g.Mechanic == mechanic).Select(g => Line(AionDPS.Ui.GuideKind.Next, null, string.Format(loc["Combat.Forecast.AtHp"], g.HpPercent))));
                var body = (System.Windows.Controls.StackPanel)AionDPS.Ui.LudraGuideView.Body(lines, loc, false);
                AionDPS.Ui.ThemeManager.AddOverlayFontSizes(body.Resources, 12);
                body.Measure(new System.Windows.Size(room, double.PositiveInfinity));
                body.Arrange(new System.Windows.Rect(0, 0, room, body.DesiredSize.Height));
                var texts = body.Children.Cast<System.Windows.Controls.Border>()
                    .Select(line => ((System.Windows.Controls.DockPanel)line.Child).Children.OfType<System.Windows.Controls.StackPanel>().Single()).ToList(); // the attack's name and what to do
                larger &= texts.Skip(1).All(t => ((System.Windows.Controls.TextBlock)t.Children[1]).FontSize < ((System.Windows.Controls.TextBlock)texts[0].Children[1]).FontSize);
                foreach (System.Windows.Controls.StackPanel text in texts)
                {
                    foreach (System.Windows.Controls.TextBlock words in text.Children)
                    {
                        words.Measure(everything);
                        if (words.DesiredSize.Width > text.ActualWidth + 0.5)
                        {
                            cut.Add($"{spoken} {mechanic}: {words.Text} ({words.DesiredSize.Width:0} of {text.ActualWidth:0})");
                        }
                    }
                }

                AionDPS.Ui.ThemeManager.AddOverlayFontSizes(body.Resources, 24);
                scaled &= texts.SelectMany(t => t.Children.Cast<System.Windows.Controls.TextBlock>()).All(words => words.FontSize >= 24);
            }
        }

        loc.Language = language;
        Console.WriteLine($"  -> Ludra guide: every line is whole in every language: {cut.Count == 0}{(cut.Count > 0 ? $" ({cut.Count}: " + string.Join("; ", cut.Take(8)) + " ...)" : "")}; what to do now is written larger: {larger}; the font size of the player reaches every line: {scaled}");
        return cut.Count == 0 && larger && scaled;
    }

    /// <summary>Who it was is what a player looks for after dying: in every language the killer's name is written larger than everything around it, a long one gets smaller instead of losing its end - though never
    /// smaller than normal text -, nothing is cut off in the overlay as it comes, and the player's font size reaches every text.</summary>
    private static bool RunKilledBy()
    {
        (double width, double height) = AionDPS.Ui.WidgetKind.SizeOf(AionDPS.Ui.KilledByView.Id);
        double room = width - 2 * (1 + 2 + 12), tall = height - 2 * (1 + 2 + 8); // without the overlay's border, its padding and the one of the panel in it
        AionDPS.Ui.LocalizationManager loc = AionDPS.Ui.LocalizationManager.Instance;
        string language = loc.Language;
        static IEnumerable<System.Windows.Controls.TextBlock> Words(System.Windows.DependencyObject of) => System.Windows.LogicalTreeHelper.GetChildren(of).OfType<System.Windows.DependencyObject>()
            .SelectMany(child => child is System.Windows.Controls.TextBlock words ? new[] { words } : Words(child));
        System.Windows.Controls.Border Drawn(AionDPS.Ui.KilledByData data, double font)
        {
            var body = (System.Windows.Controls.Border)AionDPS.Ui.KilledByView.Body(data, loc, false);
            AionDPS.Ui.ThemeManager.AddOverlayFontSizes(body.Resources, font);
            body.Measure(new System.Windows.Size(room, double.PositiveInfinity));
            body.Arrange(new System.Windows.Rect(0, 0, room, body.DesiredSize.Height));
            return body;
        }

        static double SizeOf(System.Windows.Controls.TextBlock words, System.Windows.Controls.Border body) => words.FontSize * words.TransformToAncestor(body).TransformBounds(new System.Windows.Rect(0, 0, 1, 1)).Width;
        double Width(string name, double size)
        {
            var words = new System.Windows.Controls.TextBlock { Text = name, FontSize = size, FontWeight = System.Windows.FontWeights.Bold };
            words.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            return words.DesiredSize.Width;
        }

        var small = new List<string>();
        var cut = new List<string>();
        var shortened = new List<string>();
        bool scaled = true;
        foreach (string spoken in AionDPS.Ui.LocalizationManager.SupportedLanguages.Select(l => l.Code))
        {
            loc.Language = spoken;
            AionDPS.Ui.KilledByData sample = AionDPS.Ui.KilledByView.Sample(loc);
            System.Windows.Controls.Border body = Drawn(sample, 12);
            var words = Words(body).ToList();
            System.Windows.Controls.TextBlock killer = words.Single(w => w.Text == sample.Killer);
            double largest = words.Where(w => w != killer).Max(w => SizeOf(w, body));
            if (SizeOf(killer, body) <= largest)
            {
                small.Add($"{spoken}: {SizeOf(killer, body):0.#}, beside it {largest:0.#}");
            }

            if (body.DesiredSize.Height > tall)
            {
                cut.Add($"{spoken}: {body.DesiredSize.Height:0.0} of {tall:0}");
            }

            // the longest name its place holds in the size of normal text
            double place = ((System.Windows.FrameworkElement)words.Single(w => w.Text.StartsWith('☠')).Parent).ActualWidth;
            string longest = "n";
            while (Width(longest + "n", 12) <= place)
            {
                longest += "n";
            }

            body = Drawn(sample with { Killer = longest }, 12);
            killer = Words(body).Single(w => w.Text == longest);
            if (killer.ActualWidth < Width(longest, killer.FontSize) - 0.5 || SizeOf(killer, body) < 11.99)
            {
                shortened.Add($"{spoken}: {killer.ActualWidth:0} of {Width(longest, killer.FontSize):0} at {SizeOf(killer, body):0.#}");
            }

            scaled &= Words(Drawn(sample, 24)).All(w => w.FontSize >= 24);
        }

        loc.Language = language;
        static string Why(List<string> wrong) => (wrong.Count == 0) + (wrong.Count == 0 ? "" : " (" + string.Join("; ", wrong) + ")");
        Console.WriteLine($"  -> killed by: the killer's name is the largest text in every language: {Why(small)}; nothing is cut off in the overlay as it comes: {Why(cut)}; "
            + $"a long name gets smaller, not shorter, down to normal text: {Why(shortened)}; the font size of the player reaches every line: {scaled}");
        return small.Count == 0 && cut.Count == 0 && shortened.Count == 0 && scaled;
    }

    /// <summary>Whose bar the boss HP overlay shows: the marked boss, unless it is dead or left behind while another boss is hit; a boss marked before the pull is whole.</summary>
    private static bool RunBossBar()
    {
        DateTime now = DateTime.Now;
        const int First = 501, Second = 502, Pull = 503;
        Aion2EntityDirectory With(long firstHp, double age, int marked, bool hit)
        {
            var dir = new Aion2EntityDirectory();
            dir.RegisterNpc(Pull, 2301014); // Ludra: only her appearance tells her maximum, no hit points were sent yet
            dir.HitPoints.NoteSpawn(Pull, (194_508_974, 194_508_974));
            dir.HitPoints.Note(First, now.AddSeconds(-100), 2_000_000);
            dir.HitPoints.Note(First, now.AddSeconds(-age), firstHp);
            dir.HitPoints.Note(Second, now, 50_000_000);
            dir.SetLocalTarget(marked);
            if (hit)
            {
                dir.NoteLocalHit(Second);
            }

            return dir;
        }

        int? Shown(Aion2EntityDirectory dir) => AionDPS.Ui.CombatOverlayData.BossHp(dir, now)?.Id;
        bool marked = Shown(With(1_000_000, 1, First, true)) == First;
        bool corpse = Shown(With(0, 1, First, true)) == Second;
        bool left = Shown(With(1_000_000, 60, First, true)) == Second && Shown(With(1_000_000, 60, First, false)) == First;
        AionDPS.Ui.BossHpData? before = AionDPS.Ui.CombatOverlayData.BossHp(With(0, 1, Pull, false), now);
        bool pull = before is { Id: Pull } && before.Hp == before.Max && Shown(With(0, 1, Pull, true)) == Second;
        Console.WriteLine($"  -> boss HP bar: the marked boss first: {marked}; a corpse marked, another boss hit: {corpse}; a mark left behind: {left}; marked before the pull, whole: {pull}");
        return marked && corpse && left && pull;
    }

    public static bool Run()
    {
        Console.WriteLine("[selftest] Combat overlay frames (windup, cast, effects, maximum hit points):");
        var entities = new Aion2EntityDirectory();
        var decoder = new Aion2FrameDecoder(Aion2Protocol.Load(), entities);
        DateTime at = new(2026, 10, 12, 21, 3, 6, 187);
        bool ok = true;

        // a monster winds up a skill: 1,500 ms, aimed at entity 41,205
        decoder.Decode(Hex("0938C8950102D8DD12000102F5C10246E29042934E3F4705C6B846001D0347DC0B01904E"), at);
        var casts = entities.Combat.Casts(at.AddMilliseconds(200), TimeSpan.FromSeconds(1));
        bool windup = casts.Count == 1 && casts[0].Notice.Actor == 19144 && casts[0].Notice.SkillId == 1236440
            && casts[0].Notice.Target == 41205 && casts[0].Notice.DurationMs == 1500 && casts[0].Notice.HasPosition && Math.Abs(casts[0].Notice.Facing - 72.44) < 0.1;
        Console.WriteLine($"  -> windup: caster 19144, skill 1236440, aimed at 41205, 1500 ms, with a position: {windup}");
        ok &= windup;

        bool over = entities.Combat.Casts(at.AddMilliseconds(1500 + 4500), TimeSpan.FromSeconds(1)).Count == 0;
        Console.WriteLine($"  -> the cast is gone a few seconds after it ended: {over}");
        ok &= over;

        // a player's skill cast: remembered as whom the player aims at
        DateTime castAt = at.AddSeconds(1);
        decoder.Decode(Hex("0238FC4500E5A709010E00FC45B6B60442EE550100"), castAt);
        bool aim = entities.Combat.TargetOf(8956, castAt.AddSeconds(1), TimeSpan.FromSeconds(6)) == 8956
            && entities.Combat.TargetOf(8956, castAt.AddSeconds(30), TimeSpan.FromSeconds(6)) is null;
        Console.WriteLine($"  -> a cast notice gives the caster's target for a few seconds only: {aim}");
        ok &= aim;

        // an effect on entity 5,174 (instance 55, effect 200 = skill 20, 300 ms), then one that ends
        decoder.Decode(Hex("2A38B6280111" + "37" + "C8000000" + "2C010000" + "00000000" + "7E62572CA1010000" + "B628" + "0100" + "C8FB3A47" + "3411B446" + "001B0347"), at);
        var buffs = entities.Combat.BuffsOn(5174, at.AddMilliseconds(100));
        bool on = buffs.Count == 1 && buffs[0].Instance == 55 && buffs[0].SkillId == 20 && buffs[0].DurationMs == 300 && buffs[0].Caster == 5174;
        bool expired = entities.Combat.BuffsOn(5174, at.AddMilliseconds(400)).Count == 0;
        Console.WriteLine($"  -> effect on 5174: instance 55, skill 20, 300 ms, from itself: {on}; gone after its time: {expired}");
        ok &= on && expired;

        entities.Combat.NoteBuff(new BuffNotice(at, 10112, 42, 100, 10, -1, 1));
        decoder.Decode(Hex("2C38804F01002A01"), at.AddSeconds(1));
        bool ended = entities.Combat.BuffsOn(10112, at.AddSeconds(2)).Count == 0;
        Console.WriteLine($"  -> an effect without an end stays until its end frame (instance 42 on 10112): {ended}");
        ok &= ended;


        // what the overlay makes of it: a monster that is no boss shows only when asked for; the target of the target follows the clicked target, and with the healer bar the health bar (always the clicked target's) and the effects join it
        var settings = new AionDPS.Ui.MeterSettings();
        DateTime during = at.AddMilliseconds(400);
        bool hidden = AionDPS.Ui.CombatOverlayData.Casts(entities, settings, during, "en").Count == 0;
        settings.CombatCastsOfAllMonsters = true;
        var rows = AionDPS.Ui.CombatOverlayData.Casts(entities, settings, during, "en");
        bool shown = rows.Count == 1 && rows[0].CastMs == 1500 && rows[0].TargetText == "#41205" && !rows[0].AtYou;
        Console.WriteLine($"  -> a monster's cast shows on the bar only for \"all monsters\" ({rows.Count} row, aimed at #41205): {hidden && shown}");
        ok &= hidden && shown;

        entities.SetLocalTarget(19144);
        var tot = AionDPS.Ui.CombatOverlayData.TargetOfTarget(entities, settings, during, "en");
        bool totOk = tot is not null && tot.Name == "#41205" && tot.From == "#19144" && tot.Hp is null;
        entities.HitPoints.Note(19144, during, 6400);
        entities.HitPoints.NoteMax(19144, 10000);
        settings.CombatShowHealer = true;
        settings.CombatHealerHpBar = true;
        var withBar = AionDPS.Ui.CombatOverlayData.TargetOfTarget(entities, settings, during, "en");
        bool healerOk = withBar is not null && withBar.Hp == 6400 && withBar.MaxHp == 10000;
        Console.WriteLine($"  -> clicked target 19144: its target is #41205: {totOk}; with the healer bar on, the health bar is the clicked target's, 6,400 of 10,000: {healerOk}");
        ok &= totOk && healerOk;

        decoder.Decode(Hex("008DD47B0201" + "07" + "B51C000000000000"), at);
        bool max = entities.HitPoints.MaxOf(15828) == 7349;
        Console.WriteLine($"  -> HP frame kind 7 is the maximum (7,349 on 15828): {max}");
        ok &= max;
        ok &= RunBossBar();
        ok &= RunBossGuide();
        ok &= RunGuideTexts();
        ok &= RunKilledBy();
        return ok;
    }
}

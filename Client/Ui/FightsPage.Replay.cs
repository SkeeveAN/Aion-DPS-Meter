using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The replay of a fight: on top a film with one time axis for the boss's life and every player, below who stood where and what happened at the moment the needle stands on.</summary>
internal sealed partial class FightsPage
{
    private const double FilmLeft = 162, FilmRight = 122, FilmTop = 28, BossLane = 90, PlayerLane = 44, LaneGap = 4, ControlsHigh = 56, MapWide = 500, MapHigh = 319, EventHigh = 30;

    private readonly SharedTimer _filmTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private (string Key, double At) _film = ("", 0);
    private double _filmSpeed = 1;
    private DateTime _filmLast;
    private Action<double>? _filmGo;
    private Action? _filmPlay;
    private EventHandler? _filmTick;
    private (string Key, ReplayData? Data) _ways = ("", null);

    /// <summary>Something that happened in the fight, for the list and the marks of the film.</summary>
    private sealed record FightEvent(double At, string Icon, Color Ink, string What, string More);

    private void StopReplay()
    {
        _filmTimer.Stop();
        if (_filmTick is not null)
        {
            _filmTimer.Tick -= _filmTick;
        }

        (_filmTick, _filmGo, _filmPlay) = (null, null, null);
    }

    /// <summary>The moment the film opens at: the own death, else the first one, else a good third of the fight, always where something was in sight.</summary>
    private static double FirstMoment(FightModel m)
    {
        IEnumerable<double> wanted = (m.You?.Deaths ?? Array.Empty<FightDeath>()).Concat(m.Deaths).Select(d => d.At).Concat(new[] { m.Seconds * 0.4, m.Seconds * 0.2 });
        return Math.Max(0, wanted.Where(t => !m.Gaps.Any(g => t > g.Start - 1 && t < g.End + 1)).DefaultIfEmpty(m.Seconds * 0.9).First());
    }

    /// <summary>What the boss wound up under a name a player would know: start, length, skill.</summary>
    private static List<(double At, double Length, string Name)> AttacksOf(FightModel m) => (m.Extras?.Windups ?? Array.Empty<WindupRecord>())
        .Where(w => w.Actor == m.Boss!.TargetId && w.At >= m.Start && w.At <= m.End && !FightEffects.IsNameless(w.SkillId))
        .Select(w => ((w.At - m.Start).TotalSeconds, w.DurationMs / 1000.0, Aion2SkillNames.DisplayOf(w.SkillId))).OrderBy(w => w.Item1).ToList();

    private List<FightEvent> EventsOf(FightModel m)
    {
        BossAttempt boss = m.Boss!;
        string name = ShownNames.BossShort(boss.Name);
        var events = new List<FightEvent>();
        events.AddRange(AttacksOf(m).Select(a => new FightEvent(a.At, "flame", Poison, Say("Fights.Events.Casts", name, a.Name), "")));
        events.AddRange(m.Staggers.Select(t => new FightEvent(t, "spark", Gold, Say("Fights.Events.Staggered", name), "")));
        if (boss.Enrage is { } rage)
        {
            events.Add(new FightEvent(rage.At.TotalSeconds, "flame", Bad, Say("Fights.Events.Rage", name), rage.Factor > 0 ? $"×{Part(rage.Factor, 1)}" : ""));
        }

        foreach (FightPlayer p in m.Players)
        {
            string who = ShownNames.Player(p.Name);
            foreach (FightDeath d in p.Deaths)
            {
                string by = d.SkillId > 0 && !FightEffects.IsNameless(d.SkillId) ? Aion2SkillNames.DisplayOf(d.SkillId) : ShownNames.BossShort(KillerOf(m, d));
                events.Add(new FightEvent(d.At, "skull", Bad, p.IsYou ? Loc("Fights.Events.YouDie") : Say("Fights.Events.Dies", who), d.Amount > 0 ? Say("Fights.Events.Blow", by, Num(d.Amount)) : ""));
                if (d.Until < m.Seconds - 0.05)
                {
                    events.Add(new FightEvent(d.Until, "heart", Good, p.IsYou ? Loc("Fights.Events.YouBack") : Say("Fights.Events.Back", who), Say("Fights.Events.After", TimeText.Duration(TimeSpan.FromSeconds(Math.Max(1, Math.Round(d.Until - d.At)))))));
                }
            }
        }

        events.Add(boss.Killed ? new FightEvent(m.Seconds, "check", Good, Say("Fights.Events.Won", name), "")
            : new FightEvent(m.Seconds, "close", Bad, Loc("Fights.Events.Lost"), m.LifeAt(m.Seconds) is { } left ? Say("Fights.LifeLeft", Percent(left)) : ""));
        return events.OrderBy(e => e.At).ToList();
    }

    /// <summary>Who struck the last blow; the boss of the fight also when the file kept no name for the id.</summary>
    private static string KillerOf(FightModel m, FightDeath d) =>
        Combat.Deaths.KillerName(new DamageEvent(default, d.KillerId, d.PlayerId, d.Amount, false, SkillId: d.SkillId), m.Find(d.PlayerId)?.Blows ?? (IReadOnlyList<DamageEvent>)Array.Empty<DamageEvent>(), id => NameIn(m, id))
        ?? Loc("Details.Monster");

    private static string? NameIn(FightModel m, int id) => id == m.Boss?.TargetId ? m.Boss.Name : m.Stay.Names.GetValueOrDefault(id) is { Length: > 0 } name ? name : null;

    private static readonly Color Poison = Color.FromRgb(0x9B, 0xE1, 0x5D);

    /// <summary>The strongest hits (or heals, or blows) of a player, spread over the fight: at most three of a skill, none near another one, a death or a time out of sight.</summary>
    private static List<(double At, DamageEvent Hit)> StrongOnes(FightModel m, FightPlayer p, FightMode mode, int count = 6)
    {
        var picked = new List<(double At, DamageEvent Hit)>();
        var times = new Dictionary<int, int>();
        double apart = 0.09 * m.Seconds;
        List<(double At, DamageEvent Hit)> left = p.Events(mode).Where(e => e.SkillId > 0).OrderByDescending(e => e.Amount).Take(260).Select(e => ((e.Timestamp - m.Start).TotalSeconds, e))
            .Where(e => e.Item1 > 3 && e.Item1 < m.Seconds - 3 && !m.Gaps.Any(g => e.Item1 > g.Start - 3 && e.Item1 < g.End + 3) && !p.Deaths.Any(d => e.Item1 > d.At - 6 && e.Item1 < d.Until + 6) && EffectPicture(e.e.SkillId) is not null).ToList();
        while (left.Count > 0 && picked.Count < count)
        {
            var best = left.MaxBy(e => e.Hit.Amount / (1 + 1.1 * times.GetValueOrDefault(e.Hit.SkillId)));
            left.Remove(best);
            if (times.GetValueOrDefault(best.Hit.SkillId) < 3 && picked.All(o => Math.Abs(o.At - best.At) > apart))
            {
                picked.Add(best);
                times[best.Hit.SkillId] = times.GetValueOrDefault(best.Hit.SkillId) + 1;
            }
        }

        return picked;
    }

    private void RenderReplay(FightModel m)
    {
        bool playing = _filmTimer.IsEnabled;
        StopReplay();
        string key = $"{m.Stay.Number}/{m.Start.Ticks}";
        if (_film.Key != key)
        {
            (_film, playing) = ((key, FirstMoment(m)), false);
        }

        if (_ways.Key != key)
        {
            _ways = (key, m.Extras is null ? null : _services.Replay(m.Stay, m.Boss, m.Extras));
        }

        FightMode mode = _last.Mode;
        double room = FightRoom, wide = room - FilmLeft - FilmRight;
        int seen = Math.Min(Math.Max(5, m.Players.Count), 5 + (int)Math.Max(0, (UnderDoors - 751) / (PlayerLane + LaneGap)));
        double lanesHigh = seen * (PlayerLane + LaneGap), under = FilmTop + BossLane + LaneGap + 3, stage = under + lanesHigh, filmHigh = stage + ControlsHigh;
        double X(double t) => wide * t / m.Seconds;
        var axis = new FightAxis(m, null, wide);
        Canvas film = new() { Width = room, Height = stage, Background = Brushes.Transparent, ClipToBounds = true };
        void Add(UIElement part, double x, double y)
        {
            Canvas.SetLeft(part, x);
            Canvas.SetTop(part, y);
            film.Children.Add(part);
        }

        // ---- the boss: his life, what he did, when he was staggered
        List<(double At, double Length, string Name)> attacks = AttacksOf(m);
        double step = axis.Step;
        Add(new Drawn(wide, stage - LaneGap, (dc, d) =>
        {
            var line = new Pen(Solid(ThemeManager.Mix(FightAxis.Lane, Tone("Brush.Border"), 0.75)), 1);
            for (double t = 0; t < m.Seconds - 8; t += step)
            {
                double x = Math.Round(X(t)) + 0.5;
                dc.DrawLine(line, new Point(x, FilmTop - 6), new Point(x, stage));
                if (t == 0 || Math.Abs(X(t) - X(_film.At)) > 46)
                {
                    d.Write(dc, Clock(t), 12.5, Tone("Brush.TextMuted"), new Point(x + 5.5, 4));
                }
            }

            dc.DrawRoundedRectangle(Solid(Night), null, new Rect(0, FilmTop, wide, BossLane), 8, 8); // dark in every design: the picture and the light words stand on it
        }), FilmLeft, 0);
        var labels = (Drawn)film.Children[0];
        Grid head = Columns(46, 10, -1);
        (head.Width, head.Height) = (FilmLeft - 16, BossLane);
        FrameworkElement medal = Face(m, m.Boss!.TargetId, 46);
        Put(head, medal, 0);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Fitted(Text(ShownNames.BossShort(m.Boss.Name), "Brush.Text", 15, true)) } };
        if (FightRecords.HitPointsOf(m.Boss) is > 0 and long hp)
        {
            names.Children.Add(new Fitted(Text(Say("Fights.Film.Life", Short(hp)), "Brush.TextSubtle", 12.5)));
        }

        Put(head, names, 2);
        Add(head, 12, FilmTop);
        if (m.Life.Count > 1)
        {
            Add(LifePicture(m, wide, BossLane), FilmLeft, FilmTop);
        }

        Add(new Drawn(wide, BossLane, (dc, d) =>
        {
            foreach (double t in m.Staggers)
            {
                dc.DrawRectangle(Solid(Clear(Gold, 0.18)), null, new Rect(X(t), 0, X(Math.Min(FightModel.StaggerSeconds, Math.Max(0.2, m.Seconds - t))), BossLane));
            }

            double end = -999;
            foreach ((double at, double length, string name) in attacks)
            {
                dc.DrawRectangle(Solid(Clear(Poison, 0.2)), null, new Rect(X(at), 0, Math.Max(3, X(length)), BossLane));
                double stop = X(at + length), room1 = name.Length * 6.9;
                if (stop - room1 - 6 > end && stop - room1 > 0)
                {
                    d.Write(dc, name, 12.5, Color.FromRgb(0xD5, 0xF5, 0xB4), new Point(stop - 5, 4), 1, false);
                    end = stop;
                }
            }

            double free = -999;
            foreach (double t in m.Staggers)
            {
                string word = Loc("Replay.Staggered");
                double w = 14 + 6.7 * word.Length + (word.Any(c => c > 0x2E80) ? 5.5 * word.Length : 0), x = Math.Min(X(t) + 4, wide - w - 4);
                if (x > free)
                {
                    dc.DrawRoundedRectangle(Solid(Gold), null, new Rect(x, BossLane - 22, w, 18), 5, 5);
                    d.Write(dc, word, 12, Color.FromRgb(0x2A, 0x1C, 0x04), new Point(x + w / 2, BossLane - 21), 0.5, false);
                    free = x + w + 3;
                }
            }
        }) { IsHitTestVisible = false }, FilmLeft, FilmTop);
        TextBlock length1 = Number(Clock(m.Seconds), 27, "Brush.Text"), result = Text(Loc(m.Boss.Killed ? "Sessions.Boss.Killed" : "Sessions.Boss.NotKilled"), "Brush.Text", 13, true);
        (result.Text, result.Foreground, result.Margin) = (char.ToUpper(result.Text[0], TimeText.Words) + result.Text[1..], Solid(m.Boss.Killed ? Good : Bad), new Thickness(5, 0, 0, 0));
        Add(new Border { Width = FilmRight - 14, Height = BossLane, Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { length1, new Fitted2(new StackPanel { Orientation = Orientation.Horizontal, Children = { InkIcon(m.Boss.Killed ? "check" : "close", 14, m.Boss.Killed ? Good : Bad, 3), result } }) { HorizontalAlignment = HorizontalAlignment.Left } } } }, FilmLeft + wide + 11, FilmTop);

        // ---- one lane per player
        IReadOnlyList<FightPlayer> players = m.Ranked(mode);
        Dictionary<FightPlayer, double[]> courses = players.ToDictionary(p => p, p => m.Course(p, 5, 1, mode));
        double most = Math.Max(1, courses.Values.Max(c => c.Max()));
        var lanes = new StackPanel();
        foreach (FightPlayer p in players)
        {
            Color ink = OfClass(p.ClassName);
            Grid row = Columns(FilmLeft, wide, FilmRight);
            (row.Height, row.Margin) = (PlayerLane, new Thickness(0, 0, 0, LaneGap));
            Grid who = Columns(34, 9, -1);
            who.Margin = new Thickness(12, 0, 6, 0);
            Put(who, Emblem(p.ClassName, 34), 0);
            Put(who, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { NameLine(p, 14.5), Text(ClassWord(p.ClassName), "Brush.TextSubtle", 12) } }, 2);
            Put(row, who, 0);
            double[] course = courses[p];
            List<(double At, DamageEvent Hit)> strong = StrongOnes(m, p, mode);
            Put(row, new Drawn(wide, PlayerLane, (dc, _) =>
            {
                Color ground = p.IsYou ? ThemeManager.Mix(FightAxis.Lane, Gold, 0.09) : ThemeManager.Mix(FightAxis.Lane, Tone("Brush.Panel"), 0.45);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, wide, PlayerLane), 7, 7));
                dc.DrawRectangle(Solid(ground), null, new Rect(0, 0, wide, PlayerLane));
                foreach (double t in m.Staggers)
                {
                    dc.DrawRectangle(Solid(Clear(Gold, 0.13)), null, new Rect(X(t), 0, X(Math.Min(FightModel.StaggerSeconds, Math.Max(0.2, m.Seconds - t))), PlayerLane));
                }

                FightAxis.Curve(dc, course.Take((int)m.Seconds + 1).Select((v, i) => new Point(X(i), PlayerLane - 1 - (PlayerLane - 8) * v / most)).ToList(), PlayerLane, ink, 1.8);
                foreach ((double at, DamageEvent hit) in strong)
                {
                    var place = new Rect(X(at) - 13, 4, 26, 26);
                    dc.DrawRoundedRectangle(Solid(Night), null, new Rect(place.X - 1, 3, 28, 28), 7, 7);
                    if (OverlayPictures.Load(EffectPicture(hit.SkillId)) is { } picture)
                    {
                        dc.PushClip(new RectangleGeometry(place, 6, 6));
                        dc.DrawImage(picture, place);
                        dc.Pop();
                    }
                }

                foreach (FightDeath death in p.Deaths)
                {
                    dc.DrawRectangle(Solid(Clear(Bad, 0.3)), null, new Rect(X(death.At), 0, Math.Max(1, X(death.Until - death.At)), PlayerLane));
                    double x = Math.Clamp(X(death.At), 14, wide - 14);
                    dc.DrawEllipse(Solid(Bad), null, new Point(x, PlayerLane / 2), 13, 13);
                    Path skull = InkIcon("skull", 18, Color.FromRgb(0x2B, 0x0B, 0x07), 2);
                    dc.PushTransform(new MatrixTransform(0.75, 0, 0, 0.75, x - 9, PlayerLane / 2 - 9));
                    dc.DrawGeometry(null, new Pen(skull.Stroke, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, skull.Data);
                    dc.Pop();
                }

                dc.Pop();
            }), 1);
            TextBlock amount = Number(Short(p.Amount(mode)), 16, p.IsYou ? "Brush.Accent" : "Brush.Text"), per = Text(PerSecondName(mode) + " ", "Brush.TextSubtle", 12), rate = Number(RateOf(p, mode), 12.5, "Brush.Text");
            Put(row, new StackPanel { Margin = new Thickness(11, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { new Fitted(amount), new Fitted2(new StackPanel { Orientation = Orientation.Horizontal, Children = { per, rate } }) { HorizontalAlignment = HorizontalAlignment.Left } } }, 2);
            lanes.Children.Add(row);
        }

        var list = new QuietScroll(lanes) { Width = room, Height = lanesHigh, Padding = new Thickness(0) };
        Add(list, 0, under);

        // ---- out of sight: hatched over everything
        foreach ((double from, double to) in m.Gaps)
        {
            double w = X(to - from), h = BossLane + LaneGap + 3 + Math.Min(seen, players.Count) * (PlayerLane + LaneGap) - LaneGap;
            var far = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(8), Background = FightAxis.Far, IsHitTestVisible = false };
            if (w > 170)
            {
                TextBlock first = Text(Loc("Fights.OutOfSight"), "Brush.TextSubtle", 15, true), second = Text(Loc("Fights.Film.TooFar"), "Brush.TextMuted", 13);
                first.HorizontalAlignment = second.HorizontalAlignment = HorizontalAlignment.Center;
                far.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Fitted(first), new Fitted(second) } };
            }

            Add(far, FilmLeft + X(from), FilmTop);
        }

        // ---- the needle
        double bottom = under + Math.Min(seen, players.Count) * (PlayerLane + LaneGap) - LaneGap;
        var stroke = new Border { Width = 2, Height = bottom - FilmTop + 2, Background = Solid(OnPicture), IsHitTestVisible = false };
        var dot = new Ellipse { Width = 13, Height = 13, Fill = Solid(OnPicture), Stroke = Solid(Night), StrokeThickness = 2, IsHitTestVisible = false };
        TextBlock lifeWords = White("", 13, true), nowWords = Number("", 14.5, "Brush.Text");
        nowWords.Foreground = Solid(Night);
        (nowWords.HorizontalAlignment, nowWords.Margin, lifeWords.Margin) = (HorizontalAlignment.Center, new Thickness(0, 2, 0, 0), new Thickness(9, 2, 9, 3));
        var lifeChip = new Border { CornerRadius = new CornerRadius(6), Background = Solid(Color.FromArgb(0xE8, Night.R, Night.G, Night.B)), Child = lifeWords, IsHitTestVisible = false };
        var nowChip = new Border { Width = 46, Height = 22, CornerRadius = new CornerRadius(6), Background = Solid(OnPicture), Child = nowWords, IsHitTestVisible = false };
        foreach (UIElement part in new UIElement[] { stroke, dot, lifeChip, nowChip })
        {
            film.Children.Add(part);
        }

        // ---- the map and the list
        List<FightEvent> events = EventsOf(m);
        TextBlock mapTime = Text("", "Brush.TextSubtle", 13), missing = Text("", "Brush.TextMuted", 12.5);
        FightMap? map = null;
        Border mapCard = MapCard(m, mapTime, missing, made => map = made);
        var eventRows = new StackPanel();
        var grounds = new List<Border>();
        Action<double> go = null!;
        foreach (FightEvent e in events)
        {
            Grid line = Columns(48, 28, 0, 12, -1);
            TextBlock when = Number(Clock(e.At), 14, "Brush.TextSubtle"), what = Text(e.What, "Brush.Text", 13.5, true), more = Text(e.More, "Brush.TextSubtle", 12.5);
            (when.VerticalAlignment, when.Margin) = (VerticalAlignment.Center, new Thickness(0, 3, 0, 0));
            (more.HorizontalAlignment, more.TextTrimming) = (HorizontalAlignment.Right, TextTrimming.CharacterEllipsis);
            (what.MaxWidth, what.TextTrimming, what.ToolTip) = (room - MapWide - PartGap - 48 - 28 - 70, TextTrimming.CharacterEllipsis, e.More.Length > 0 ? $"{e.What}\n{e.More}" : null);
            Path sign = InkIcon(e.Icon, 17, e.Ink, 2);
            sign.HorizontalAlignment = HorizontalAlignment.Left;
            Put(line, when, 0);
            Put(line, sign, 1);
            Put(line, what, 2);
            Put(line, more, 4);
            var ground = new Border { Height = EventHigh, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 0, 10, 0), Background = Brushes.Transparent, Child = line };
            var button = new PlainButton(ground, e.What, () => go(e.At));
            button.MouseEnter += (_, _) => ground.BorderBrush = Solid(Clear(Tone("Brush.Text"), 0.25));
            button.MouseLeave += (_, _) => ground.BorderBrush = null;
            ground.BorderThickness = new Thickness(1);
            grounds.Add(ground);
            eventRows.Children.Add(button);
        }

        var eventList = new QuietScroll(eventRows, 6);
        var eventParts = new DockPanel();
        TextBlock eventTitle = Text(Loc("Fights.Events.Title"), "Brush.Text", 15.5, true);
        eventTitle.Margin = new Thickness(8, 0, 0, 7);
        DockPanel.SetDock(eventTitle, Dock.Top);
        eventParts.Children.Add(eventTitle);
        eventParts.Children.Add(eventList);
        Border eventCard = Card(eventParts, new Thickness(8, 11, 8, 8));

        // ---- the controls
        Path playSign = Icon("play", 19, "Brush.OnAccent", 2);
        var playRound = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Child = playSign };
        playRound.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        void ShowPlaying()
        {
            bool on = _filmTimer.IsEnabled;
            Path sign = Icon(on ? "pause" : "play", 19, "Brush.OnAccent", on ? 2.8 : 2);
            sign.Margin = new Thickness(on ? 0 : 2, 0, 0, 0);
            playRound.Child = sign;
            playRound.ToolTip = Loc(on ? "Fights.Film.Pause" : "Fights.Film.Play");
        }

        void Play(bool on)
        {
            if (on)
            {
                if (_film.At >= m.Seconds - 0.05)
                {
                    go(0);
                }

                _filmLast = DateTime.UtcNow;
                _filmTimer.Start();
            }
            else
            {
                _filmTimer.Stop();
            }

            ShowPlaying();
        }

        int marked = -1;
        double labelled = double.NaN;
        go = at =>
        {
            at = Math.Clamp(at, 0, m.Seconds);
            _film = (key, at);
            double x = FilmLeft + X(at);
            Canvas.SetLeft(stroke, x - 1);
            Canvas.SetTop(stroke, FilmTop - 2);
            nowWords.Text = Clock(at);
            Canvas.SetLeft(nowChip, Math.Clamp(x - 23, 4, room - 50));
            Canvas.SetTop(nowChip, 2);
            if (m.LifeAt(at) is { } life)
            {
                double y = FilmTop + 4 + (BossLane - 4) * (1 - life / 100);
                Canvas.SetLeft(dot, x - 6.5);
                Canvas.SetTop(dot, y - 6.5);
                lifeWords.Text = Say("Fights.Film.Life", Percent(life));
                lifeChip.Measure(new Size(300, 60));
                Canvas.SetLeft(lifeChip, x + 11 + lifeChip.DesiredSize.Width < FilmLeft + wide ? x + 11 : x - 11 - lifeChip.DesiredSize.Width);
                Canvas.SetTop(lifeChip, Math.Clamp(y - 27, FilmTop + 2, FilmTop + BossLane - 48));
            }
            else
            {
                dot.Visibility = lifeChip.Visibility = Visibility.Collapsed;
            }

            // the labels of the axis give way to the needle: drawn again only when that changes
            double near = Math.Round(X(at) / 6);
            if (near != labelled)
            {
                labelled = near;
                labels.InvalidateVisual();
            }

            string time = Say("Fights.Map.At", Clock(at));
            if (mapTime.Text != time)
            {
                mapTime.Text = time;
                List<string> away = _ways.Data is { } data && map is not null ? m.Players.Where(p => !FightMap.IsPlaced(data, p.Name, at)).Select(p => ShownNames.Player(p.Name)).ToList() : new();
                bool guessed = away.Count == 0 && map is not null && _ways.Data!.Entities.Any(e => e.EstimatedAt(m.Start, at));
                string own = Loc("Replay.OwnEstimated");
                missing.Text = away.Count > 0 ? Say("Fights.Map.Missing", string.Join(", ", away)) : guessed ? char.ToUpper(own[0], TimeText.Words) + own[1..] : "";
                missing.ToolTip = away.Count > 0 ? missing.Text : null;
            }

            if (map is not null)
            {
                map.Time = at;
            }

            int current = events.FindLastIndex(e => e.At <= at + 0.05);
            if (current != marked)
            {
                if (marked >= 0)
                {
                    grounds[marked].Background = Brushes.Transparent;
                }

                marked = current;
                if (current >= 0)
                {
                    grounds[current].Background = Solid(ThemeManager.Mix(Tone("Brush.Panel"), events[current].Ink, 0.22));
                    double top = current * EventHigh, seenHigh = eventList.ViewportHeight;
                    if (seenHigh > 0 && (top < eventList.VerticalOffset || top + EventHigh > eventList.VerticalOffset + seenHigh))
                    {
                        eventList.ScrollToVerticalOffset(Math.Max(0, top - seenHigh / 2));
                    }
                }
            }
        };
        _filmGo = go;
        _filmPlay = () => Play(!_filmTimer.IsEnabled);
        _filmTick = (_, _) =>
        {
            DateTime now = DateTime.UtcNow;
            double next = _film.At + (now - _filmLast).TotalSeconds * _filmSpeed;
            _filmLast = now;
            go(next);
            if (next >= m.Seconds)
            {
                Play(false);
            }
        };
        _filmTimer.Tick += _filmTick;

        Grid controls = Columns(0, 0, 0, 16, 0, 18, -1, 12, 0);
        (controls.Height, controls.Margin) = (ControlsHigh, new Thickness(12, 0, 12, 0));
        PlainButton back = Button("back", null, Loc("Fights.Film.Back"), () => go(_film.At - 5)), ahead = Button("next", null, Loc("Fights.Film.Ahead"), () => go(_film.At + 5));
        (back.ToolTip, ahead.ToolTip) = (Loc("Fights.Film.Back"), Loc("Fights.Film.Ahead"));
        Put(controls, back, 0);
        Put(controls, new PlainButton(playRound, Loc("Fights.Film.Play"), () => Play(!_filmTimer.IsEnabled)) { Margin = new Thickness(7, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center }, 1);
        Put(controls, ahead, 2);
        var speeds = new Border { VerticalAlignment = VerticalAlignment.Center };
        void ShowSpeeds() => speeds.Child = Choice(new[] { (0.5, "½×"), (1.0, "1×"), (2.0, "2×"), (4.0, "4×") }.Select(s => ((string?)null, s.Item2, s.Item1 == _filmSpeed, (Action)(() =>
        {
            _filmSpeed = s.Item1;
            ShowSpeeds();
        }))), 27, 13, false, 11);
        ShowSpeeds();
        Put(controls, speeds, 4);
        var jumps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        TextBlock jump = Text(Loc("Fights.Film.JumpTo"), "Brush.TextSubtle", 13);
        jump.Margin = new Thickness(0, 0, 4, 1);
        jumps.Children.Add(jump);
        void Jump(string icon, string words, List<double> to)
        {
            PlainButton button = Button(icon, words, words, () => go(to.Any(t => t > _film.At + 0.2) ? to.First(t => t > _film.At + 0.2) : to[0])); // the next one, after the last the first again
            (button.IsEnabled, button.Margin) = (to.Count > 0, new Thickness(8, 0, 0, 0));
            jumps.Children.Add(button);
        }

        Jump("skull", Loc("Fights.Film.Death"), m.Deaths.Select(d => d.At).ToList());
        Jump("spark", Loc("Fights.Film.Stagger"), m.Staggers.ToList());
        Jump("bolt", Loc("Fights.Film.Strongest"), m.Players.Where(p => p.Strongest is not null).OrderByDescending(p => p.Strongest!.Value.Amount).Take(1).Select(p => (p.Strongest!.Value.Timestamp - m.Start).TotalSeconds).ToList());
        Put(controls, new Fitted2(jumps) { HorizontalAlignment = HorizontalAlignment.Left }, 6);
        Put(controls, Choice(new[] { (FightMode.Damage, Loc("Main.ModeDamage")), (FightMode.Heal, Loc("Main.ModeHeal")), (FightMode.Taken, Loc("Fights.Taken")) }.Select(x => ((string?)null, x.Item2, x.Item1 == mode, (Action)(() =>
        {
            _last.Mode = x.Item1;
            RenderReplay(m);
        }))), 29, 13), 8);

        // ---- a press or a drag on the film moves the needle
        bool dragging = false;
        void To(MouseEventArgs e) => go((e.GetPosition(film).X - FilmLeft) / wide * m.Seconds);
        film.MouseLeftButtonDown += (_, e) =>
        {
            double x = e.GetPosition(film).X;
            if (x >= FilmLeft - 4 && x <= FilmLeft + wide + 4)
            {
                dragging = film.CaptureMouse();
                To(e);
            }
        };
        film.MouseMove += (_, e) =>
        {
            if (dragging)
            {
                To(e);
            }
        };
        film.MouseLeftButtonUp += (_, _) => film.ReleaseMouseCapture();
        film.LostMouseCapture += (_, _) => dragging = false;

        Border filmCard = Card(new StackPanel { Children = { film, controls } }, new Thickness(0));
        (filmCard.Height, filmCard.ClipToBounds) = (filmHigh, true);
        double low = Math.Max(MapHigh, UnderDoors - filmHigh - PartGap);
        Grid lower = Columns(MapWide, PartGap, -1);
        (lower.Height, lower.Margin) = (low, new Thickness(0, PartGap, 0, 0));
        Put(lower, mapCard, 0);
        Put(lower, eventCard, 2);
        _replayPlace.Child = new StackPanel { Children = { filmCard, lower } };
        go(_film.At);
        ShowPlaying();
        if (playing)
        {
            Play(true);
        }
    }

    /// <summary>The map with its buttons; where the ways are missing, why, and how to get them.</summary>
    private Border MapCard(FightModel m, TextBlock time, TextBlock missing, Action<FightMap?> made)
    {
        TextBlock title = Text(Loc("Fights.Map.Title"), "Brush.Text", 15.5, true), note = Text("", "Brush.TextMuted", 12.5);
        var head = new StackPanel { Margin = new Thickness(16, 11, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, MaxWidth = MapWide - 32, IsHitTestVisible = false, Children = { title, time } };
        (missing.HorizontalAlignment, missing.VerticalAlignment, missing.Margin, missing.TextTrimming) = (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(62, 0, 60, 8), TextTrimming.CharacterEllipsis);
        (note.HorizontalAlignment, note.VerticalAlignment, note.Margin, note.TextWrapping, note.MaxWidth) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 13, 14, 0), TextWrapping.Wrap, 250);
        ReplayData? data = _ways.Data;
        async void LoadOthers(PlainButton button)
        {
            if (_ways.Data?.Lookup is not { } lookup)
            {
                return;
            }

            string key = _ways.Key;
            button.IsEnabled = false;
            note.Text = Loc("Replay.Loading");
            IReadOnlyList<Upload.ServerReplayTrack> fetched = await Upload.UploadClient.GetReplayAsync(lookup.ServerFingerprint, lookup.BossNpcId, lookup.StartedAtUtc);
            if (_stopped || _ways.Key != key)
            {
                return;
            }

            button.IsEnabled = true;
            note.Text = fetched.Count == 0 ? Loc("Replay.NoOthers") : string.Format(Loc("Replay.LoadedOthers"), fetched.Count);
            ReplayData merged = ReplayMerge.Apply(_ways.Data!, fetched);
            if (!ReferenceEquals(merged, _ways.Data))
            {
                _ways = (key, merged);
                if (_view == Seen.Replay && ReferenceEquals(_model, m))
                {
                    RenderReplay(m);
                }
            }
        }

        bool ask = data?.Lookup is not null && PrivacyConsent.CanUpload;
        var body = new Grid();
        if (data is null || FightMap.Ways(data) < Math.Min(3, m.Players.Count))
        {
            made(null);
            var empty = (StackPanel)Empty("users", Loc("Fights.Map.None"), Loc(m.Extras is null ? "Fights.OnlyHits" : "Fights.Map.NoneWhy"));
            empty.Margin = new Thickness(40, 20, 40, 0);
            if (ask)
            {
                PlainButton load = null!;
                load = Button("down", Loc("Replay.LoadOthers"), Loc("Replay.LoadOthers"), () => LoadOthers(load));
                (load.ToolTip, load.HorizontalAlignment, load.Margin) = (Loc("Replay.LoadOthers.Tip"), HorizontalAlignment.Center, new Thickness(0, 14, 0, 0));
                empty.Children.Add(load);
            }

            body.Children.Add(empty);
        }
        else
        {
            var map = new FightMap { FreeLeft = 92, Time = _film.At };
            map.Show(data);
            made(map);
            body.Children.Add(map);
            var buttons = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 0, 10) };
            void Add(string icon, string tip, Action<PlainButton> click)
            {
                PlainButton button = null!;
                button = Button(icon, null, tip, () => click(button), 34, 13, 17);
                (button.ToolTip, button.Margin) = (tip, new Thickness(0, 5, 0, 0));
                buttons.Children.Add(button);
            }

            if (ask)
            {
                Add("down", $"{Loc("Replay.LoadOthers")}\n{Loc("Replay.LoadOthers.Tip")}", LoadOthers);
            }

            Add("zoom", Loc("Fights.Map.Fit"), _ => map.Fit());
            Add("users", Loc("Fights.Map.Names"), _ => map.ShowNames = !map.ShowNames);
            Add("pop", Loc("Fights.Map.Window"), _ =>
            {
                var window = new FightReplayWindow(data);
                window.ShowAt(_film.At);
                window.Show();
            });
            body.Children.Add(buttons);
            body.Children.Add(missing);
        }

        body.Children.Add(head);
        body.Children.Add(note);
        Border card = Card(new RoundedBox { CornerRadius = new CornerRadius(CardRadius), Child = body }, new Thickness(0));
        return card;
    }

    /// <summary>Space plays, the arrow keys go five seconds; false for any other key.</summary>
    private bool FilmKey(Key key)
    {
        if (_view != Seen.Replay || _filmGo is null || Keyboard.FocusedElement is TextBox)
        {
            return false;
        }

        switch (key)
        {
            case Key.Space:
                _filmPlay!();
                return true;
            case Key.Left:
                _filmGo(_film.At - 5);
                return true;
            case Key.Right:
                _filmGo(_film.At + 5);
                return true;
            default:
                return false;
        }
    }
}

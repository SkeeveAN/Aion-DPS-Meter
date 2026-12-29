using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The chosen fight: its head, the two doors, the cards of the players and the card with the tabs. A whole run has its fights where a fight has the two doors.</summary>
internal sealed partial class FightsPage
{
    private const double BannerHigh = 188, DoorHigh = 56, CardHigh = 166, PartGap = 10, CardWide = 207, SmallCardHigh = 78, LeastTab = 574;

    private readonly Border _bannerPlace = new() { Height = BannerHigh, Margin = new Thickness(0, 0, 0, PartGap) }, _doorPlace = new() { Margin = new Thickness(0, 0, 0, PartGap) },
        _cardPlace = new() { Margin = new Thickness(0, 0, 0, PartGap) }, _tabPlace = new(), _replayPlace = new();
    private readonly Grid _fightParts = new();
    private FightModel? _model;
    private (int Events, int Named) _modelFrom;
    private FightPlayer? _who;

    private static readonly Color OnPicture = Color.FromRgb(0xF2, 0xF5, 0xF7), OnPictureSoft = Color.FromRgb(0xC6, 0xD6, 0xE1), Night = Color.FromRgb(0x0A, 0x13, 0x1B);

    /// <summary>The height under the head and the doors; in a lower window the whole part scrolls, nothing gets smaller.</summary>
    private double UnderDoors => Math.Max(FightHeight, ActualHeight) - BannerHigh - DoorHigh - 2 * PartGap;

    private FightModel ModelOf(SessionInfo stay, DateTime? at)
    {
        (int, int) from = (stay.Data.Events.Count, stay.Names.Count);
        BossAttempt? fight = at is null ? null : RowOf(stay).Fights.MinBy(f => Math.Abs((f.Start - at.Value).TotalSeconds));
        if (_model is null || !ReferenceEquals(_model.Stay, stay) || _model.Boss?.Start != fight?.Start || _modelFrom != from)
        {
            if (stay.IsOpen)
            {
                _recorder.CaptureHp(stay);
                _recorder.CaptureProfiles(stay);
            }

            _model = new FightModel(stay, fight, stay.Extras ?? _services.Extras(stay), _services.Deaths(stay), OwnIdOf(stay));
            _modelFrom = from;
        }

        return _model;
    }

    private void RenderFight()
    {
        if (_stay is null)
        {
            return;
        }

        FightModel m = ModelOf(_stay, _fightAt);
        _who = m.Find(_last.Who) ?? (_last.Who.Length == 0 ? m.You : null) ?? m.You ?? m.Players.FirstOrDefault();
        if (_fightParts.Children.Count == 0)
        {
            foreach (Border part in new[] { _bannerPlace, _doorPlace, _cardPlace, _tabPlace, _replayPlace })
            {
                _fightParts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                SetRow(part, _fightParts.RowDefinitions.Count - 1);
                _fightParts.Children.Add(part);
            }
        }

        _fightParts.Width = FightRoom;
        _right.Content = _fightParts;
        _bannerPlace.Child = Banner(m);
        _doorPlace.Child = m.IsRun ? RunDoors(m) : Doors(m);
        bool replay = _view == Seen.Replay && !m.IsRun;
        _cardPlace.Visibility = _tabPlace.Visibility = replay ? Visibility.Collapsed : Visibility.Visible;
        _replayPlace.Visibility = replay ? Visibility.Visible : Visibility.Collapsed;
        if (replay)
        {
            RenderReplay(m);
        }
        else
        {
            StopReplay();
            _replayPlace.Child = null;
            RenderCards(m);
            RenderTab(m);
        }
    }

    /// <summary>The running stay has grown: its numbers are drawn again, the place in a list stays.</summary>
    private void RefreshFight()
    {
        if (_view != Seen.Replay)
        {
            RenderFight();
        }
    }

    private void StopFight()
    {
        StopReplay();
        _model = null;
    }

    private void ShowPlayer(FightPlayer player)
    {
        // the own character is remembered as "me", so a fight on another character shows that one
        _last.Who = player.IsYou ? "" : player.Name;
        _who = player;
        RenderCards(_model!);
        RenderTab(_model!);
    }

    private void ShowTab(string tab)
    {
        _last.Tab = tab;
        RenderTab(_model!);
    }

    // ---------------------------------------------------------------- the head

    private static TextBlock White(string words, double size, bool bold = false, Color? ink = null)
    {
        TextBlock text = Text(words, "Brush.Text", size, bold);
        text.Foreground = Solid(ink ?? OnPicture);
        return text;
    }

    private static TextBlock WhiteNumber(string words, double size)
    {
        TextBlock text = Number(words, size, "Brush.Text");
        text.Foreground = Solid(OnPicture);
        return text;
    }

    private static Brush Gradient(Point from, Point to, params (Color Color, double At)[] stops) =>
        Fixed(new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(s.Color, s.At))), from, to));

    private static Brush Sideways(params (Color Color, double At)[] stops) => Gradient(new Point(0, 0), new Point(1, 0), stops);

    private FrameworkElement Banner(FightModel m)
    {
        SessionInfo stay = m.Stay;
        double width = FightRoom;
        var scene = new Grid { ClipToBounds = true, Background = Solid(Night) };
        if (Aion2Artwork.InstanceBannerPath(Aion2Zones.NameOf(stay.ZoneId, "en")) is { } path && OverlayPictures.Load(path) is { } art)
        {
            var back = new Border { Background = Fixed(new ImageBrush(art) { Stretch = Stretch.UniformToFill }), Opacity = m.IsRun ? 1 : 0.75 };
            RenderOptions.SetBitmapScalingMode(back, BitmapScalingMode.HighQuality);
            scene.Children.Add(back);
        }

        if (m.Boss is { } boss && BossCut(boss.Name, 594, BannerHigh, 1) is { } hero)
        {
            var picture = new Border
            {
                Width = 594, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, -22, 0), Background = hero,
                OpacityMask = Sideways((Color.FromArgb(0, 0, 0, 0), 0), (Color.FromArgb(0x88, 0, 0, 0), 0.22), (Colors.Black, 0.42), (Colors.Black, 0.8), (Color.FromArgb(0, 0, 0, 0), 1)),
            };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            scene.Children.Add(picture);
        }

        scene.Children.Add(new Border { Background = Sideways((Clear(Night, 0.95), 0), (Clear(Night, 0.82), 0.34), (Clear(Night, 0.19), 0.62), (Clear(Night, 0.06), 1)) });
        scene.Children.Add(new Border { Background = Gradient(new Point(0, 1), new Point(0, 0), (Clear(Night, 0.69), 0), (Clear(Night, 0), 0.4)) });

        var place = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        string[] parts =
        {
            m.IsRun ? Loc(stay.Kind == SessionKind.Instance ? "Fights.WholeRun" : "Compare.WholeStay") : SessionLabels.NameOf(stay), DayShort(stay.Start),
            $"{Time(stay.Start)} – {(stay.End is { } end ? Time(end) : Loc("Sessions.Now"))}",
        };
        foreach (string part in parts.Take(1).Append(SessionLabels.DifficultyOf(stay)).Concat(parts.Skip(1)).Where(p => p.Length > 0))
        {
            if (place.Children.Count > 0)
            {
                place.Children.Add(new Ellipse { Width = 3, Height = 3, Fill = Solid(Color.FromRgb(0x7F, 0x97, 0xA7)), Margin = new Thickness(10, 2, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            place.Children.Add(White(part, 13.5, false, OnPictureSoft));
        }

        var words = new StackPanel { Margin = new Thickness(24, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        words.Children.Add(place);
        TextBlock name = White(m.Boss is null ? SessionLabels.NameOf(stay) : ShownNames.Boss(m.Boss.Name), 31, true);
        name.Margin = new Thickness(0, -2, 0, 0);
        words.Children.Add(new Fitted(name, 0.7) { MaxWidth = width - 200 });
        words.Children.Add(Outcome(m));
        words.Children.Add(new Fitted2(Facts(m)) { MaxWidth = width - 24 - 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 9, 0, 0) });
        scene.Children.Add(words);

        Color ground = Color.FromArgb(0xEE, 0x15, 0x28, 0x36);
        PlainButton Own(string? icon, string? text, string label, Action click, double height)
        {
            PlainButton button = Button(icon, text, label, click, height, 13, icon == "close" ? 15 : 16, ground);
            foreach (FrameworkElement part in ((StackPanel)((Border)button.Content).Child).Children)
            {
                if (part is Path sign)
                {
                    sign.Stroke = Solid(OnPicture);
                }
                else if (part is TextBlock line)
                {
                    line.Foreground = Solid(OnPicture);
                }
            }

            Border frame = (Border)button.Content;
            button.MouseEnter += (_, _) => frame.Background = Solid(Color.FromRgb(0x2B, 0x49, 0x5E));
            return button;
        }

        PlainButton close = Own("close", Loc("Fights.Close"), Loc("Fights.Close"), Close, 32);
        (close.HorizontalAlignment, close.VerticalAlignment, close.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 16, 16, 0));
        scene.Children.Add(close);
        PlainButton dots = null!;
        dots = Own("dots", null, Loc("Fights.More"), () => Menu(dots, StayLines(stay)), 34);
        dots.ToolTip = Loc("Fights.More");
        PlainButton keep = Own(stay.IsSaved ? "check" : "down", Loc(stay.IsSaved ? "Sessions.FilterSaved" : "Fights.Save"), Loc("Fights.Save"), () => Keep(stay), 34);
        keep.ToolTip = stay.IsSaved ? null : Loc("Fights.Save.Tip");
        keep.IsEnabled = !stay.IsOpen;
        PlainButton compare = Own("compare", NoDots("Sessions.Compare"), NoDots("Sessions.Compare"), () => _services.Compare(stay), 34);
        compare.ToolTip = Loc("Sessions.Compare.Tip");
        keep.Margin = dots.Margin = new Thickness(8, 0, 0, 0);
        scene.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 16, 16), Children = { compare, keep, dots },
        });
        return new RoundedBox { CornerRadius = new CornerRadius(14), Child = scene, ClipToBounds = true };
    }

    /// <summary>Beaten or not, how long it took and what that is worth.</summary>
    private FrameworkElement Outcome(FightModel m)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        FightRow row = RowOf(m.Stay);
        bool good, marked = true;
        string mark, first = "", second = "";
        bool gold = false;
        if (m.Boss is { } boss)
        {
            good = boss.Killed;
            mark = Loc(good ? "Sessions.Boss.Killed" : "Sessions.Boss.NotKilled");
            mark = char.ToUpper(mark[0], TimeText.Words) + mark[1..];
            FightRecord? best = _records.OfBoss(m.Stay.ZoneId, boss.Name, FightRecords.HitPointsOf(boss));
            string held = best is null ? "" : Say("Fights.Record.Held", Clock(best.Time.TotalSeconds), TimeText.DayAndTime(best.RunStart));
            if (!good)
            {
                first = m.LifeAt(m.Seconds) is { } left ? Say("Fights.LifeLeft", Percent(left)) : held;
                second = first == held ? "" : held;
            }
            else if (best is not null)
            {
                int behind = (int)Math.Round(m.Seconds) - (int)Math.Round(best.Time.TotalSeconds), wins = _records.CountOf(m.Stay.ZoneId, boss.Name, FightRecords.HitPointsOf(boss));
                gold = behind <= 0 && wins > 1;
                first = gold ? Loc("Fights.Record.This") : wins > 1 ? Say("Fights.Record.Behind", TimeText.Duration(TimeSpan.FromSeconds(behind))) : "";
                second = gold ? Say("Fights.Wins", wins) : wins > 1 ? held : "";
            }
        }
        else
        {
            int all = m.Stay.Kind == SessionKind.Instance ? Math.Max(row.Bosses.Count, _records.UsualBossesOf(m.Stay.ZoneId).Union(row.Bosses).Count()) : row.Bosses.Count;
            good = row.Beaten >= all;
            marked = row.Fights.Count > 0;
            mark = marked ? Say("Fights.OfBosses", row.Beaten, all) : "";
            if (!marked)
            {
                first = Loc("Fights.NoBoss");
            }
            else if (_records.RunsOf(m.Stay.ZoneId) > 1 && _records.OfRun(m.Stay.ZoneId) is { } best)
            {
                gold = IsBestRun(row);
                first = gold ? Loc("Fights.BestRun") : Say("Fights.Record.Run", Clock(best.Time.TotalSeconds));
                second = gold ? Say("Fights.CompleteRuns", _records.RunsOf(m.Stay.ZoneId)) : TimeText.DayAndTime(best.At);
            }
        }

        if (marked)
        {
            Color ink = good ? Color.FromRgb(0x06, 0x21, 0x0F) : Color.FromRgb(0x2B, 0x0B, 0x07);
            TextBlock word = White(mark, 15.5, true, ink);
            word.Margin = new Thickness(7, 0, 0, 1);
            line.Children.Add(new Border
            {
                Height = 33, CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 0, 14, 0), Margin = new Thickness(0, 0, 15, 0), Background = Solid(good ? Color.FromRgb(0x6F, 0xD6, 0x9B) : Color.FromRgb(0xFF, 0x75, 0x68)), VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { InkIcon(good ? "check" : "close", 19, ink, 3), word } },
            });
        }

        TextBlock time = WhiteNumber(Clock(m.IsRun ? m.Stay.Duration(DateTime.Now).TotalSeconds : m.Seconds), 40);
        (time.VerticalAlignment, time.LineHeight, time.LineStackingStrategy) = (VerticalAlignment.Center, 42, LineStackingStrategy.BlockLineHeight);
        line.Children.Add(time);
        var says = new StackPanel { Margin = new Thickness(15, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        if (first.Length > 0)
        {
            says.Children.Add(White(first, 14, gold, gold ? Color.FromRgb(0xFF, 0xBA, 0x42) : Color.FromRgb(0xD6, 0xE2, 0xEA)));
        }

        if (second.Length > 0)
        {
            says.Children.Add(White(second, 13, false, Color.FromRgb(0xA9, 0xBF, 0xCE)));
        }

        line.Children.Add(says);
        return line;
    }

    private FrameworkElement Facts(FightModel m)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        void Fact(string icon, string value, string what, Color? ink = null, object? tip = null)
        {
            TextBlock small = White(what, 12.5, false, Color.FromRgb(0xB4, 0xC7, 0xD4));
            small.Margin = new Thickness(0, -2, 0, 0);
            row.Children.Add(new Border
            {
                Background = Brushes.Transparent, Margin = new Thickness(row.Children.Count > 0 ? 26 : 0, 0, 0, 0), ToolTip = tip,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { InkIcon(icon, 20, ink ?? Color.FromRgb(0xFF, 0xBA, 0x42), 1.8), new StackPanel { Margin = new Thickness(10, 0, 0, 0), Children = { WhiteNumber(value, 19), small } } } },
            });
        }

        Color bad = Color.FromRgb(0xFF, 0x75, 0x68), warn = Color.FromRgb(0xFF, 0x9F, 0x5A);
        SessionAnalysis analysis = SessionAnalyzer.Analyze(m.Stay);
        string found = string.Join("\n", analysis.Findings.Select(f => $"{SessionLabels.IconOf(f.Level)}  {string.Format(Loc(f.Key), f.Args)}").DefaultIfEmpty(Loc("Sessions.Check.Nothing")));
        TextBlock findings = Text(found);
        (findings.TextWrapping, findings.MaxWidth) = (TextWrapping.Wrap, 560);
        if (m.Boss is { } boss)
        {
            if (FightRecords.HitPointsOf(boss) is > 0 and long hp)
            {
                Fact("heart", Short(hp), Loc("Fights.Fact.Life"));
            }

            Fact("bolt", Short(m.Damage / m.Seconds), Loc("Fights.Fact.Group"));
            Fact("skull", m.Deaths.Count.ToString(), Loc("Compare.Deaths"), null, DeathList(m));
            string rage = boss.Enrage is { } e
                ? string.Format(Loc(e.Exact ? e.Factor > 0 ? "Sessions.Boss.EnrageSeen" : "Sessions.Boss.EnrageSeenAt" : "Sessions.Boss.Enrage"), Clock(e.At.TotalSeconds), Part(e.Factor, 1))
                : Loc("Sessions.Boss.NoEnrage");
            Fact("flame", boss.Enrage is { } at ? Clock(at.At.TotalSeconds) : Loc("Fights.None"), Loc("Sessions.Col.Enrage"), boss.Enrage is null ? null : warn, $"{Loc("Sessions.Col.Enrage")}: {rage}");
            (FightCheckKind kind, double percent) = FightModel.CheckOf(boss);
            if (kind != FightCheckKind.None)
            {
                Fact("shield", Percent(percent), Loc(kind switch { FightCheckKind.TooMuch => "Fights.Fact.TooMuch", FightCheckKind.PartlySeen => "Fights.Fact.InSight", _ => "Fights.Fact.Counted" }),
                    kind == FightCheckKind.TooMuch ? bad : kind == FightCheckKind.PartlySeen ? warn : null, findings);
            }
        }
        else
        {
            FightRow line = RowOf(m.Stay);
            Fact("swords", Short(m.Damage), Loc("Fights.Fact.GroupDamage"));
            Fact("target", line.Fights.Count.ToString(), Loc("Best.Fought"));
            Fact("skull", m.Deaths.Count.ToString(), Loc("Compare.Deaths"), null, DeathTable(m));
            List<FightCheckKind> kinds = line.Fights.Select(f => FightModel.CheckOf(f).Kind).ToList();
            int much = kinds.Count(k => k == FightCheckKind.TooMuch), partly = kinds.Count(k => k == FightCheckKind.PartlySeen);
            if (much + partly > 0)
            {
                Fact("shield", (much > 0 ? much : partly).ToString(), Loc(much > 0 ? "Fights.Fact.RunTooMuch" : "Fights.Fact.RunPartly"), much > 0 ? bad : warn, findings);
            }
            else if (kinds.Any(k => k == FightCheckKind.Counted))
            {
                Fact("shield", Percent(line.Fights.Select(FightModel.CheckOf).Where(c => c.Kind == FightCheckKind.Counted).Average(c => c.Percent)), Loc("Fights.Fact.Counted"), null, findings);
            }
        }

        return row;
    }

    /// <summary>Who died when and by what, for the skull in the head of a fight.</summary>
    private static object DeathList(FightModel m) => m.Deaths.Count == 0
        ? Loc("Details.NoDeath")
        : string.Join("\n", m.Deaths.Take(25).Select(d => $"{Clock(d.At)}   {ShownNames.Player(m.Find(d.PlayerId)?.Name ?? "")}{(BlowName(d) is { Length: > 0 } by ? "   " + by : "")}"));

    private static string BlowName(FightDeath death) => death.SkillId > 0 ? Aion2SkillNames.DisplayOf(death.SkillId) : "";

    /// <summary>Who died how often at which boss, and in all: the skull in the head of a whole run.</summary>
    private FrameworkElement DeathTable(FightModel m)
    {
        IReadOnlyList<BossAttempt> fights = RowOf(m.Stay).Fights;
        List<FightPlayer> players = m.Players.Where(p => p.Deaths.Count > 0).OrderByDescending(p => p.Deaths.Count).Take(15).ToList();
        if (players.Count == 0 || fights.Count > 8)
        {
            return Text(players.Count == 0 ? Loc("Details.NoDeath") : string.Join("\n", players.Select(p => $"{p.Deaths.Count}   {ShownNames.Player(p.Name)}")));
        }

        Grid table = Columns(new double[] { 0 }.Concat(fights.Select(_ => 0.0)).Append(0).ToArray());
        void Cell(string words, int row, int column, bool strong)
        {
            while (table.RowDefinitions.Count <= row)
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            TextBlock cell = Text(words, strong ? "Brush.Text" : "Brush.TextSubtle", 13, strong);
            (cell.Margin, cell.HorizontalAlignment) = (new Thickness(column == 0 ? 0 : 16, 2, 0, 2), column == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right);
            SetRow(cell, row);
            Put(table, cell, column);
        }

        for (int i = 0; i < fights.Count; i++)
        {
            Cell(ShownNames.BossShort(fights[i].Name), 0, i + 1, false);
        }

        Cell(Loc("Details.Col.All"), 0, fights.Count + 1, false);
        for (int r = 0; r < players.Count; r++)
        {
            Cell(ShownNames.Player(players[r].Name), r + 1, 0, true);
            for (int i = 0; i < fights.Count; i++)
            {
                double from = (fights[i].Start - m.Start).TotalSeconds, to = (fights[i].End - m.Start).TotalSeconds;
                int count = players[r].Deaths.Count(d => d.At >= from && d.At <= to);
                Cell(count == 0 ? "–" : count.ToString(), r + 1, i + 1, count > 0);
            }

            Cell(players[r].Deaths.Count.ToString(), r + 1, fights.Count + 1, true);
        }

        return table;
    }

    // ---------------------------------------------------------------- the doors

    private PlainButton Door(FrameworkElement body, string name, bool chosen, Action click, Color? ground = null, Action<bool>? lit = null)
    {
        var box = new RoundedBox { Height = DoorHigh, CornerRadius = new CornerRadius(12), Child = body };
        var ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(chosen ? 2 : 1), IsHitTestVisible = false };
        void Show(bool over)
        {
            if (chosen)
            {
                (box.Background, ring.BorderBrush) = (Solid(Chosen), Solid(Gold));
                return;
            }

            box.Background = Solid(over ? Tone("Brush.ControlHover") : ground ?? Tone("Brush.Control"));
            ring.BorderBrush = Solid(Tone(over ? "Brush.CheckBorderHover" : "Brush.ControlHoverStrong"));
            lit?.Invoke(over);
        }

        Show(false);
        var door = new PlainButton(new Grid { Children = { box, ring } }, name, click);
        door.MouseEnter += (_, _) => Show(true);
        door.MouseLeave += (_, _) => Show(false);
        return door;
    }

    private FrameworkElement Doors(FightModel m)
    {
        bool replay = _view == Seen.Replay;
        PlainButton Make(string icon, string title, string small, bool chosen, FrameworkElement picture, Action click)
        {
            Grid line = Columns(0, -1, 0);
            Path sign = Icon(icon, icon == "play" ? 19 : 21, chosen ? "Brush.OnAccent" : "Brush.Accent", icon == "play" ? 2 : 1.7);
            sign.Margin = new Thickness(icon == "play" ? 2 : 0, 0, 0, 0);
            var round = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Margin = new Thickness(12, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center, Child = sign };
            void Fill(bool gold)
            {
                round.SetResourceReference(Border.BackgroundProperty, gold ? "Brush.Accent" : "Brush.ControlHover");
                sign.SetResourceReference(Shape.StrokeProperty, gold ? "Brush.OnAccent" : "Brush.Accent");
            }

            Fill(chosen);
            Put(line, round, 0);
            TextBlock name = Text(title, chosen ? "Brush.Accent" : "Brush.Text", 17.5, true), what = Text(small, "Brush.TextSubtle", 13);
            what.Margin = new Thickness(0, -2, 0, 0);
            Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 2), Children = { new Fitted(name), new Fitted(what) } }, 1);
            Put(line, picture, 2);
            return Door(line, title, chosen, click, null, Fill);
        }

        IReadOnlyList<FightPlayer> top = m.Players.Take(5).ToList();
        const double thick = 5.5;
        var bars = new StackPanel { Width = 150, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        foreach (FightPlayer p in top)
        {
            bars.Children.Add(new Border
            {
                Height = thick, CornerRadius = new CornerRadius(2.75), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(3, 150.0 * p.Damage / Math.Max(1, top[0].Damage)), Background = Solid(OfClass(p.ClassName)),
                Margin = new Thickness(0, bars.Children.Count > 0 ? 3 : 0, 0, 0),
            });
        }

        Grid doors = Columns(-1, PartGap, -1);
        Put(doors, Make("swords", Loc("Fights.Door.Report"), Loc("Fights.Door.Report.Sub"), !replay, bars, () => Look(Seen.Report)), 0);
        FrameworkElement film = m.Life.Count > 1 ? LifePicture(m, 236, DoorHigh) : new Grid { Width = 40 };
        Put(doors, Make("play", Loc("Hub.Replay"), Loc("Fights.Door.Replay.Sub"), replay, film, () => Look(Seen.Replay)), 2);
        return doors;
    }

    /// <summary>The boss's life over the fight: his picture is what he had left.</summary>
    private FrameworkElement LifePicture(FightModel m, double width, double height)
    {
        double top = height > 60 ? 4 : 7;
        var points = m.Life.Select(p => new Point(width * p.At / m.Seconds, top + (height - top) * (1 - p.Percent / 100))).ToList();
        Geometry Shape(bool closed)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(points[0], closed, closed);
                c.PolyLineTo(points.Skip(1).ToList(), true, true);
                if (closed)
                {
                    c.LineTo(new Point(width, height), false, false);
                    c.LineTo(new Point(0, height), false, false);
                }
            }

            g.Freeze();
            return g;
        }

        Geometry left = Shape(true), line = Shape(false);
        var picture = new Grid { Width = width, Height = height, Clip = left };
        if (Aion2Artwork.InstanceBannerPath(Aion2Zones.NameOf(m.Stay.ZoneId, "en")) is { } path && OverlayPictures.Load(path) is { } art)
        {
            picture.Children.Add(new Border { Background = Fixed(new ImageBrush(art) { Stretch = Stretch.UniformToFill }) });
        }
        else
        {
            picture.Children.Add(new Border { Background = Solid(ThemeManager.Mix(Steel, Night, 0.4)) });
        }

        double wide = Math.Min(width, height * 2.05);
        if (BossCut(m.Boss!.Name, wide, height, 0.67) is { } cut)
        {
            picture.Children.Add(new Border { Width = wide, HorizontalAlignment = HorizontalAlignment.Left, Background = cut, OpacityMask = Sideways((Colors.Black, 0), (Colors.Black, 0.6), (Color.FromArgb(0, 0, 0, 0), 1)) });
        }

        foreach (UIElement child in picture.Children)
        {
            RenderOptions.SetBitmapScalingMode(child, BitmapScalingMode.HighQuality);
        }

        // the glow under the line is a few wide, thin-coloured strokes: no blur has to be computed for it
        foreach ((double thick, double strength) in new[] { (height / 3.2, 0.16), (height / 5, 0.22), (height / 9, 0.3) })
        {
            picture.Children.Add(new Path { Data = line, Stroke = Solid(Clear(Color.FromRgb(0xFF, 0x4D, 0x3A), strength)), StrokeThickness = thick, StrokeLineJoin = PenLineJoin.Round });
        }

        return new Grid { Width = width, Height = height, IsHitTestVisible = false, Children = { picture, new Path { Data = line, Stroke = Solid(Color.FromRgb(0xFF, 0xB0, 0x9F)), StrokeThickness = height > 60 ? 2.4 : 1.6, StrokeLineJoin = PenLineJoin.Round } } };
    }

    /// <summary>The fights of a run: a click goes into one.</summary>
    private FrameworkElement RunDoors(FightModel m)
    {
        IReadOnlyList<BossAttempt> fights = RowOf(m.Stay).Fights;
        if (fights.Count == 0)
        {
            return new Border { Height = 0, Margin = new Thickness(0, -PartGap, 0, 0) };
        }

        const double least = 176;
        double room = FightRoom, each = (room - PartGap * (fights.Count - 1)) / fights.Count;
        bool scroll = each < least;
        each = scroll ? least : each;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (BossAttempt fight in fights)
        {
            List<BossAttempt> tries = fights.Where(f => f.Name == fight.Name).ToList();
            bool won = fight.Killed;
            Color ground = won ? Tone("Brush.Control") : Lost;
            double wide = each >= 230 ? 96 : 62;
            Grid line = Columns(wide, -1, 0, 0);
            Put(line, BossStrip(fight.Name, wide, DoorHigh, wide * 0.42 / 96, ground, !won, 0.5), 0);
            TextBlock small = Text(tries.Count > 1 ? Say("Fights.Try", tries.IndexOf(fight) + 1) : Loc("Fights.View"), "Brush.TextSubtle", 13);
            Put(line, new StackPanel { Margin = new Thickness(-14, 0, 6, 2), VerticalAlignment = VerticalAlignment.Center, Children = { new Fitted(Text(ShownNames.BossShort(fight.Name), "Brush.Text", 16, true)), small } }, 1);
            TextBlock time = Number(Clock(fight.Duration.TotalSeconds), 18, "Brush.Text");
            time.VerticalAlignment = VerticalAlignment.Center;
            Put(line, time, 2);
            Path arrow = Icon("next", 16, "Brush.TextMuted", 2.4);
            arrow.Margin = new Thickness(4, 0, 0, 0);
            Put(line, new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 9, 0), Children = { InkIcon(won ? "check" : "close", 16, won ? Good : Bad, 3), arrow } }, 3);
            PlainButton door = Door(line, ShownNames.Boss(fight.Name), false, () => Open(m.Stay, fight.Start, true), ground);
            (door.Width, door.Margin, door.ToolTip) = (each, new Thickness(row.Children.Count > 0 ? PartGap : 0, 0, 0, 0), ShownNames.Boss(fight.Name));
            row.Children.Add(door);
        }

        return scroll ? Sidewards(row) : row;
    }

    /// <summary>A row that is wider than its place: the wheel moves it sideways.</summary>
    private static ScrollViewer Sidewards(UIElement row)
    {
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = row, Focusable = false };
        scroll.PreviewMouseWheel += (_, e) =>
        {
            scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        return scroll;
    }

    // ---------------------------------------------------------------- the players

    private void RenderCards(FightModel m)
    {
        double room = FightRoom;
        if (m.Players.Count == 0)
        {
            TextBlock none = Text(Loc("Fights.NoPlayers"), "Brush.TextSubtle", 15);
            none.HorizontalAlignment = HorizontalAlignment.Center;
            Border empty = Card(none);
            empty.Height = CardHigh;
            _cardPlace.Child = empty;
            return;
        }

        if (m.Players.Count > 6)
        {
            // many players: two rows of small cards are seen, the others by scrolling
            int columns = Math.Max(1, (int)((room - 26 + PartGap) / (CardWide + PartGap)));
            double wide = (room - 26 - PartGap * (columns - 1)) / columns;
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -PartGap, -PartGap) };
            foreach (FightPlayer p in m.Players)
            {
                PlainButton small = SmallCard(m, p, wide);
                small.Margin = new Thickness(0, 0, PartGap, PartGap);
                wrap.Children.Add(small);
            }

            _cardPlace.Child = new QuietScroll(wrap) { Height = 2 * SmallCardHigh + PartGap };
            return;
        }

        double each = m.Players.Count == 6 ? Math.Min(CardWide, Math.Floor((room - 5 * PartGap) / 6)) : CardWide, used = m.Players.Count * (each + PartGap);
        var row = new Grid();
        var cards = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        bool fill = room - used is > 0 and < 150; // a rest too narrow for the chart: the cards share it
        double width = fill ? (room - PartGap * (m.Players.Count - 1)) / m.Players.Count : each;
        foreach (FightPlayer p in m.Players)
        {
            PlainButton card = BigCard(m, p, width);
            card.Margin = new Thickness(cards.Children.Count > 0 ? PartGap : 0, 0, 0, 0);
            cards.Children.Add(card);
        }

        row.Children.Add(cards);
        if (room - used >= 150)
        {
            FrameworkElement chart = GroupChart(m, room - used);
            chart.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(chart);
        }

        _cardPlace.Child = row;
    }

    private static readonly Dictionary<FightFeat, (string Icon, string Best, string Short)> Feats = new()
    {
        [FightFeat.Damage] = ("crown", "Fights.Medal.Damage", "Compare.Damage"), [FightFeat.Healing] = ("heart", "Fights.Medal.Healing", "Main.ModeHeal"),
        [FightFeat.StrongestHit] = ("bolt", "Fights.Medal.Strongest", "Fights.Medal.Strongest"), [FightFeat.BackHits] = ("backhit", "Fights.Medal.Back", "Details.Col.Back"),
        [FightFeat.CritRate] = ("target", "Fights.Medal.Crit", "Compare.Crit"), [FightFeat.PerfectHits] = ("target", "Fights.Medal.Perfect", "Details.Col.Perfect"),
        [FightFeat.DoubleHits] = ("spark", "Fights.Medal.Double", "Details.Col.Double"), [FightFeat.MultiHits] = ("spark", "Fights.Medal.Multi", "Details.Col.Multi"), [FightFeat.Hits] = ("swords", "Fights.Medal.Hits", "Compare.Hits"),
    };

    private static Border YouBadge(double size = 11.5)
    {
        TextBlock you = Text(Loc("Fights.You"), "Brush.OnAccent", size, true);
        return new Border { Background = Solid(Gold), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0), Child = you };
    }

    /// <summary>The name and, for the own character, the badge behind it.</summary>
    private static FrameworkElement NameLine(FightPlayer p, double size, string brush = "Brush.Text")
    {
        Grid line = Columns(0, 0);
        TextBlock name = Text(ShownNames.Player(p.Name), brush, size, true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (!p.IsYou)
        {
            return name;
        }

        line.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Auto);
        Put(line, name, 0);
        Put(line, YouBadge(), 1);
        return new Fitted2(line) { HorizontalAlignment = HorizontalAlignment.Left };
    }

    private Color CardGround => ThemeManager.Mix(Tone("Brush.RowAlt"), Tone("Brush.Panel"), 0.5);

    /// <summary>How far the card is filled with the colour of the class: the share of the best.</summary>
    private Border Filling(FightModel m, FightPlayer p, double height)
    {
        Color c = OfClass(p.ClassName), ground = CardGround;
        double high = Math.Max(0, height * p.Amount(_last.Mode) / Math.Max(1.0, m.Players.Max(q => q.Amount(_last.Mode))));
        return new Border
        {
            Height = high, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Background = Gradient(new Point(0, 1), new Point(0, 0), (ThemeManager.Mix(ground, c, 0.14), 0), (ThemeManager.Mix(ground, c, 0.46), 1)),
            OpacityMask = Gradient(new Point(0, 0), new Point(0, 1), (Color.FromArgb(0, 0, 0, 0), 0), (Colors.Black, high <= 20 ? 1 : 20 / high)),
        };
    }

    private PlainButton CardFrame(FightPlayer p, Grid body, double width, double height)
    {
        bool chosen = ReferenceEquals(p, _who);
        Color ground = CardGround;
        body.Background = Solid(ground);
        var box = new RoundedBox { Width = width, Height = height, CornerRadius = new CornerRadius(12), Child = body };
        var ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = chosen ? Solid(Gold) : Brushes.Transparent, IsHitTestVisible = false };
        var card = new PlainButton(new Grid { Children = { box, ring } }, ShownNames.Player(p.Name), () => ShowPlayer(p));
        if (!chosen)
        {
            card.MouseEnter += (_, _) => (body.Background, ring.BorderBrush) = (Solid(Tone("Brush.Control")), Solid(Tone("Brush.CheckBorderHover")));
            card.MouseLeave += (_, _) => (body.Background, ring.BorderBrush) = (Solid(ground), Brushes.Transparent);
        }

        return card;
    }

    private FrameworkElement DeathCount(FightPlayer p, double size)
    {
        bool died = p.Deaths.Count > 0;
        Color ink = died ? ThemeManager.Mix(Bad, Tone("Brush.Text"), 0.35) : ThemeManager.Mix(Good, Tone("Brush.Text"), 0.35);
        TextBlock count = Number(p.Deaths.Count.ToString(), size, "Brush.Text");
        (count.Foreground, count.Margin) = (Solid(ink), new Thickness(4, 0, 0, 0));
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { InkIcon("skull", size + 1.5, ink), count } };
        if (died)
        {
            TextBlock time = Number(Clock(p.DeadSeconds), size - 1, "Brush.TextSubtle");
            time.Margin = new Thickness(6, 0, 0, 0);
            line.Children.Add(time);
            line.ToolTip = Say("Details.DeadFor", Clock(p.DeadSeconds));
        }

        return line;
    }

    private PlainButton BigCard(FightModel m, FightPlayer p, double width)
    {
        FightMode mode = _last.Mode;
        var body = new Grid { Children = { Filling(m, p, CardHigh) } };
        Grid head = Columns(52, 10, -1, 0);
        Put(head, Emblem(p.ClassName, 52), 0);
        Put(head, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { NameLine(p, 16), Text(ClassWord(p.ClassName), "Brush.TextSubtle", 12.5) } }, 2);
        TextBlock place = Number((1 + m.Ranked(mode).ToList().IndexOf(p)).ToString(), 19, "Brush.Text");
        (place.VerticalAlignment, place.Margin) = (VerticalAlignment.Top, new Thickness(6, 0, 0, 0));
        Put(head, place, 3);

        Grid value = Columns(-1, 0);
        TextBlock amount = Number(Short(p.Amount(mode)), 28, "Brush.Text"), share = Number(Percent(m.Share(p, mode)), 16, "Brush.TextSubtle");
        share.Margin = new Thickness(0, 9, 0, 0);
        Put(value, new Fitted(amount), 0);
        Put(value, share, 1);
        value.Margin = new Thickness(0, 3, 0, 0);

        Grid sum = Columns(-1, 0);
        TextBlock per = Text(PerSecondName(mode) + " ", "Brush.TextSubtle", 13.5), number = Number(RateOf(p, mode), 13.5, "Brush.Text");
        Put(sum, new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { per, number } }, 0);
        Put(sum, DeathCount(p, 13.5), 1);
        body.Children.Add(new StackPanel { Margin = new Thickness(13, 11, 13, 0), Children = { head, value, sum } });

        (string icon, string best, string brief) = Feats[p.Medal.Feat];
        Color gold = ThemeManager.Mix(Gold, Tone("Brush.Text"), 0.3);
        TextBlock title = Text(p.Medal.Place == 1 ? Loc(best) : Say("Fights.Place", p.Medal.Place, Loc(brief)), "Brush.Text", 13, true);
        (title.Foreground, title.Margin) = (Solid(gold), new Thickness(7, 0, 0, 1));
        var medal = new StackPanel { Orientation = Orientation.Horizontal, Children = { InkIcon(icon, 16, gold, 2), title } };
        body.Children.Add(new Border { Height = 31, VerticalAlignment = VerticalAlignment.Bottom, Background = Solid(Clear(Tone("Brush.Window"), 0.6)), Padding = new Thickness(8, 0, 8, 0), Child = new Fitted2(medal) { HorizontalAlignment = HorizontalAlignment.Center } });
        return CardFrame(p, body, width, CardHigh);
    }

    /// <summary>The rate in words: one single heal or hit has no span and so no rate.</summary>
    private static string RateOf(FightPlayer p, FightMode mode) => p.PerSecond(mode) is > 0 and var rate ? Num(rate) : p.Amount(mode) > 0 ? "–" : "0";

    private static string PerSecondName(FightMode mode) => mode switch { FightMode.Heal => Loc("Details.Tile.Hps"), FightMode.Taken => Loc("Details.Tile.Dtps"), _ => "iDPS" };

    private PlainButton SmallCard(FightModel m, FightPlayer p, double width)
    {
        FightMode mode = _last.Mode;
        var body = new Grid { Children = { Filling(m, p, SmallCardHigh) } };
        Grid line = Columns(38, 10, -1, 0);
        line.Margin = new Thickness(11, 0, 12, 0);
        Put(line, Emblem(p.ClassName, 38), 0);
        TextBlock amount = Number(Short(p.Amount(mode)), 19, "Brush.Text"), place = Number((1 + m.Ranked(mode).ToList().IndexOf(p)).ToString(), 15, "Brush.TextSubtle"), share = Number(Percent(m.Share(p, mode)), 14, "Brush.TextSubtle");
        Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { NameLine(p, 14.5), amount } }, 2);
        place.HorizontalAlignment = share.HorizontalAlignment = HorizontalAlignment.Right;
        share.Margin = new Thickness(0, 6, 0, 0);
        Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { place, share } }, 3);
        body.Children.Add(line);
        return CardFrame(p, body, width, SmallCardHigh);
    }

    /// <summary>The group's damage per second beside the cards where they leave room: with the deaths and the moments the boss was staggered.</summary>
    private FrameworkElement GroupChart(FightModel m, double width)
    {
        double high = CardHigh, left = 14, top = 34, bottom = high - 24, wide = width - 2 * left;
        double[] course = m.Course(null, 5);
        double most = Math.Max(1, course.Max());
        double X(double t) => left + wide * t / m.Seconds;
        double Y(double v) => bottom - (bottom - top) * v / most;
        var canvas = new Canvas { Width = width, Height = high };
        foreach (double at in m.Staggers)
        {
            var band = new Rectangle { Width = Math.Max(2, wide * FightModel.StaggerSeconds / m.Seconds), Height = bottom - top, Fill = Solid(Clear(Gold, 0.16)), ToolTip = Loc("Replay.Staggered") };
            Canvas.SetLeft(band, X(at));
            Canvas.SetTop(band, top);
            canvas.Children.Add(band);
        }

        var points = course.Take((int)m.Seconds + 1).Select((v, i) => new Point(X(i), Y(v))).ToList();
        canvas.Children.Add(new Polygon { Points = new PointCollection(points.Prepend(new Point(X(0), bottom)).Append(new Point(points[^1].X, bottom))), Fill = Gradient(new Point(0, 0), new Point(0, 1), (Clear(Color.FromRgb(0x4A, 0x90, 0xD9), 0.55), 0), (Clear(Color.FromRgb(0x4A, 0x90, 0xD9), 0.08), 1)) });
        canvas.Children.Add(new Polyline { Points = new PointCollection(points), Stroke = Solid(Color.FromRgb(0x5C, 0xB8, 0xFF)), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round });
        foreach (FightDeath death in m.Deaths)
        {
            Path skull = InkIcon("skull", 14, Bad, 2);
            skull.ToolTip = $"{Clock(death.At)}  {ShownNames.Player(m.Find(death.PlayerId)?.Name ?? "")}";
            Canvas.SetLeft(skull, Math.Clamp(X(death.At) - 7, left, left + wide - 14));
            Canvas.SetTop(skull, bottom + 5);
            canvas.Children.Add(skull);
        }

        var title = new Fitted(Text(Loc("Fights.DamagePerSecond"), "Brush.TextSubtle", 13)) { MaxWidth = width >= 230 ? wide - 74 : wide };
        Canvas.SetLeft(title, left);
        Canvas.SetTop(title, 9);
        canvas.Children.Add(title);
        if (width >= 230)
        {
            TextBlock peak = Number(Short(most), 14, "Brush.Text");
            peak.ToolTip = Loc("Fights.Peak");
            Canvas.SetRight(peak, left);
            Canvas.SetTop(peak, 8);
            canvas.Children.Add(peak);
        }

        var box = new RoundedBox { Width = width, Height = high, CornerRadius = new CornerRadius(12), Child = canvas };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        return box;
    }

    // ---------------------------------------------------------------- the card with the tabs

    private void RenderTab(FightModel m)
    {
        double height = Math.Max(LeastTab, UnderDoors - CardHigh - PartGap);
        if (_who is not { } p)
        {
            _tabPlace.Child = null;
            return;
        }

        if (p.Hits.Count == 0 && _last.Mode == FightMode.Damage && p.Healing > 0 && _last.Who.Length > 0 && _last.Tab == "skills" && m.Damage == 0)
        {
            _last.Mode = FightMode.Heal;
        }

        Border card = Card(_last.Tab switch { "rotation" => RotationTab(m, p, height), "buffs" => BuffsTab(m, p, height), "player" => PlayerTab(m, p, height), _ => SkillsTab(m, p, height) }, new Thickness(18, 13, 18, 0));
        card.Height = height;
        card.ClipToBounds = true;
        _tabPlace.Child = card;
    }

    /// <summary>The width between the edges of the card.</summary>
    private double TabRoom => FightRoom - 36;

    private static readonly (string Id, string Icon, string Name)[] Tabs = { ("skills", "swords", "Details.Tab.Skills"), ("rotation", "clock", "Details.Tab.Rotation"), ("buffs", "spark", "Details.Tab.Buffs"), ("player", "face", "Details.Tab.Player") };

    /// <summary>Whose fight it is, the tabs, and what belongs to the tab at the right.</summary>
    private Grid TabHead(FightModel m, FightPlayer p, FrameworkElement? middle = null, FrameworkElement? right = null)
    {
        Grid head = Columns(38, 11, 0, 12, 0, -1, 0);
        head.Height = 38;
        head.Margin = new Thickness(0, 0, 0, 11);
        Put(head, Emblem(p.ClassName, 38), 0);
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (p.IsYou)
        {
            name.Children.Add(Text(Loc(m.IsRun ? "Fights.YourRun" : "Fights.YourFight"), "Brush.Text", 20, true));
            TextBlock own = Text(ShownNames.Player(p.Name), "Brush.Accent", 16, true);
            own.Margin = new Thickness(10, 3, 0, 0);
            name.Children.Add(own);
        }
        else
        {
            name.Children.Add(Text(ShownNames.Player(p.Name), "Brush.Accent", 20, true));
        }

        Put(head, new Fitted2(name) { MaxWidth = 230 }, 2);
        Put(head, Choice(Tabs.Select(t => ((string?)t.Icon, Loc(t.Name), t.Id == _last.Tab, (Action)(() => ShowTab(t.Id)))), 31, 14), 4);
        if (middle is not null)
        {
            middle.HorizontalAlignment = HorizontalAlignment.Right;
            Put(head, new WholeOrNot { Child = middle, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 12, 0) }, 5);
        }

        if (right is not null)
        {
            Put(head, right, 6);
        }

        return head;
    }

    /// <summary>A number with its name; <paramref name="share"/> draws a bar under it, <paramref name="tick"/> where the others stand.</summary>
    private static Border NumberTile(string name, string value, double? share = null, double? tick = null, object? tip = null, string? icon = null)
    {
        TextBlock small = Text(name, "Brush.TextSubtle", 12.5);
        var stack = new StackPanel { Children = { new Fitted(small), new Fitted(Number(value, 21, "Brush.Text")) } };
        if (share is { } part)
        {
            Grid bar = Bar(Math.Clamp(part, 0, 1), "Brush.Accent", 6, Solid(Tone("Brush.Inset")));
            var place = new Grid { Margin = new Thickness(0, 1, 0, 0), Height = 12, Children = { bar } };
            bar.VerticalAlignment = VerticalAlignment.Center;
            if (tick is { } others)
            {
                Grid mark = Columns(-Math.Max(0.0001, others), -Math.Max(0.0001, 1 - others));
                Put(mark, new Border { Width = 2.5, Height = 12, CornerRadius = new CornerRadius(1), Background = Solid(Tone("Brush.Text")), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, -1, 0) }, 0);
                place.Children.Add(mark);
            }

            stack.Children.Add(place);
        }

        var body = new Grid { Children = { stack } };
        if (icon is not null)
        {
            Path sign = Icon(icon, 15, "Brush.TextMuted", 1.8);
            (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 3, -3, 0));
            body.Children.Add(sign);
        }

        var tile = new Border { Height = 62, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 5, 12, 0), Child = body, ToolTip = tip };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        return tile;
    }

    private static Grid TileRow(double[] shares, IReadOnlyList<FrameworkElement> tiles)
    {
        Grid row = Columns(shares.SelectMany((s, i) => i == 0 ? new[] { -s } : new[] { 8, -s }).ToArray());
        for (int i = 0; i < tiles.Count; i++)
        {
            Put(row, tiles[i], 2 * i);
        }

        row.Margin = new Thickness(0, 0, 0, 9);
        return row;
    }

    /// <summary>What a tab says when there is nothing to show, and why.</summary>
    private static FrameworkElement Empty(string icon, string what, string why)
    {
        Path sign = Icon(icon, 38, "Brush.IconDim", 1.5);
        TextBlock first = Text(what, "Brush.Text", 17, true), second = Text(why, "Brush.TextSubtle", 14);
        first.Margin = new Thickness(0, 12, 0, 6);
        (first.TextAlignment, second.TextAlignment, second.TextWrapping, second.MaxWidth) = (TextAlignment.Center, TextAlignment.Center, TextWrapping.Wrap, 520);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 60), Children = { sign, first, second } };
    }
}

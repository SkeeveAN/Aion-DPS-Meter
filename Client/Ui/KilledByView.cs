using System.Windows;
using System.Windows.Controls;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;

namespace AionDPS.Ui;

/// <summary>Who killed the own character: the name, the skill with its picture, the damage of the killing blow and the seconds since the death.</summary>
public sealed record KilledByData(string Killer, string Skill, string? Icon, long Damage, double SecondsAgo, bool Dead);

/// <summary>
/// "Killed by" as a widget and an overlay of its own: stays empty while the own character lives; at the death it shows the killer, the killing skill and its
/// damage (the same killing blow the fight's death list names), and stays until the revive and a few seconds after.
/// </summary>
public static class KilledByView
{
    public const string Id = "killedby";

    /// <summary>How long it stays after the revive.</summary>
    private static readonly TimeSpan AfterRevive = TimeSpan.FromSeconds(8);

    /// <summary>Set by the main window: the last death of the own character, or null while there is none to show.</summary>
    public static Func<KilledByData?>? Provider { get; set; }

    /// <summary>The game's death notice, which names the killer, comes a moment after the hit points hit 0: so long the killing blow is looked up again.</summary>
    private static readonly TimeSpan NoticeWait = TimeSpan.FromSeconds(3);

    private static (DateTime Death, KilledByData Data)? _last;
    private static DateTime? _revivedAt;
    private static bool _wasDead;

    public static KilledByData? Build(Aion2EntityDirectory entities, IReadOnlyList<DamageEvent> events, DateTime now)
    {
        int self = entities.LocalPlayerId;
        if (self < 0)
        {
            _last = null;
            _wasDead = false;
            return null;
        }

        bool dead = entities.HitPoints.Latest(self) is { Hp: 0 };
        if (dead)
        {
            _revivedAt = null;
            if (!_wasDead || _last is null || now - _last.Value.Death < NoticeWait)
            {
                // a new death (or none read yet): the killing blow is looked up now, not at every refresh
                _last = Read(entities, events, self, now);
            }
        }
        else if (_last is not null)
        {
            _revivedAt ??= now;
            if (now - _revivedAt.Value > AfterRevive)
            {
                _last = null;
            }
        }

        _wasDead = dead;
        if (_last is not { } shown)
        {
            return null;
        }

        return shown.Data with { SecondsAgo = Math.Max(0, (now - shown.Death).TotalSeconds), Dead = dead };
    }

    /// <summary>The newest death of the own character in the last minutes, with its killing blow.</summary>
    private static (DateTime, KilledByData)? Read(Aion2EntityDirectory entities, IReadOnlyList<DamageEvent> events, int self, DateTime now)
    {
        DateTime from = now - TimeSpan.FromMinutes(10);
        var readings = entities.HitPoints.SamplesAround(self, from, now).Select(s => (s.At, s.Hp)).ToList();
        var credits = entities.HitPoints.KillCreditsBetween(self, from, now);
        var killers = credits.Where(c => c.Killer is not null && c.Killer != self).Select(c => c.Killer!.Value).ToHashSet();
        var hits = new List<DamageEvent>();
        for (int i = events.Count - 1; i >= 0 && events[i].Timestamp >= from - Deaths.BlowWindow; i--)
        {
            DamageEvent hit = events[i];
            if (!hit.IsHeal && hit.TargetObjectId == self && (!entities.IsKnownPlayer(hit.SourceObjectId) || killers.Contains(hit.SourceObjectId)))
            {
                hits.Add(hit);
            }
        }

        hits.Reverse(); // oldest first: of two blows in one moment the last one counts
        List<Death> deaths = Deaths.Find(self, readings, hits, credits);
        if (deaths.Count == 0)
        {
            return null;
        }

        Death death = deaths[^1];
        var loc = LocalizationManager.Instance;
        string? Named(int id) => (entities.NameFor(id) ?? entities.MonsterNameFor(id)) is { } known ? ShownNames.Of(known) : null; // a boss or a player; any other monster is known by its npc id only

        // In a fight between players the notice says who it was, also when his hit was not counted.
        KillCredit credit = credits.LastOrDefault(c => c.At >= death.At - TimeSpan.FromMilliseconds(200) && c.At <= death.At + Deaths.CreditWindow);
        if (credit.Killer is int player && player != self && entities.IsKnownPlayer(player) && Named(player) is { } name)
        {
            DamageEvent? his = hits.Where(h => h.SourceObjectId == player && h.SkillId == credit.SkillId && h.Timestamp <= death.At + Deaths.CreditWindow && h.Timestamp >= death.At - Deaths.BlowWindow)
                .OrderBy(h => h.Timestamp).Cast<DamageEvent?>().LastOrDefault();
            string with = his is { } hit ? Aion2SkillNames.DisplayOf(hit) : Aion2SkillNames.DisplayOf(new DamageEvent(death.At, player, self, 0, false, Aion2SkillNames.NameOf(credit.SkillId), SkillId: credit.SkillId));
            return (death.At, new KilledByData(name, with, Aion2SkillIcons.PathFor(credit.SkillId), his?.Amount ?? 0, 0, true));
        }

        if (death.KillingBlow is not DamageEvent blow)
        {
            return (death.At, new KilledByData(loc["Sessions.Boss.Unknown"], "", null, 0, 0, true));
        }

        string killer = Deaths.KillerName(blow, hits, Named) ?? loc["Sessions.Boss.Unknown"];
        string skill = Aion2SkillNames.DisplayOf(blow);
        return (death.At, new KilledByData(killer, skill, Aion2SkillIcons.PathFor(blow.SkillId), blow.Amount, 0, true));
    }

    public static KilledByData Sample(LocalizationManager loc) => new(loc["Hub.Dash.KilledBySampleKiller"], loc["Hub.Dash.KilledBySampleSkill"], null, 56_300, 4, true);

    public static UIElement Body(KilledByData? data, LocalizationManager loc, bool showSample)
    {
        data ??= showSample ? Sample(loc) : null;
        if (data is null)
        {
            var hint = new TextBlock { Text = loc["Hub.Dash.KilledByIdle"], TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            return hint;
        }

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var label = OverlayPictures.Scaled(new() { Foreground = OverlayPictures.Red, FontWeight = FontWeights.Bold }, 12);
        label.Text = "☠ " + loc["Hub.Dash.KilledByLabel"];
        var killer = OverlayPictures.Scaled(new() { FontWeight = FontWeights.Bold, Foreground = OverlayPictures.Amber, TextTrimming = TextTrimming.CharacterEllipsis }, 16);
        killer.Text = data.Killer;
        var detail = OverlayPictures.Scaled(new() { Foreground = OverlayPictures.Text, TextTrimming = TextTrimming.CharacterEllipsis }, 13);
        string hit = data.Skill.Length > 0 ? data.Skill + (data.Damage > 0 ? " · " + data.Damage.ToString("N0", culture) : "") : "";
        detail.Text = hit;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(label);
        text.Children.Add(new Fitted(killer, 12.0 / 16)); // a long name gets smaller, down to normal text, before it loses its end
        if (hit.Length > 0)
        {
            text.Children.Add(detail);
        }

        var line = new DockPanel();
        if (OverlayPictures.Load(data.Icon) is { } icon)
        {
            var image = new Image { Source = icon, Width = 48, Height = 48, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(image, Dock.Left);
            line.Children.Add(image);
        }

        var ago = OverlayPictures.Scaled(new() { Foreground = OverlayPictures.Red, FontWeight = FontWeights.Bold }, 12); // small: the room is the name's
        ago.Text = string.Format(loc["Hub.Dash.KilledByAgo"], data.SecondsAgo.ToString("0", culture));
        ago.VerticalAlignment = VerticalAlignment.Center;
        ago.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(ago, Dock.Right);
        line.Children.Add(ago);
        line.Children.Add(text);
        return new Border
        {
            Child = line, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(8), Background = OverlayPictures.Panel,
            BorderThickness = new Thickness(1), BorderBrush = OverlayPictures.Red, Opacity = 0.95,
        };
    }
}

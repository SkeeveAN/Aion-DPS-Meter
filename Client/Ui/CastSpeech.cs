using System.Globalization;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>One voice the system offers, as the settings list it.</summary>
public sealed record SpeechVoice(string Id, string Language, string Name, bool Female);

/// <summary>
/// Voice output for the boss casts: says each cast once, with the Windows voice the player chose. It does not depend on the combat overlay
/// (it works with that off) and speaks only while Aion is in the foreground.
/// </summary>
public sealed class CastSpeech
{
    private readonly HashSet<string> _said = new();
    private readonly EchoFilter _echo = new();
    private readonly object _gate = new();
    private int _latest;
    private MediaPlayer? _player;
    private IDisposable? _playing;

    public CastSpeech() => AudioOutput.Resetting += StopAll;

    /// <summary>The audio restart: what is spoken or being made is cut off and the player is dropped.</summary>
    private void StopAll()
    {
        Interlocked.Increment(ref _latest); // a text that is still being made is dropped
        MediaPlayer? old;
        IDisposable? oldPlaying;
        lock (_gate)
        {
            old = _player;
            oldPlaying = _playing;
            _player = null;
            _playing = null;
        }

        try
        {
            old?.Pause();
            oldPlaying?.Dispose();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // already gone
        }
    }

    /// <summary>The voices the system has, by language and name; empty when the speech engine is not there.</summary>
    public static IReadOnlyList<SpeechVoice> Voices()
    {
        try
        {
            return SpeechSynthesizer.AllVoices
                .Select(v => new SpeechVoice(v.Id, v.Language, Clean(v.DisplayName), v.Gender == VoiceGender.Female))
                .OrderBy(v => v.Language, StringComparer.OrdinalIgnoreCase).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Array.Empty<SpeechVoice>();
        }
    }

    /// <summary>The volume (0 to 1) of an announcement: that of the kind that made it count; several kinds at once give the loudest. <paramref name="place"/> = the choice of an instance (null = the general settings).</summary>
    public static double Volume(MeterSettings s, bool atYou, bool all, bool lethal, PlaceSpeech? place = null)
    {
        PlaceSpeech p = place ?? PlaceSpeech.Of(s);
        int percent = 0;
        if (atYou && p.OnYou)
        {
            percent = Math.Max(percent, p.VolumeOnYou);
        }

        if (all && p.OnAll)
        {
            percent = Math.Max(percent, p.VolumeOnAll);
        }

        if (lethal && atYou && p.LethalYou)
        {
            percent = Math.Max(percent, p.VolumeLethalYou);
        }

        if (lethal && all && p.LethalAll)
        {
            percent = Math.Max(percent, p.VolumeLethalAll);
        }

        return Math.Clamp(percent, 0, 100) / 100.0;
    }

    private static string Clean(string display) => display.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase) ? display[10..] : display;

    /// <summary>The program language (a key of the string table) a voice's language tag belongs to: "de-DE" is "de", "zh-TW" its own; anything unknown is English.</summary>
    public static string TableLanguage(string tag)
    {
        if (tag.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase))
        {
            return "zh-TW";
        }

        string two = tag.Split('-')[0].ToLowerInvariant();
        return LocalizationManager.SupportedLanguages.Any(l => l.Code == two) ? two : "en";
    }

    /// <summary>The language's name as a speaker of it writes it ("Deutsch (Deutschland)").</summary>
    public static string LanguageName(string tag)
    {
        try
        {
            string name = CultureInfo.GetCultureInfo(tag).NativeName;
            return name.Length > 0 ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : tag;
        }
        catch (CultureNotFoundException)
        {
            return tag;
        }
    }

    /// <summary>What is said for one cast (null = nothing): the skill's name (when switched on) with whom it is aimed at, and "lethal" when it is.</summary>
    public static string? Sentence(MeterSettings s, string skill, bool atYou, bool all, bool lethal, string tableLanguage, PlaceSpeech? place = null)
    {
        var loc = LocalizationManager.Instance;
        PlaceSpeech p = place ?? PlaceSpeech.Of(s);
        bool announce = (atYou && p.OnYou) || (all && p.OnAll) || (lethal && atYou && p.LethalYou) || (lethal && all && p.LethalAll);
        if (!announce)
        {
            return null;
        }

        string text = skill;
        if (!s.SpeechSkillName || string.IsNullOrWhiteSpace(skill))
        {
            text = loc.In("Speech.Warn", tableLanguage);
        }
        else if (atYou)
        {
            text += " " + loc.In("Speech.OnYou", tableLanguage);
        }
        else if (all)
        {
            text += " " + loc.In("Speech.OnAll", tableLanguage);
        }

        return lethal ? text + ", " + loc.In("Speech.Lethal", tableLanguage) : text;
    }

    /// <summary>The language the words around the skill's name are spoken in: the chosen voice's.</summary>
    public static string WordsLanguage(MeterSettings s) => TableLanguage(s.SpeechLanguage.Length > 0 ? s.SpeechLanguage : LocalizationManager.Instance.Language);

    /// <summary>What the voice announces in a zone: the choice of the instance when it has one, else the general settings (null).</summary>
    public static PlaceSpeech? PlaceFor(MeterSettings s, int zoneId) =>
        Aion2Zones.InstanceKey(zoneId) is { } key ? s.SpeechPlaces.GetValueOrDefault(key) : null;

    /// <summary>Looks at the casts of the moment and speaks the new ones that are meant; called with the tick of the combat overlay.</summary>
    public void Tick(Aion2EntityDirectory? dir, MeterSettings settings, int zoneId = 0)
    {
        if (!settings.SpeechOn || dir is null)
        {
            lock (_gate)
            {
                _said.Clear();
            }

            return;
        }

        if (GameWindow.ForegroundClientArea() is null)
        {
            return;
        }

        DateTime now = DateTime.Now;
        string words = WordsLanguage(settings);
        PlaceSpeech? place = PlaceFor(settings, zoneId);
        var fresh = new List<string>();
        double volume = 0;
        var keys = new HashSet<string>();
        foreach (CastRowData row in CombatOverlayData.Casts(dir, settings, now, LocalizationManager.Instance.Language, all: true))
        {
            keys.Add(row.Key);
            bool known;
            lock (_gate)
            {
                known = _said.Contains(row.Key);
            }

            // a cast seen only after it ended (the setting was just switched on, or the game window just came forward) is stale
            if (known || row.ElapsedMs > row.CastMs || Sentence(settings, row.Name, row.AtYou, row.All, row.Lethal, words, place) is not { } sentence)
            {
                continue;
            }

            // Only a cast that gets a sentence counts as said: one that is not meant yet (aimed at someone else, its area not known) is looked at again
            // on the next tick, when the game has told more about it.
            lock (_gate)
            {
                _said.Add(row.Key);
                if (_echo.IsEcho(sentence, row.AtYou, row.Lethal, row.Key.Split(':')[0], now))
                {
                    continue;
                }
            }

            fresh.Add(sentence);
            volume = Math.Max(volume, Volume(settings, row.AtYou, row.All, row.Lethal, place));
        }

        lock (_gate)
        {
            _said.IntersectWith(keys); // what no longer runs is forgotten, so the set does not grow over a long session
        }

        if (fresh.Count > 0)
        {
            string text = string.Join(". ", fresh);
            Log($"say ({volume:0.##}): {text}");
            Speak(text, settings.SpeechVoiceId, volume, AudioOutput.DeviceId);
        }
    }

    /// <summary>
    /// Several clones or floor markers casting the same skill one after the other are one announcement: the same words are not said again for another caster within
    /// <see cref="Window"/>. The same caster is never held back (its next cast is a new attack), nor is a cast that differs in being aimed at the player or lethal.
    /// </summary>
    internal sealed class EchoFilter
    {
        // measured on two recordings (2026-12-27): of the repeats within 1.5 s practically all come from other casters, the same caster repeats after 2.5 s and more
        internal static readonly TimeSpan Window = TimeSpan.FromSeconds(1.5);
        private readonly Dictionary<(string Sentence, bool AtYou, bool Lethal), (string Actor, DateTime At)> _last = new();

        /// <summary>True when these words were just said for another caster; otherwise the cast is noted as said. The window counts from what was really said, so a long series is heard again.</summary>
        public bool IsEcho(string sentence, bool atYou, bool lethal, string actor, DateTime now)
        {
            var key = (sentence, atYou, lethal);
            if (_last.TryGetValue(key, out var before) && before.Actor != actor && now >= before.At && now - before.At < Window)
            {
                return true;
            }

            _last[key] = (actor, now);
            return false;
        }
    }

    /// <summary>Speaks a text now (a newer one cuts off the one still running) at a volume of 0 to 1 on the chosen device (empty or gone = the Windows default); also what the play buttons of the settings use.</summary>
    public void Speak(string text, string voiceId, double volume, string deviceId)
    {
        int mine = Interlocked.Increment(ref _latest);
        _ = Task.Run(async () =>
        {
            try
            {
                using var synth = new SpeechSynthesizer();
                if (SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Id == voiceId) is { } voice)
                {
                    synth.Voice = voice;
                }

                var stream = await synth.SynthesizeTextToStreamAsync(text);
                if (mine != Volatile.Read(ref _latest))
                {
                    stream.Dispose();
                    Log($"dropped (a newer text came while it was made): {text}");
                    return; // a newer text came while this one was made
                }

                var source = MediaSource.CreateFromStream(stream, stream.ContentType);
                var player = new MediaPlayer { Volume = Math.Clamp(volume, 0, 1), Source = source };
                await AudioOutput.ApplyAsync(player, deviceId);

                var holder = new Playing(player, source, stream);
                MediaPlayer? old;
                IDisposable? oldPlaying;
                lock (_gate)
                {
                    old = _player;
                    oldPlaying = _playing;
                    _player = player;
                    _playing = holder;
                }

                old?.Pause();
                oldPlaying?.Dispose();
                player.Play();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // no voice or no audio device: the meter goes on without the announcement
                Log($"failed ({ex.GetType().Name}: {ex.Message}): {text}");
            }
        });
    }

    private static readonly object LogGate = new();

    /// <summary>What was said, what was dropped and why a voice failed, in speech.log of the data folder (kept to the last ~200 KB), for a report of "nothing was announced".</summary>
    private static void Log(string line)
    {
        try
        {
            string path = System.IO.Path.Combine(MeterSettings.DataDirectory, "speech.log");
            lock (LogGate)
            {
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 200_000)
                {
                    System.IO.File.WriteAllText(path, "");
                }

                System.IO.File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            // the log is only a help
        }
    }

    private sealed class Playing(MediaPlayer player, MediaSource source, IDisposable stream) : IDisposable
    {
        public void Dispose()
        {
            player.Dispose();
            source.Dispose();
            stream.Dispose();
        }
    }
}

using System.IO;
using AionDPS.Schedule;

namespace AionDPS.Ui;

/// <summary>
/// The sound reminders of the timetable: once a second it looks at every event that has a sound chosen (Settings: Timetable) and plays it when the
/// event starts in the chosen number of minutes. Each start is announced once; an event already inside the lead time when the meter starts is
/// not announced late (only the first 20 seconds after the moment count (a busy window thread may tick late)).
/// </summary>
public sealed class TimetableReminder : IDisposable
{
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly HashSet<string> _played = new();
    private readonly CastSpeech _speech = new();
    private MeterSettings _settings = MeterSettings.Load();
    private DateTime _settingsAt = DateTime.UtcNow;

    public TimetableReminder()
    {
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void Tick()
    {
        if ((DateTime.UtcNow - _settingsAt).TotalSeconds >= 5)
        {
            _settings = MeterSettings.Load();
            _settingsAt = DateTime.UtcNow;
        }

        if (!_settings.TimetableNotify)
        {
            return;
        }

        TimeSpan lead = TimeSpan.FromMinutes(Math.Clamp(_settings.TimetableSoundMinutes, 0, 60));
        DateTime now = Aion2.ServerClock.Now; // the PC's time, corrected by the server clock's offset
        foreach (ScheduledEvent scheduled in EventSchedule.Events)
        {
            if (scheduled.Always || !_settings.TimetableEvents.TryGetValue(scheduled.Id, out var setting) || !((setting.Sound.Length > 0 && setting.Volume > 0) || setting.Speak))
            {
                continue;
            }

            foreach (EventOccurrence occurrence in EventSchedule.Upcoming(scheduled, now))
            {
                TimeSpan sinceMoment = now - (occurrence.Start - lead); // 0 at the moment the sound is due
                if (sinceMoment < TimeSpan.Zero || sinceMoment > TimeSpan.FromSeconds(20))
                {
                    continue;
                }

                if (_played.Add($"{scheduled.Id}|{occurrence.Start:O}|{lead.TotalMinutes}"))
                {
                    if (setting.Sound.Length > 0 && setting.Volume > 0)
                    {
                        NotifySounds.Play(setting.Sound, setting.Volume);
                    }

                    if (setting.Speak)
                    {
                        Say(scheduled, lead, setting);
                    }

                    Log($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {scheduled.Id} starts {occurrence.Start:HH:mm}, sound {setting.Sound} at {setting.Volume} %, {sinceMoment.TotalSeconds:0.0} s after the moment");
                }
            }
        }

        if (_played.Count > 500)
        {
            _played.Clear();
        }
    }

    /// <summary>The voice of the boss casts says the event's name and when it starts, in the voice's language.</summary>
    private void Say(ScheduledEvent scheduled, TimeSpan lead, TimetableEventSetting setting)
    {
        var loc = LocalizationManager.Instance;
        string words = CastSpeech.WordsLanguage(_settings);
        int minutes = (int)Math.Round(lead.TotalMinutes);
        string name = scheduled.NameIn(words);
        string text = minutes <= 0 ? string.Format(loc.In("Speech.EventNow", words), name) : string.Format(loc.In("Speech.EventSoon", words), name, minutes);
        _speech.Speak(text, _settings.SpeechVoiceId, Math.Clamp(setting.Volume, 10, 100) / 100.0, AudioOutput.DeviceId);
    }

    /// <summary>One line per played reminder, so a missed sound can be told from a sound that was too quiet.</summary>
    private static void Log(string line)
    {
        try
        {
            File.AppendAllText(Path.Combine(MeterSettings.DataDirectory, "timetable-reminder.log"), line + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the log is a help only
        }
    }

    public void Dispose() => _timer.Stop();
}

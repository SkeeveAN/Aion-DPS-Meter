using System.Globalization;

namespace AionDPS.Ui;

/// <summary>
/// Lengths of time and days as every window and overlay writes them: the units and the names of days and months in the program's language ("2 h 05 min" is "2시간 05분" in Korean), a day in figures in the
/// order Windows has for it ("28.12.", "12/28"), the clock with 24 hours.
/// </summary>
internal static class TimeText
{
    private static LocalizationManager Loc => LocalizationManager.Instance;

    /// <summary>The program's language, for the names of days and months.</summary>
    internal static CultureInfo Words => CultureInfo.GetCultureInfo(Loc.Language);

    internal static string Hours(object value) => string.Format(Loc["Time.Hours"], value);

    internal static string Minutes(object value) => string.Format(Loc["Time.Minutes"], value);

    internal static string Seconds(object value) => string.Format(Loc["Time.Seconds"], value);

    internal static string Milliseconds(object value) => string.Format(Loc["Time.Milliseconds"], value);

    /// <summary>"2 h 05 min 30 s", "5 min 30 s", "30 s"; a second that has begun counts.</summary>
    internal static string Duration(TimeSpan span)
    {
        int seconds = (int)Math.Ceiling(Math.Max(0, span.TotalSeconds));
        int h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
        return h > 0 ? string.Format(Loc["Time.HoursMinutesSeconds"], h, m, s) : m > 0 ? string.Format(Loc["Time.MinutesSeconds"], m, s) : Seconds(s);
    }

    /// <summary>"2 h 05 min", "42 min"; never less than a minute.</summary>
    internal static string HoursMinutes(TimeSpan span) =>
        span.TotalHours >= 1 ? string.Format(Loc["Time.HoursMinutes"], (int)span.TotalHours, span.Minutes) : Minutes(Math.Max(1, (int)span.TotalMinutes));

    /// <summary>"1:23 h", "42 min", "0:30 min": the shortest form, with seconds under ten minutes.</summary>
    internal static string Clock(TimeSpan span)
    {
        span = span < TimeSpan.Zero ? TimeSpan.Zero : span;
        return span.TotalHours >= 1 ? string.Format(Loc["Time.ClockHours"], (int)span.TotalHours, span.Minutes)
            : span.TotalMinutes >= 10 ? Minutes((int)span.TotalMinutes)
            : string.Format(Loc["Time.ClockMinutes"], (int)span.TotalMinutes, span.Seconds);
    }

    /// <summary>"Mo, 28. Dezember"; in Chinese, Japanese and Korean the weekday stands behind the day.</summary>
    internal static string Day(DateTime day)
    {
        string date = day.ToString("M", Words), weekday = day.ToString("ddd", Words);
        return Loc.Language is "zh" or "zh-TW" or "ja" or "ko" ? $"{date} ({weekday})" : $"{weekday}, {date}";
    }

    /// <summary>The same with its year: "Mo, 28. Dezember 2026", "2026년 12월 28일 월요일".</summary>
    internal static string DayAndYear(DateTime day)
    {
        string pattern = Words.DateTimeFormat.LongDatePattern;
        return day.ToString(pattern.StartsWith("dddd", StringComparison.Ordinal) ? pattern[1..] : pattern, Words);
    }

    /// <summary>"28.12. 14:05", "12/28 14:05".</summary>
    internal static string DayAndTime(DateTime at) => History.BestModel.ShortDay(at, CultureInfo.CurrentCulture) + at.ToString(" HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Distances in the units of the program's language: "340 m" is "340 м" in Russian.</summary>
internal static class DistanceText
{
    internal static string Metres(double metres) => string.Format(LocalizationManager.Instance["Unit.Metres"], metres.ToString("0", CultureInfo.CurrentCulture));

    /// <summary>"340 m", from a thousand on "1,5 km".</summary>
    internal static string Of(double metres) =>
        metres >= 1000 ? string.Format(LocalizationManager.Instance["Unit.Kilometres"], (metres / 1000.0).ToString("0.0", CultureInfo.CurrentCulture)) : Metres(metres);
}

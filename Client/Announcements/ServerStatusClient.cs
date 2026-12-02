using System.Net.Http;
using System.Text.Json;

namespace AionDPS.Announcements;

/// <summary>
/// The "Server status" card of the overview: can players log in right now? The meter asks aiondps.com for one small answer
/// (<see cref="LiveUrl"/>); the server reads it from NC's platform (the same maintenance query the game itself sends) and
/// falls back to NC's notice. Nothing is sent to the server: a plain GET without any identifier of the player.
/// Never throws; a failure is "no answer".
/// </summary>
public static class ServerStatusClient
{
    public const string PageUrl = "https://aiondps.com/status";
    private const string LiveUrl = "https://aiondps.com/api/server-status/live";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) }; // no redirects: the host is fixed

    public enum LiveState { Open, Maintenance, Unknown }

    /// <param name="Since">When the state began (this answer's server has seen it since then), local time; null when not known.</param>
    /// <param name="MaintenanceEnd">The announced end of a running maintenance, local time; null when none is running.</param>
    public sealed record Live(LiveState State, DateTime? Since, DateTime? MaintenanceEnd);

    /// <summary>Test pictures only (render-tool serverstatus-*): a made-up answer instead of the one of the server.</summary>
    internal static Live? PictureAnswer;

    /// <summary>The live state, or null when the server cannot be reached.</summary>
    public static async Task<Live?> GetLiveAsync()
    {
        if (PictureAnswer is { } fake)
        {
            return fake;
        }

        try
        {
            using HttpResponseMessage response = await Http.GetAsync(LiveUrl);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return Parse(doc.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static Live? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("state", out JsonElement s) || s.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        LiveState state = s.GetString() switch { "open" => LiveState.Open, "maintenance" => LiveState.Maintenance, _ => LiveState.Unknown };
        DateTime? since = Time(root, "since");
        DateTime? end = null;
        if (state == LiveState.Maintenance && root.TryGetProperty("maintenance", out JsonElement m) && m.ValueKind == JsonValueKind.Object
            && m.TryGetProperty("state", out JsonElement ms) && ms.GetString() == "active")
        {
            end = Time(m, "end");
        }

        return new Live(state, since, end);
    }

    private static DateTime? Time(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String && DateTime.TryParse(v.GetString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime t)
            ? t.ToLocalTime()
            : null;
}

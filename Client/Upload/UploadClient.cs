using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AionDPS.Upload;

/// <summary>
/// Sends an encounter to the community backend (aiondps.com). One static HttpClient for the
/// process's lifetime, per the usual .NET guidance (a fresh client per call exhausts sockets under
/// load) - not a concern here at this call volume, but free to get right.
/// </summary>
public static class UploadClient
{
    internal const string ApiBaseUrl = "https://aiondps.com";

    private static readonly HttpClient Http = new(new ServerReach.Handler()) { Timeout = TimeSpan.FromSeconds(15) };

    // Fight uploads carry up to 700 players and are zipped; the answer of a big one can take its time on the server, so they get more than the 15 s of the small calls.
    private static readonly HttpClient BossHttp = new(new ServerReach.Handler()) { Timeout = TimeSpan.FromSeconds(60) };

    // WhenWritingNull is load-bearing, not cosmetic: the backend's zod schema marks optional fields
    // like serverName as .optional() (accepts a MISSING key) rather than .nullable() (accepts an
    // explicit null) - without this, a C# `null` (e.g. ServerName when nobody set a display name)
    // would serialize as a literal "null" in the JSON body and the whole upload would fail schema
    // validation, not just have that one field come through empty.
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Set once the community server has said this client is too old to upload (HTTP 426, or the start-up check): from then on no
    /// upload is even tried, until the meter has been updated and restarted. Holds the version the server asks for.</summary>
    public static string? RequiredVersion { get; private set; }

    /// <summary>True while uploads are switched off because the client is outdated.</summary>
    public static bool IsBlocked => RequiredVersion is not null;

    /// <summary>Raised once when the client turns out to be outdated (with the version it should be). Not raised on the UI thread.</summary>
    public static event Action<string>? ClientOutdated;

    /// <summary>Raised when a block turns out to be gone (the server allows this version after all), so the UI can take its warning back.</summary>
    public static event Action? ClientAllowed;

    private static DateTime _lastRecheck = DateTime.MinValue;

    private static void Unblock()
    {
        if (RequiredVersion is not null)
        {
            RequiredVersion = null;
            ClientAllowed?.Invoke();
        }
    }

    /// <summary>While blocked, asks the server again now and then (at most every 30 minutes), so a block that no longer applies is lifted
    /// without a restart.</summary>
    private static async Task RecheckIfDueAsync()
    {
        if (DateTime.UtcNow - _lastRecheck < TimeSpan.FromMinutes(30) || string.IsNullOrEmpty(_checkedVersion))
        {
            return;
        }

        _lastRecheck = DateTime.UtcNow;
        await CheckPolicyAsync(_checkedVersion);
    }

    private static string? _checkedVersion;

    private static void Block(string requiredVersion)
    {
        bool first = RequiredVersion is null;
        RequiredVersion = string.IsNullOrWhiteSpace(requiredVersion) ? "?" : requiredVersion;
        if (first)
        {
            ClientOutdated?.Invoke(RequiredVersion);
        }
    }

    private static UploadResult BlockedResult() =>
        UploadResult.Failed("Old client version, please update (" + RequiredVersion + "). No uploads are possible until you do.");

    /// <summary>The server's answer to an upload: 426 Upgrade Required switches the uploads off. Returns the failure to report.</summary>
    private static async Task<UploadResult> FailureOf(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode == 426)
        {
            string required = "?";
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("requiredVersion", out JsonElement v) && v.ValueKind == JsonValueKind.String)
                {
                    required = v.GetString() ?? "?";
                }
            }
            catch (JsonException)
            {
                // an answer we cannot read still means "update"
            }

            Block(required);
            return BlockedResult();
        }

        return UploadResult.Failed($"{(int)response.StatusCode} {response.ReasonPhrase}: {Truncate(body, 200)}");
    }

    /// <summary>Asks the community server right at start-up whether this version may upload, so a client that is too old learns it at once
    /// and not with its first fight. A server that cannot be reached changes nothing (the upload itself is checked as well).</summary>
    public static async Task CheckPolicyAsync(string version)
    {
        _checkedVersion = version;
        try
        {
            using HttpClient quick = new(new ServerReach.Handler()) { Timeout = TimeSpan.FromSeconds(8) };
            using JsonDocument doc = JsonDocument.Parse(await quick.GetStringAsync($"{ApiBaseUrl}/api/client-policy?version={Uri.EscapeDataString(version)}"));
            if (doc.RootElement.TryGetProperty("allowed", out JsonElement allowed) && allowed.ValueKind == JsonValueKind.False)
            {
                string required = doc.RootElement.TryGetProperty("requiredVersion", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "?" : "?";
                Block(required);
            }
            else if (doc.RootElement.TryGetProperty("allowed", out JsonElement ok) && ok.ValueKind == JsonValueKind.True)
            {
                Unblock();
            }
        }
        catch (Exception)
        {
            // offline or an older server: nothing to decide here
        }
    }

    /// <summary>Posts one encounter. Never throws - on any network/server failure a failed upload
    /// must not interrupt whatever the user is doing with a running boss fight. <see cref="UploadResult.Error"/>
    /// carries the actual reason (an HTTP status/body, or the exception message) so the UI can show
    /// something more useful than a blanket "unreachable", which was misleading for e.g. a rejected
    /// payload - per the user, not knowing whether/why an upload failed was itself the problem.</summary>
    public static async Task<UploadResult> SendAsync(EncounterUploadRequest payload)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            await RecheckIfDueAsync();
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
            HttpResponseMessage response = await PostEncounterAsync(json, zipped: true);
            // A server that cannot read zipped bodies (yet) answers 400 or 415: the same fight goes once more as plain JSON.
            if ((int)response.StatusCode is 400 or 415)
            {
                response.Dispose();
                response = await PostEncounterAsync(json, zipped: false);
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    return UploadResult.OkWith(await EncounterIdOfAsync(response));
                }

                return await FailureOf(response);
            }
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    /// <summary>A world boss with 700 players is 600 KB of JSON and about 80 KB zipped; on a slow uplink the plain body did not get through in 15 s (2026-10-31, Soul Ruler Kashapa).</summary>
    private static async Task<HttpResponseMessage> PostEncounterAsync(byte[] json, bool zipped)
    {
        ByteArrayContent content;
        if (zipped)
        {
            using var packed = new System.IO.MemoryStream();
            using (var gzip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(json, 0, json.Length);
            }

            content = new ByteArrayContent(packed.ToArray());
            content.Headers.ContentEncoding.Add("gzip");
        }
        else
        {
            content = new ByteArrayContent(json);
        }

        using (content)
        {
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            return await BossHttp.PostAsync($"{ApiBaseUrl}/api/uploads", content);
        }
    }

    /// <summary>The fight's id on the server from the answer of a boss upload (null when the answer names none, e.g. a fight held back for review).</summary>
    private static async Task<int?> EncounterIdOfAsync(HttpResponseMessage response)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.TryGetProperty("encounterId", out JsonElement id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Posts the paths of a boss fight for the replay (see <see cref="ReplayUploadRequest"/>). Same never-throws contract as <see cref="SendAsync"/>.</summary>
    public static async Task<UploadResult> SendReplayAsync(ReplayUploadRequest payload)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            using HttpResponseMessage response = await Http.PostAsJsonAsync($"{ApiBaseUrl}/api/uploads/replay", payload, JsonOptions);
            return response.IsSuccessStatusCode ? UploadResult.Ok : await FailureOf(response);
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    /// <summary>The paths the clients of a boss fight sent for the replay, merged by the server; empty when there are none or the server cannot be reached.</summary>
    public static async Task<IReadOnlyList<ServerReplayTrack>> GetReplayAsync(string serverFingerprint, int bossNpcId, DateTime startedAtUtc)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return Array.Empty<ServerReplayTrack>();
        }

        try
        {
            string url = $"{ApiBaseUrl}/api/replay?server={Uri.EscapeDataString(serverFingerprint)}&bossNpcId={bossNpcId}&start={Uri.EscapeDataString(startedAtUtc.ToString("o"))}";
            using JsonDocument doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            var list = new List<ServerReplayTrack>();
            if (doc.RootElement.TryGetProperty("tracks", out JsonElement tracks))
            {
                foreach (JsonElement t in tracks.EnumerateArray())
                {
                    list.Add(new ServerReplayTrack(
                        t.GetProperty("kind").GetString() ?? "", t.GetProperty("name").GetString() ?? "",
                        t.TryGetProperty("className", out JsonElement c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null, t.GetProperty("startMs").GetInt64(),
                        t.GetProperty("t").EnumerateArray().Select(v => v.GetInt32()).ToArray(), t.GetProperty("x").EnumerateArray().Select(v => v.GetInt32()).ToArray(),
                        t.GetProperty("y").EnumerateArray().Select(v => v.GetInt32()).ToArray(), t.TryGetProperty("sources", out JsonElement s) ? s.GetInt32() : 1));
                }
            }

            return list;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException or InvalidOperationException)
        {
            return Array.Empty<ServerReplayTrack>();
        }
    }

    /// <summary>Posts Aion 2 character profiles that have no boss fight to attach to. Same
    /// never-throws contract as <see cref="SendAsync"/>.</summary>
    public static async Task<UploadResult> SendProfilesAsync(ProfilesUploadRequest payload)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            using HttpResponseMessage response =
                await Http.PostAsJsonAsync($"{ApiBaseUrl}/api/uploads/profiles", payload, JsonOptions);
            if (response.IsSuccessStatusCode)
            {
                return UploadResult.Ok;
            }

            return await FailureOf(response);
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    /// <summary>Posts the login traffic of a legion member (see <see cref="LoginDumpUploadRequest"/>). Same never-throws contract as <see cref="SendAsync"/>.</summary>
    public static async Task<UploadResult> SendLoginDumpAsync(LoginDumpUploadRequest payload)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            using HttpResponseMessage response =
                await Http.PostAsJsonAsync($"{ApiBaseUrl}/api/uploads/login-dump", payload, JsonOptions);
            return response.IsSuccessStatusCode ? UploadResult.Ok : await FailureOf(response);
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    // A part is up to 8 MB of base64: on a slow line it needs more than the 15 s of the small calls.
    private static readonly HttpClient LogHttp = new(new ServerReach.Handler()) { Timeout = TimeSpan.FromSeconds(120) };

    /// <summary>Posts one part of a legion member's network log (see <see cref="NetworkLogPartRequest"/>). Same never-throws contract as <see cref="SendAsync"/>.</summary>
    public static async Task<UploadResult> SendNetworkLogPartAsync(NetworkLogPartRequest payload)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            using HttpResponseMessage response =
                await LogHttp.PostAsJsonAsync($"{ApiBaseUrl}/api/uploads/network-log", payload, JsonOptions);
            return response.IsSuccessStatusCode ? UploadResult.Ok : await FailureOf(response);
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    /// <summary>Posts a network report (see Aion2/Capture/NetworkReport.cs) the player has looked at and agreed to send. Same never-throws contract as <see cref="SendAsync"/>.</summary>
    public static Task<UploadResult> SendNetworkReportAsync(string json) => PostJsonAsync("/api/diagnostics/network", json);

    /// <summary>Posts a stat recording (see Aion2/StatRecording.cs) the player has looked at and agreed to send. Same never-throws contract as <see cref="SendAsync"/>.</summary>
    public static Task<UploadResult> SendStatRecordingAsync(string json) => PostJsonAsync("/api/uploads/stat-recording", json);

    private static async Task<UploadResult> PostJsonAsync(string path, string json)
    {
        if (!Ui.PrivacyConsent.CanUpload)
        {
            return UploadResult.Failed("The privacy policy is not accepted: nothing is uploaded.");
        }

        if (IsBlocked)
        {
            await RecheckIfDueAsync();
        }

        if (IsBlocked)
        {
            return BlockedResult();
        }

        try
        {
            using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Http.PostAsync($"{ApiBaseUrl}{path}", content);
            return response.IsSuccessStatusCode ? UploadResult.Ok : await FailureOf(response);
        }
        catch (Exception ex)
        {
            return UploadResult.Failed(ex.Message);
        }
    }

    private static string Truncate(string s, int maxLength) =>
        s.Length <= maxLength ? s : s[..maxLength] + "...";
}

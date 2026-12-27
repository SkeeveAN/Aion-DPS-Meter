using System.Net.Http;

namespace AionDPS.Upload;

/// <summary>
/// Knows whether aiondps.com can be reached. Every request of <see cref="UploadClient"/> goes through <see cref="Handler"/>: any answer, also a refusal, counts as reached; a connection that
/// fails or times out does not. After a failure the server is asked every five minutes until it answers, so a lasting failure is noticed (and its end too) without a boss fight in between.
/// Reported once it has lasted ten minutes: on 2026-12-27 the server's firewall kept a player out for hours and the program said nothing.
/// </summary>
public static class ServerReach
{
    /// <summary>The rule itself, without clock or network (self test).</summary>
    internal sealed class Watch
    {
        internal static readonly TimeSpan Lasting = TimeSpan.FromMinutes(10);
        private const int MinFailures = 3; // a computer that wakes up fails once or twice before its network is back
        private DateTime? _failingSince;
        private int _failures;

        /// <summary>Since when nothing gets through (UTC); null while all is well or the failure is too short to speak of.</summary>
        public DateTime? LostSince { get; private set; }

        public bool Failing => _failingSince is not null;

        /// <summary>Takes the outcome of a request; true when <see cref="LostSince"/> changed.</summary>
        public bool Note(bool reached, DateTime nowUtc)
        {
            if (reached)
            {
                bool wasLost = LostSince is not null;
                _failingSince = LostSince = null;
                _failures = 0;
                return wasLost;
            }

            _failingSince ??= nowUtc;
            _failures++;
            if (LostSince is not null || _failures < MinFailures || nowUtc - _failingSince < Lasting)
            {
                return false;
            }

            LostSince = _failingSince;
            return true;
        }
    }

    private static readonly TimeSpan ProbeEvery = TimeSpan.FromMinutes(5);
    private static readonly object Gate = new();
    private static readonly Watch State = new();
    private static bool _probing;

    /// <summary>Since when the server has not been reached (UTC), null while it is.</summary>
    public static DateTime? LostSince
    {
        get
        {
            lock (Gate)
            {
                return State.LostSince;
            }
        }
    }

    /// <summary>The last request did not get through.</summary>
    public static bool Failing
    {
        get
        {
            lock (Gate)
            {
                return State.Failing;
            }
        }
    }

    /// <summary>Raised when the server is lost (with the time) and when it is back (null). Not raised on the UI thread.</summary>
    public static event Action<DateTime?>? Changed;

    private static void Note(bool reached)
    {
        bool changed, probe;
        DateTime? since;
        lock (Gate)
        {
            changed = State.Note(reached, DateTime.UtcNow);
            since = State.LostSince;
            probe = !reached && !_probing;
            _probing |= probe;
        }

        if (changed)
        {
            Changed?.Invoke(since);
        }

        if (probe)
        {
            _ = ProbeAsync();
        }
    }

    private static async Task ProbeAsync()
    {
        while (true)
        {
            await Task.Delay(ProbeEvery).ConfigureAwait(false);
            lock (Gate)
            {
                // an upload got through in the meantime, or the privacy policy is no longer accepted: nothing to ask
                if (!State.Failing || !Ui.PrivacyConsent.CanUpload)
                {
                    _probing = false;
                    return;
                }
            }

            await UploadClient.CheckPolicyAsync(Update.AppVersion.Text).ConfigureAwait(false); // its answer comes back through the handler
        }
    }

    internal sealed class Handler() : DelegatingHandler(new HttpClientHandler())
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                Note(reached: true);
                return response;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) // the timeout of the client arrives as a cancellation
            {
                Note(reached: false);
                throw;
            }
        }
    }
}

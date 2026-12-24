using System.IO;
using System.Text.Json;

namespace AionDPS.Aion2.Capture;

/// <summary>
/// Writes captured segments as JSON lines and reads them back - the calibration fixture format.
/// One recorded fight from a real Aion 2 session is what turns opcodes.json from a template into
/// a working protocol, and the same file then becomes a regression test that replays without the
/// game. Payloads are base64; nothing but the game-server stream is ever in here.
/// </summary>
public static class SegmentRecording
{
    private sealed record Line(DateTime T, string From, string To, uint Seq, bool Server, string Data);

    /// <summary>One segment as a JSON line (no trailing newline).</summary>
    public static string Serialize(TcpSegment segment) =>
        JsonSerializer.Serialize(new Line(segment.Timestamp, segment.Source, segment.Destination, segment.Sequence, segment.FromServer, Convert.ToBase64String(segment.Payload.Span)));

    public sealed class Writer : IDisposable
    {
        private readonly StreamWriter _out;
        private readonly object _gate = new();

        public Writer(string path, bool append = false, bool autoFlush = true)
        {
            _out = new StreamWriter(path, append, new System.Text.UTF8Encoding(false), 64 * 1024) { AutoFlush = autoFlush };
        }

        public int Count { get; private set; }

        public void Write(TcpSegment segment)
        {
            string json = JsonSerializer.Serialize(new Line(segment.Timestamp, segment.Source, segment.Destination, segment.Sequence, segment.FromServer, Convert.ToBase64String(segment.Payload.Span)));
            lock (_gate)
            {
                _out.WriteLine(json);
                Count++;
            }
        }

        public void Flush()
        {
            lock (_gate)
            {
                _out.Flush();
            }
        }

        public void Dispose() => _out.Dispose();
    }

    public static IEnumerable<TcpSegment> Read(string path)
    {
        // Shared read/write: a recording that is still being written (the recorder keeps it open)
        // can be replayed while it grows.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || Parse(line) is not { } parsed)
            {
                continue;
            }

            yield return new TcpSegment(parsed.T, parsed.From, parsed.To, parsed.Seq, Convert.FromBase64String(parsed.Data), parsed.Server);
        }
    }

    /// <summary>Null for a line that is not whole: the program was ended while it wrote it.</summary>
    private static Line? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<Line>(line);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

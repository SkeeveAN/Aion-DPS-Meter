using System.Collections.Concurrent;
using AionDPS.History;

namespace AionDPS.Aion2;

/// <summary>
/// The running Kinah/AP ledger (see <see cref="WalletEngine"/> for the rules): the frame decoder drops the few frames it needs into a queue (a copy of a handful of opcodes, nothing more on the
/// decoder's thread), a tick of the program empties the queue on a worker thread, and the settled rows go to the history database (<see cref="WalletLog"/>). Local only, never uploaded.
/// Only the live capture switches it on (<see cref="Enabled"/>): replays of recordings, the self checks and the history builder do not write a ledger.
/// </summary>
public static class Aion2Ledger
{
    private sealed record Item(int Opcode, byte[]? Frame, DateTime At, int Zone);

    private const int MaxQueued = 40_000;
    private static readonly ConcurrentQueue<Item> Queue = new();
    private static readonly WalletEngine Engine = new() { Seed = WalletLog.LastBalances };
    private static int _running;
    private static int _queued;

    /// <summary>Set once by the running program (the game log start); the frames come only from the live capture's decoder.</summary>
    public static bool Enabled { get; set; }

    /// <summary>Called by the frame decoder for every frame (cheap for the ones that do not matter).</summary>
    public static void NoteFrame(int opcode, ReadOnlySpan<byte> frame, DateTime at, int zone)
    {
        if (!Enabled || !WalletEngine.IsRelevant(opcode) || Volatile.Read(ref _queued) > MaxQueued)
        {
            return;
        }

        Queue.Enqueue(new Item(opcode, WalletEngine.NeedsBytes(opcode) ? frame.ToArray() : null, at, zone));
        Interlocked.Increment(ref _queued);
    }

    /// <summary>The character the live stream belongs to (0 while unknown), for the name binding.</summary>
    public static (int CharId, int ServerId) Current => (Engine.CurrentCharacter, Engine.CurrentServer);

    /// <summary>One tick (every second, from the shared timer): works the queue off on a worker thread; a tick that finds the last one still running does nothing.</summary>
    public static void Pump(Func<(string Name, int ServerId, DateTime ReceivedAt)?>? localCharacter = null)
    {
        if (!Enabled || Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(() => CrashLog.GuardAsync("wallet ledger", () =>
        {
            try
            {
                Work(localCharacter);
            }
            finally
            {
                Volatile.Write(ref _running, 0);
            }

            return Task.CompletedTask;
        }));
    }

    private static DateTime _bindAt;

    private static void Work(Func<(string Name, int ServerId, DateTime ReceivedAt)?>? localCharacter)
    {
        DateTime last = default;
        while (Queue.TryDequeue(out Item? item))
        {
            Interlocked.Decrement(ref _queued);
            Engine.Feed(item.Opcode, item.Frame, item.At, item.Zone);
            last = item.At;
        }

        DateTime now = last == default ? DateTime.Now : last.Kind == DateTimeKind.Utc ? DateTime.UtcNow : DateTime.Now;
        List<WalletEntry> entries = Engine.Flush(now);
        List<WalletStorageReading> storage = Engine.TakeStorage();
        WalletLog.Write(entries, storage);

        // the name of the character: the own character record names it, the 0x43E3 frame gave the id (both come in the same login)
        (int charId, int server) = Current;
        // no comparison of the server ids: the ledger's id (the low part of the 0x43E3 id, e.g. 6144) and the server id of the own record (e.g. 1304) are two different numbers
        if (charId != 0 && localCharacter?.Invoke() is { } me && me.ReceivedAt != _bindAt)
        {
            _bindAt = me.ReceivedAt;
            WalletLog.NoteName(charId, server, me.Name);
        }
    }
}

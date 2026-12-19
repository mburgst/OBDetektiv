using OBDetektiv.Core;
namespace OBDetektiv.J2534;

// Internal boundary: native and scripted readers use the same receive loop.
// This is not a public arbitrary-command interface.
internal readonly record struct DriverRead(int Status, uint Count, uint Protocol, uint RxStatus,
    uint Size, uint ExtraIndex, byte[] Data);
internal readonly record struct DriverWrite(int Status, uint Count);
internal sealed class ExchangeFailure(string reason, string detail) : IOException(detail)
{
    internal string Reason { get; } = reason;
}
internal static class EngineExchange
{
    internal static byte[]? Run(Func<DriverWrite> write, Func<uint, DriverRead> read,
        Func<long> milliseconds, Action<int> pause, Func<byte[], UdsReplyKind> classify,
        int budgetMs, RouteRecorder? trace = null)
    {
        if (budgetMs is < 1 or > 4000) throw new ArgumentOutOfRangeException(nameof(budgetMs));
        var sent = write();
        if (sent.Status != 0) throw new ExchangeFailure("write-error", $"J2534 WriteMsgs: 0x{sent.Status:X8}");
        if (sent.Count != 1) throw new ExchangeFailure("write-count", "Keine eindeutige gesendete Nachricht.");
        trace?.Record(RouteEventKind.WriteAccepted);
        var start = milliseconds();
        int pending = 0;
        while (milliseconds() - start < budgetMs)
        {
            var remaining = budgetMs - (milliseconds() - start);
            if (remaining <= 0) break;
            var frame = read((uint)Math.Min(100L, remaining));
            // A driver can return after its requested timeout; do not accept a late response.
            if (frame.Status is not (0 or 9 or 16))
                throw new ExchangeFailure("read-error", $"J2534 ReadMsgs: 0x{frame.Status:X8}");
            if (frame.Count > 1 || (frame.Count != 0 && frame.Status != 0))
                throw new ExchangeFailure("read-count", "Inkonsistente ReadMsgs-Anzahl oder Status.");
            if (milliseconds() - start >= budgetMs) break;
            if (frame.Count == 0)
            {
                trace?.Record(RouteEventKind.EmptyRead, frame.Status);
                // Avoid a spin even when a driver returns timeout immediately.
                pause((int)Math.Min(5L, Math.Max(0L, budgetMs - (milliseconds() - start))));
                continue;
            }
            var bytes = EngineEnvelope.Extract(frame.Protocol, frame.RxStatus, frame.Size, frame.ExtraIndex, frame.Data);
            if (bytes is null) { trace?.Record(RouteEventKind.IgnoredEnvelope); continue; }
            var kind = classify(bytes);
            if (kind == UdsReplyKind.Unrelated) { trace?.Record(RouteEventKind.Unrelated); continue; }
            if (kind == UdsReplyKind.Pending)
            {
                trace?.Record(RouteEventKind.Pending);
                if (++pending > 8) throw new ExchangeFailure("pending-limit", "Zu viele Pending-Antworten; keine Wiederholung.");
                continue;
            }
            trace?.Record(RouteEventKind.FinalReply);
            return bytes;
        }
        trace?.Record(RouteEventKind.Deadline);
        return null;
    }
    internal static UdsReplyKind ClassifyRoute(byte[] b)
    {
        if (b.Length == 3 && b[0] == 0x7F && b[1] == 1)
            return b[2] == 0x78 ? UdsReplyKind.Pending : UdsReplyKind.Negative;
        return b.Length >= 1 && b[0] == 0x41 && (b.Length == 1 || b[1] == 0)
            ? UdsReplyKind.Positive : UdsReplyKind.Unrelated;
    }
}

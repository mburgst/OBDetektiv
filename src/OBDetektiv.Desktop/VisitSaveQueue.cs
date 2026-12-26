using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;

// This queue belongs to the UI thread. Only immutable snapshots cross to the worker.
internal sealed class VisitSaveQueue(Func<VisitSnapshot, long, VisitIndex> save, Action<VisitSession> completed)
{
    private readonly Queue<VisitSession> _pending = [];
    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Request(VisitSession visit)
    {
        if (!_pending.Contains(visit)) _pending.Enqueue(visit);
        if (Completion.IsCompleted) Completion = DrainAsync();
    }

    private async Task DrainAsync()
    {
        // Finish the current edit (including scenario codes and reference fields) before taking a snapshot.
        await Task.Yield();
        while (_pending.TryDequeue(out var visit))
        {
            if (visit.Persisted != null && !visit.IsDirty) continue;
            var snapshot = visit.Snapshot();
            var revision = visit.Persisted?.Revision ?? 0;
            var edits = visit.Edits;
            try
            {
                var index = await Task.Run(() => save(snapshot, revision));
                visit.MarkStored(index, edits);
                visit.SaveError = null;
            }
            catch (Exception ex)
            {
                // A failed visit stays dirty. Other profiles must still be written.
                visit.SaveError = ex.Message;
            }
            completed(visit);
        }
    }
}

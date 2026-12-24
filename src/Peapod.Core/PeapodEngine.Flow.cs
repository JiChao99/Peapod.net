namespace Peapod.Core;

public sealed partial class PeapodEngine
{
    private int _flowSeq;
    private readonly List<FlowStep> _flowSteps = [];
    private const int MaxFlowSteps = 60;

    internal void RecordFlowOpLocked(Operation op, string source, int recSeq, string recDir)
    {
        _flowSeq++;
        var step = new FlowStep
        {
            Seq = _flowSeq,
            At = DateTime.UtcNow,
            Source = source,
            Operation = op,
            RecSeq = recSeq,
            RecDir = recDir,
        };
        if (_pages.TryGetValue(_primaryId, out var primary))
        {
            step.Url = primary.Url;
        }
        step.Pages = FlowSnapshotsLocked();
        _flowSteps.Add(step);
        if (_flowSteps.Count > MaxFlowSteps)
        {
            _flowSteps.RemoveRange(0, _flowSteps.Count - MaxFlowSteps);
        }
    }

    internal void RecordFlowNavigationLocked(string url)
    {
        _flowSeq++;
        var step = new FlowStep
        {
            Seq = _flowSeq,
            At = DateTime.UtcNow,
            Source = "guest",
            Operation = new Operation
            {
                Type = "navigate",
                Anchor = new Anchor("url", url),
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            },
            Url = url,
        };
        step.Pages = FlowSnapshotsLocked();
        _flowSteps.Add(step);
        if (_flowSteps.Count > MaxFlowSteps)
        {
            _flowSteps.RemoveRange(0, _flowSteps.Count - MaxFlowSteps);
        }
    }

    private List<FlowPageSnapshot> FlowSnapshotsLocked()
    {
        var output = new List<FlowPageSnapshot>(_order.Count);
        PageRecord? primary = null;
        if (_pages.TryGetValue(_primaryId, out var pr) && !pr.Closed)
        {
            primary = pr;
        }
        foreach (var id in _order)
        {
            if (!_pages.TryGetValue(id, out var p) || p.Closed)
            {
                continue;
            }
            var pending = p.Queue.Count + p.Queue.InFlight + (p.Replaying ? 1 : 0);
            var snap = new FlowPageSnapshot
            {
                Id = p.Id,
                Name = p.Name,
                Url = p.Url,
                Status = p.Status,
                IsPrimary = p.IsPrimary,
                SyncOn = p.SyncOn,
                Syncing = p.Status == "ready" && pending > 0,
                Pending = pending,
            };
            if (primary is not null && !p.IsPrimary && p.SyncOn && p.Status == "ready" && p.PendingNav.Length == 0 && pending == 0)
            {
                var want = NavFollow.MapNavigation(primary.Base, p.Base, primary.Url);
                if (want.Length > 0 && !string.Equals(want.TrimEnd('/'), p.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                {
                    snap.Diverged = true;
                }
            }
            output.Add(snap);
        }
        return output;
    }

    public List<FlowStep> FlowStepsSnapshot()
    {
        lock (_mu)
        {
            var output = new List<FlowStep>(_flowSteps.Count);
            foreach (var step in _flowSteps)
            {
                output.Add(new FlowStep
                {
                    Seq = step.Seq,
                    At = step.At,
                    Source = step.Source,
                    Operation = step.Operation,
                    Url = step.Url,
                    RecSeq = step.RecSeq,
                    RecDir = step.RecDir,
                    Pages = step.Pages.Select(p => new FlowPageSnapshot
                    {
                        Id = p.Id,
                        Name = p.Name,
                        Url = p.Url,
                        Status = p.Status,
                        IsPrimary = p.IsPrimary,
                        SyncOn = p.SyncOn,
                        Syncing = p.Syncing,
                        Pending = p.Pending,
                        Diverged = p.Diverged,
                    }).ToList(),
                });
            }
            return output;
        }
    }
}

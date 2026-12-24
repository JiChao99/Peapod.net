namespace Peapod.Core;

/// <summary>
/// 一页的有序回放队列（对应 Go 版 syncqueue.go 的 opQueue）：
/// 连续 input/scroll 且锚点相同的尾部操作会合并为最新值，连续操作按 delay 节流，
/// 离散操作（click/change/select/submit）与导航屏障立即出队。
/// </summary>
public sealed class OperationQueue
{
    private readonly object _gate = new();
    private readonly List<Operation> _ops = [];
    private readonly TimeSpan _delay;
    private TaskCompletionSource<bool>? _waiter;
    private bool _closed;
    private DateTime _lastStream = DateTime.MinValue;
    private int _inFlight;

    public OperationQueue(TimeSpan delay)
    {
        _delay = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
    }

    public bool Push(Operation op)
    {
        TaskCompletionSource<bool>? wake = null;
        lock (_gate)
        {
            if (_closed)
            {
                return false;
            }
            if (IsContinuous(op) && _ops.Count > 0)
            {
                var tail = _ops[^1];
                if (tail.Type == op.Type && tail.Anchor == op.Anchor)
                {
                    _ops[^1] = op;
                    return true;
                }
            }
            if (_ops.Count >= 256)
            {
                return false;
            }
            _ops.Add(op);
            wake = _waiter;
            _waiter = null;
        }
        wake?.TrySetResult(true);
        return true;
    }

    /// <summary>等待并取出下一个操作；队列关闭且排空后返回 null。</summary>
    public async Task<Operation?> PopAsync(CancellationToken ct = default)
    {
        while (true)
        {
            Task waitTask;
            TimeSpan delay = TimeSpan.Zero;
            Operation? op = null;
            lock (_gate)
            {
                if (_ops.Count == 0)
                {
                    if (_closed)
                    {
                        return null;
                    }
                    _waiter ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    waitTask = _waiter.Task;
                }
                else
                {
                    op = _ops[0];
                    if (_delay > TimeSpan.Zero && !_closed && IsContinuous(op))
                    {
                        var remaining = _delay - (DateTime.UtcNow - _lastStream);
                        if (remaining > TimeSpan.Zero)
                        {
                            delay = remaining;
                            waitTask = Task.Delay(remaining, ct);
                        }
                        else
                        {
                            waitTask = Task.CompletedTask;
                        }
                    }
                    else
                    {
                        waitTask = Task.CompletedTask;
                    }
                    if (delay == TimeSpan.Zero)
                    {
                        _ops.RemoveAt(0);
                        _inFlight++;
                        if (IsContinuous(op))
                        {
                            _lastStream = DateTime.UtcNow;
                        }
                        return op;
                    }
                }
            }
            await waitTask.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _ops.Count;
            }
        }
    }

    /// <summary>已出队但尚未执行完成的操作数（供稳定判定等待在途操作）。</summary>
    public int InFlight
    {
        get
        {
            lock (_gate)
            {
                return _inFlight;
            }
        }
    }

    /// <summary>标记一个已出队的操作执行完成。</summary>
    public void Done()
    {
        lock (_gate)
        {
            if (_inFlight > 0)
            {
                _inFlight--;
            }
        }
    }

    public void Close()
    {
        TaskCompletionSource<bool>? wake;
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }
            _closed = true;
            wake = _waiter;
            _waiter = null;
        }
        wake?.TrySetResult(true);
    }

    private static bool IsContinuous(Operation op) => op.Type is "input" or "scroll";
}

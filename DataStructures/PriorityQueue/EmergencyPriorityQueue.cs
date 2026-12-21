using IstanbulDisasterSimulator.Models;

namespace IstanbulDisasterSimulator.DataStructures.PriorityQueue;

public sealed class EmergencyPriorityQueue
{
    private readonly List<HelpRequest> _heap = new();
    public int Count => _heap.Count;
    public void Clear() => _heap.Clear();

    public void Insert(HelpRequest request) { _heap.Add(request); SiftUp(_heap.Count - 1); }

    public bool TryExtractMax(out HelpRequest? request)
    {
        if (_heap.Count == 0) { request = null; return false; }
        request = _heap[0];
        int last = _heap.Count - 1;
        _heap[0] = _heap[last];
        _heap.RemoveAt(last);
        if (_heap.Count > 0) SiftDown(0);
        return true;
    }

    public List<HelpRequest> SnapshotOrdered()
    {
        var copy = new List<HelpRequest>(_heap);
        var ordered = new List<HelpRequest>(copy.Count);
        var temp = new EmergencyPriorityQueue();
        foreach (var item in copy) temp.Insert(item);
        while (temp.TryExtractMax(out var next) && next is not null) ordered.Add(next);
        return ordered;
    }

    private static bool IsHigherPriority(HelpRequest a, HelpRequest b) =>
        a.Urgency != b.Urgency ? a.Urgency > b.Urgency : a.CreatedAtUtc < b.CreatedAtUtc;

    private void SiftUp(int idx)
    {
        while (idx > 0)
        {
            int parent = (idx - 1) / 2;
            if (!IsHigherPriority(_heap[idx], _heap[parent])) break;
            (_heap[idx], _heap[parent]) = (_heap[parent], _heap[idx]);
            idx = parent;
        }
    }

    private void SiftDown(int idx)
    {
        int n = _heap.Count;
        while (true)
        {
            int left = 2 * idx + 1, right = 2 * idx + 2, best = idx;
            if (left < n && IsHigherPriority(_heap[left], _heap[best])) best = left;
            if (right < n && IsHigherPriority(_heap[right], _heap[best])) best = right;
            if (best == idx) break;
            (_heap[idx], _heap[best]) = (_heap[best], _heap[idx]);
            idx = best;
        }
    }
}

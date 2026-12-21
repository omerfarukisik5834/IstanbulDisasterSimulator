namespace IstanbulDisasterSimulator.DataStructures.PriorityQueue;

/// Elle yazılmış ikili min-yığın (priority = double, value = int). Dijkstra için.
/// Insert/ExtractMin: O(log n). Aynı düğüm tekrar eklenebilir (lazy deletion).
public sealed class BinaryMinHeap
{
    private double[] _prio = new double[1024];
    private int[] _val = new int[1024];
    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Push(double priority, int value)
    {
        if (Count == _prio.Length) { Array.Resize(ref _prio, Count * 2); Array.Resize(ref _val, Count * 2); }
        int i = Count++;
        while (i > 0)
        {
            int p = (i - 1) / 2;
            if (_prio[p] <= priority) break;
            _prio[i] = _prio[p]; _val[i] = _val[p]; i = p;
        }
        _prio[i] = priority; _val[i] = value;
    }

    public (double priority, int value) Pop()
    {
        if (Count == 0) throw new InvalidOperationException("Yığın boş.");
        var top = (_prio[0], _val[0]);
        Count--;
        if (Count > 0)
        {
            double lp = _prio[Count]; int lv = _val[Count]; int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= Count) break;
                if (c + 1 < Count && _prio[c + 1] < _prio[c]) c++;
                if (_prio[c] >= lp) break;
                _prio[i] = _prio[c]; _val[i] = _val[c]; i = c;
            }
            _prio[i] = lp; _val[i] = lv;
        }
        return top;
    }
}

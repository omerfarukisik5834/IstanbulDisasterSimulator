namespace IstanbulDisasterSimulator.DataStructures.Queues;

public sealed class RequestQueue<T>
{
    private sealed class QueueNode
    {
        public T Value;
        public QueueNode? Next;
        public QueueNode(T value) => Value = value;
    }

    private QueueNode? _head;
    private QueueNode? _tail;
    public int Count { get; private set; }

    public void Clear() { _head = null; _tail = null; Count = 0; }

    public void Enqueue(T item)
    {
        var node = new QueueNode(item);
        if (_tail is null) _head = _tail = node;
        else { _tail.Next = node; _tail = node; }
        Count++;
    }

    public bool TryDequeue(out T? item)
    {
        if (_head is null) { item = default; return false; }
        item = _head.Value;
        _head = _head.Next;
        if (_head is null) _tail = null;
        Count--;
        return true;
    }

    public List<T> ToList()
    {
        var list = new List<T>(Count);
        var cur = _head;
        while (cur is not null) { list.Add(cur.Value); cur = cur.Next; }
        return list;
    }
}

namespace IstanbulDisasterSimulator.DataStructures.Stack;

public sealed class ActionStack<T>
{
    private T[] _items;
    private int _top;

    public ActionStack(int capacity = 32) { _items = new T[Math.Max(4, capacity)]; _top = 0; }
    public int Count => _top;
    public void Clear() => _top = 0;

    public void Push(T item)
    {
        if (_top == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        _items[_top++] = item;
    }

    public bool TryPop(out T? item)
    {
        if (_top == 0) { item = default; return false; }
        item = _items[--_top];
        _items[_top] = default!;
        return true;
    }
}

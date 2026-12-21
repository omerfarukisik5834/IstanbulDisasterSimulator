namespace IstanbulDisasterSimulator.DataStructures.Trees;

public sealed class AvlTree<TValue>
{
    private sealed class AvlNode
    {
        public int Key;
        public TValue Value;
        public int Height;
        public AvlNode? Left;
        public AvlNode? Right;

        public AvlNode(int key, TValue value)
        {
            Key = key;
            Value = value;
            Height = 1;
        }
    }

    private AvlNode? _root;
    public int Count { get; private set; }

    public void Clear()
    {
        _root = null;
        Count = 0;
    }

    private static int Height(AvlNode? n) => n?.Height ?? 0;
    public int GetBalanceFactor(int key) => BalanceFactor(FindNode(_root, key));
    private static int BalanceFactor(AvlNode? n) => n is null ? 0 : Height(n.Left) - Height(n.Right);
    private static void UpdateHeight(AvlNode n) => n.Height = 1 + Math.Max(Height(n.Left), Height(n.Right));

    private static AvlNode RotateRight(AvlNode y)
    {
        var x = y.Left!;
        var t2 = x.Right;
        x.Right = y;
        y.Left = t2;
        UpdateHeight(y);
        UpdateHeight(x);
        return x;
    }

    private static AvlNode RotateLeft(AvlNode x)
    {
        var y = x.Right!;
        var t2 = y.Left;
        y.Left = x;
        x.Right = t2;
        UpdateHeight(x);
        UpdateHeight(y);
        return y;
    }

    private static AvlNode Rebalance(AvlNode node)
    {
        UpdateHeight(node);
        int bf = BalanceFactor(node);
        if (bf > 1)
        {
            if (BalanceFactor(node.Left) < 0) node.Left = RotateLeft(node.Left!);
            return RotateRight(node);
        }
        if (bf < -1)
        {
            if (BalanceFactor(node.Right) > 0) node.Right = RotateRight(node.Right!);
            return RotateLeft(node);
        }
        return node;
    }

    public void Insert(int key, TValue value)
    {
        bool inserted = false;
        _root = InsertRec(_root, key, value, ref inserted);
        if (inserted) Count++;
    }

    private static AvlNode InsertRec(AvlNode? node, int key, TValue value, ref bool inserted)
    {
        if (node is null) { inserted = true; return new AvlNode(key, value); }
        if (key < node.Key) node.Left = InsertRec(node.Left, key, value, ref inserted);
        else if (key > node.Key) node.Right = InsertRec(node.Right, key, value, ref inserted);
        else node.Value = value;
        return Rebalance(node);
    }

    public bool TrySearch(int key, out TValue? value)
    {
        var n = FindNode(_root, key);
        if (n is null) { value = default; return false; }
        value = n.Value;
        return true;
    }

    private static AvlNode? FindNode(AvlNode? node, int key)
    {
        while (node is not null)
        {
            if (key == node.Key) return node;
            node = key < node.Key ? node.Left : node.Right;
        }
        return null;
    }

    public bool Delete(int key)
    {
        bool removed = false;
        _root = DeleteRec(_root, key, ref removed);
        if (removed) Count--;
        return removed;
    }

    private static AvlNode? DeleteRec(AvlNode? node, int key, ref bool removed)
    {
        if (node is null) return null;
        if (key < node.Key) node.Left = DeleteRec(node.Left, key, ref removed);
        else if (key > node.Key) node.Right = DeleteRec(node.Right, key, ref removed);
        else
        {
            removed = true;
            if (node.Left is null || node.Right is null) return node.Left ?? node.Right;
            var minRight = MinValueNode(node.Right);
            node.Key = minRight.Key;
            node.Value = minRight.Value;
            node.Right = DeleteRec(node.Right, minRight.Key, ref removed);
        }
        return Rebalance(node);
    }

    private static AvlNode MinValueNode(AvlNode node)
    {
        var cur = node;
        while (cur.Left is not null) cur = cur.Left;
        return cur;
    }

    public List<TValue> InOrderValues()
    {
        var result = new List<TValue>(Count);
        InOrderRec(_root, result);
        return result;
    }

    private static void InOrderRec(AvlNode? node, List<TValue> result)
    {
        if (node is null) return;
        InOrderRec(node.Left, result);
        result.Add(node.Value);
        InOrderRec(node.Right, result);
    }
}

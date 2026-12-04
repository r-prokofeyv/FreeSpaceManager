namespace FreeSpaceManager.Windows.Scanning;

/// <summary>
/// Work-stealing deque: the owner takes from the "tail" (LIFO: depth-first traversal, locality),
/// other threads steal from the "head" (large subtrees closer to the root). A short lock per deque.
/// </summary>
internal sealed class WorkDeque<T>
{
    private readonly Lock _lock = new();
    private T[] _items = new T[64];
    private int _head;
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void PushBottom(T item)
    {
        lock (_lock)
        {
            if (_count == _items.Length)
            {
                var bigger = new T[_items.Length * 2];
                for (int i = 0; i < _count; i++)
                {
                    bigger[i] = _items[(_head + i) % _items.Length];
                }

                _items = bigger;
                _head = 0;
            }

            _items[(_head + _count) % _items.Length] = item;
            _count++;
        }
    }

    public bool TryPopBottom(out T item)
    {
        lock (_lock)
        {
            if (_count == 0)
            {
                item = default!;
                return false;
            }

            _count--;
            int index = (_head + _count) % _items.Length;
            item = _items[index];
            _items[index] = default!;
            return true;
        }
    }

    public bool TrySteal(out T item)
    {
        if (Volatile.Read(ref _count) == 0)
        {
            item = default!;
            return false;
        }

        lock (_lock)
        {
            if (_count == 0)
            {
                item = default!;
                return false;
            }

            item = _items[_head];
            _items[_head] = default!;
            _head = (_head + 1) % _items.Length;
            _count--;
            return true;
        }
    }
}

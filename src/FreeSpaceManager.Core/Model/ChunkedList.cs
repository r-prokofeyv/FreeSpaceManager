using System.Runtime.CompilerServices;

namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Растущий массив из чанков ≤ 64 КБ: без копирования при росте и без фрагментации LOH (03 §5.1).
/// Не потокобезопасен.
/// </summary>
internal sealed class ChunkedList<T>
    where T : struct
{
    private const int MaxChunkBytes = 64 * 1024;

    private readonly int _shift;
    private readonly int _mask;
    private T[][] _chunks = new T[16][];
    private int _chunkCount;

    public ChunkedList()
    {
        int size = Unsafe.SizeOf<T>();
        int elements = 1;
        while (elements * 2 * size <= MaxChunkBytes)
        {
            elements *= 2;
        }

        _shift = System.Numerics.BitOperations.Log2((uint)elements);
        _mask = elements - 1;
    }

    public int Count { get; private set; }

    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ref _chunks[index >> _shift][index & _mask];
    }

    public int Add(in T item)
    {
        int index = Count;
        int chunk = index >> _shift;
        if (chunk == _chunkCount)
        {
            if (_chunkCount == _chunks.Length)
            {
                Array.Resize(ref _chunks, _chunks.Length * 2);
            }

            _chunks[_chunkCount++] = new T[_mask + 1];
        }

        _chunks[chunk][index & _mask] = item;
        Count = index + 1;
        return index;
    }
}

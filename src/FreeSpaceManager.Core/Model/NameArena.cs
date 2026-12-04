namespace FreeSpaceManager.Core.Model;

/// <summary>UTF-16 name arena: chunks of 32,768 characters (64 KB), a name never crosses a chunk boundary.</summary>
internal sealed class NameArena
{
    internal const int ChunkChars = 32 * 1024;
    private const int Shift = 15;

    private char[][] _chunks = new char[16][];
    private int _chunkCount;
    private int _used = ChunkChars; // current chunk is "full" → the first Append creates a chunk

    /// <summary>Total characters used (for memory estimate).</summary>
    public long TotalChars { get; private set; }

    public int Append(ReadOnlySpan<char> name)
    {
        if (name.Length > ChunkChars)
        {
            throw new ArgumentException("Name is too long.", nameof(name));
        }

        if (_used + name.Length > ChunkChars)
        {
            if (_chunkCount == _chunks.Length)
            {
                Array.Resize(ref _chunks, _chunks.Length * 2);
            }

            _chunks[_chunkCount++] = new char[ChunkChars];
            _used = 0;
        }

        int offset = ((_chunkCount - 1) << Shift) + _used;
        name.CopyTo(_chunks[_chunkCount - 1].AsSpan(_used));
        _used += name.Length;
        TotalChars += name.Length;
        return offset;
    }

    public ReadOnlySpan<char> Get(int offset, int length) =>
        _chunks[offset >> Shift].AsSpan(offset & (ChunkChars - 1), length);
}

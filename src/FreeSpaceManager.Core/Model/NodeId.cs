namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Стабильная ссылка на узел <see cref="FileTree"/> (03 §5.1, ADR-016): индекс слота + generation.
/// Ссылка недействительна, если слот освобождён (generation изменился).
/// </summary>
public readonly record struct NodeId(int Index, int Generation)
{
    /// <summary>Отсутствие узла.</summary>
    public static NodeId None { get; } = new(-1, -1);

    public bool IsNone => Index < 0;

    public override string ToString() => IsNone ? "None" : $"#{Index}.{Generation}";
}

using System.Diagnostics.CodeAnalysis;

namespace FreeSpaceManager.Core;

/// <summary>Outcome of <see cref="ErrorBoundary.RunAsync{T}"/>: the value, or the exception the work threw.</summary>
/// <typeparam name="T">What the work produces.</typeparam>
public readonly record struct Attempt<T>(T? Value, Exception? Error)
{
    [MemberNotNullWhen(true, nameof(Error))]
    [MemberNotNullWhen(false, nameof(Value))]
    public bool Failed => Error is not null;
}

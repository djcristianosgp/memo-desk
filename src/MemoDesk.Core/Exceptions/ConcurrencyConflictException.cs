using MemoDesk.Core.Entities;

namespace MemoDesk.Core.Exceptions;

public sealed class ConcurrencyConflictException : Exception
{
    public MemoItem? CurrentDatabaseItem { get; }
    public string? AttemptedTitle { get; }
    public string? AttemptedContent { get; }

    public ConcurrencyConflictException(
        string message,
        MemoItem? currentDatabaseItem = null,
        string? attemptedTitle = null,
        string? attemptedContent = null)
        : base(message)
    {
        CurrentDatabaseItem = currentDatabaseItem;
        AttemptedTitle = attemptedTitle;
        AttemptedContent = attemptedContent;
    }
}

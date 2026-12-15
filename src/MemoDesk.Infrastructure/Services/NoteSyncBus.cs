using MemoDesk.Core.Interfaces;

namespace MemoDesk.Infrastructure.Services;

public sealed class NoteSyncBus : INoteSyncBus
{
    public event EventHandler<NoteChangedEventArgs>? NoteChanged;

    public void Publish(Guid noteId, NoteChangeKind kind, string source = "app")
    {
        NoteChanged?.Invoke(this, new NoteChangedEventArgs(noteId, kind, source));
    }
}

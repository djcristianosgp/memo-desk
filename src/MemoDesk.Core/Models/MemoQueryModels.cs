using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Models;

public sealed record MemoQueryFilter
{
    public string? SearchText { get; init; }
    public MemoItemType? Type { get; init; }
    public Guid? CategoryId { get; init; }
    public bool? IsFavorite { get; init; }
    public bool? IsArchived { get; init; } = false;
    public bool? IsDeleted { get; init; } = false;
    public bool? IsWidgetOpen { get; init; }
    public bool? IsShared { get; init; }
    public MemoTaskStatus? TaskStatus { get; init; }
    public bool SortByCreatedDesc { get; init; }
}

public sealed record DashboardStats(
    int TotalActiveNotes,
    int PendingTasksCount,
    int CompletedTasksCount,
    int OpenWidgetsCount,
    int ChecklistsCount,
    int FavoritesCount,
    int ArchivedCount,
    int SharedCount);

public sealed record NoteColorScheme(
    NoteColorPreset Preset,
    string Name,
    string BackgroundHex,
    string HeaderHex,
    string TextHex);

public static class NoteColorPalette
{
    public static readonly IReadOnlyList<NoteColorScheme> Presets =
    [
        new(NoteColorPreset.Yellow, "Amarelo", "#FEF9C3", "#FEF08A", "#422006"),
        new(NoteColorPreset.Blue, "Azul", "#E0F2FE", "#BAE6FD", "#0C4A6E"),
        new(NoteColorPreset.Green, "Verde", "#DCFCE7", "#BBF7D0", "#14532D"),
        new(NoteColorPreset.Pink, "Rosa", "#FCE7F3", "#FBCFE8", "#500724"),
        new(NoteColorPreset.Custom, "Violeta", "#EDE9FE", "#DDD6FE", "#2E1065")
    ];

    public static NoteColorScheme GetScheme(NoteColorPreset preset) =>
        Presets.FirstOrDefault(p => p.Preset == preset) ?? Presets[0];
}

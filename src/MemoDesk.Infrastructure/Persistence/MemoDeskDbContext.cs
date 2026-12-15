using MemoDesk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Persistence;

public sealed class MemoDeskDbContext(DbContextOptions<MemoDeskDbContext> options) : DbContext(options)
{
    public DbSet<MemoItem> MemoItems => Set<MemoItem>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<MemoAttachment> MemoAttachments => Set<MemoAttachment>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<NoteShareGrant> NoteShareGrants => Set<NoteShareGrant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
            entity.Property(e => e.ColorHex).IsRequired().HasMaxLength(16);
            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<MemoItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(300);
            entity.Property(e => e.Tags).HasMaxLength(500);
            entity.Property(e => e.BackgroundHex).HasMaxLength(16);
            entity.Property(e => e.HeaderHex).HasMaxLength(16);
            entity.Property(e => e.TextHex).HasMaxLength(16);
            entity.Property(e => e.FontFamily).HasMaxLength(80);
            entity.Property(e => e.ShareToken).HasMaxLength(128);
            entity.Property(e => e.Version).IsConcurrencyToken();

            entity.HasOne(e => e.Category)
                .WithMany(c => c.Items)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => e.IsDeleted);
            entity.HasIndex(e => e.IsArchived);
            entity.HasIndex(e => e.IsWidgetOpen);
            entity.HasIndex(e => e.IsShared);
            entity.HasIndex(e => e.UpdatedAtUtc);
        });

        modelBuilder.Entity<ChecklistItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Text).IsRequired().HasMaxLength(500);
            entity.HasOne(e => e.MemoItem)
                .WithMany(m => m.ChecklistItems)
                .HasForeignKey(e => e.MemoItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemoAttachment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FileName).IsRequired().HasMaxLength(260);
            entity.Property(e => e.StoredRelativePath).IsRequired().HasMaxLength(500);
            entity.Property(e => e.ContentType).HasMaxLength(120);
            entity.HasOne(e => e.MemoItem)
                .WithMany(m => m.Attachments)
                .HasForeignKey(e => e.MemoItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatConversation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.HasIndex(e => e.PeerId);
            entity.HasIndex(e => e.LastMessageAtUtc);
        });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SenderName).IsRequired().HasMaxLength(120);
            entity.HasOne(e => e.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(e => e.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.SentAtUtc);
        });

        modelBuilder.Entity<NoteShareGrant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.NoteId, e.ConversationId });
        });
    }
}

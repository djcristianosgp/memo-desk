using MemoDesk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Persistence;

public sealed class MemoDeskDbContext(DbContextOptions<MemoDeskDbContext> options) : DbContext(options)
{
    public DbSet<MemoItem> MemoItems => Set<MemoItem>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<MemoAttachment> MemoAttachments => Set<MemoAttachment>();
    public DbSet<ChatContact> ChatContacts => Set<ChatContact>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatConversationMember> ChatConversationMembers => Set<ChatConversationMember>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatMessageReceipt> ChatMessageReceipts => Set<ChatMessageReceipt>();
    public DbSet<ChatAttachment> ChatAttachments => Set<ChatAttachment>();
    public DbSet<ChatOutbox> ChatOutboxEntries => Set<ChatOutbox>();
    public DbSet<ChatReaction> ChatReactions => Set<ChatReaction>();
    public DbSet<ChatPinnedMessage> ChatPinnedMessages => Set<ChatPinnedMessage>();
    public DbSet<NoteShareGrant> NoteShareGrants => Set<NoteShareGrant>();
    public DbSet<Reminder> Reminders => Set<Reminder>();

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

        modelBuilder.Entity<ChatContact>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.PeerId).IsUnique();
            entity.Property(e => e.DisplayName).IsRequired().HasMaxLength(160);
            entity.Property(e => e.Fingerprint).HasMaxLength(80);
        });

        modelBuilder.Entity<ChatConversation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.HasIndex(e => e.PeerId);
            entity.HasIndex(e => e.LastMessageAtUtc);
            entity.HasIndex(e => e.Type);
        });

        modelBuilder.Entity<ChatConversationMember>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.ConversationId, e.PeerId }).IsUnique();
            entity.HasOne(e => e.Conversation)
                .WithMany(c => c.Members)
                .HasForeignKey(e => e.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SenderName).IsRequired().HasMaxLength(120);
            entity.HasOne(e => e.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(e => e.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ConversationId, e.SentAtUtc });
        });

        modelBuilder.Entity<ChatMessageReceipt>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.MessageId, e.RecipientPeerId }).IsUnique();
            entity.HasOne(e => e.Message)
                .WithMany(m => m.Receipts)
                .HasForeignKey(e => e.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatAttachment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Message)
                .WithMany(m => m.Attachments)
                .HasForeignKey(e => e.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatOutbox>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.Status, e.NextAttemptAtUtc });
        });

        modelBuilder.Entity<ChatReaction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.MessageId, e.PeerId, e.Reaction }).IsUnique();
            entity.HasOne(e => e.Message)
                .WithMany(m => m.Reactions)
                .HasForeignKey(e => e.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatPinnedMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.ConversationId, e.MessageId }).IsUnique();
            entity.HasOne(e => e.Conversation)
                .WithMany(c => c.PinnedMessages)
                .HasForeignKey(e => e.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NoteShareGrant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.NoteId, e.ConversationId });
        });

        modelBuilder.Entity<Reminder>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.HasIndex(e => new { e.IsCompleted, e.RemindAtUtc });
        });
    }
}

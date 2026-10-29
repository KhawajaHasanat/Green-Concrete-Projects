using Microsoft.EntityFrameworkCore;
using WhatsAppWebhook.Models;

namespace WhatsAppWebhook.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Contact> Contacts { get; set; }
    public DbSet<Message> Messages { get; set; }
    public DbSet<Ticket> Tickets { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ── Contacts ──────────────────────────────────────────────────────────
        modelBuilder.Entity<Contact>(entity =>
        {
            entity.ToTable("Contacts");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.PhoneNumber).IsUnique();
            entity.HasIndex(e => e.WhatsAppId);

            entity.Property(e => e.PhoneNumber).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.WhatsAppId).HasMaxLength(50);
            entity.Property(e => e.FirstContactAt).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(e => e.LastContactAt).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(e => e.IsActive).HasDefaultValue(true);
        });

        // ── Messages ──────────────────────────────────────────────────────────
        modelBuilder.Entity<Message>(entity =>
        {
            entity.ToTable("Messages");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.WhatsAppMessageId);
            entity.HasIndex(e => e.ReceivedAt);
            entity.HasIndex(e => e.ContactId);

            entity.Property(e => e.WhatsAppMessageId).HasMaxLength(100);
            entity.Property(e => e.FromNumber).IsRequired().HasMaxLength(20);
            entity.Property(e => e.ToNumber).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Body).IsRequired();
            entity.Property(e => e.MessageType).HasMaxLength(20).HasDefaultValue("text");
            entity.Property(e => e.Direction).HasMaxLength(20).HasDefaultValue("incoming");
            entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue("received");
            entity.Property(e => e.ReceivedAt).HasDefaultValueSql("GETUTCDATE()");

            // Relationship
            entity.HasOne(m => m.Contact)
                  .WithMany(c => c.Messages)
                  .HasForeignKey(m => m.ContactId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Tickets ───────────────────────────────────────────────────────────
        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.ToTable("Tickets");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TicketNumber).IsUnique();
            entity.HasIndex(e => e.PhoneNumber);
            entity.HasIndex(e => e.CreatedAt);

            entity.Property(e => e.TicketNumber).IsRequired().HasMaxLength(50);
            entity.Property(e => e.PhoneNumber).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Category).HasMaxLength(50);
            entity.Property(e => e.Department).HasMaxLength(50);
            entity.Property(e => e.Status).HasMaxLength(50).HasDefaultValue("Open");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        });
    }
}

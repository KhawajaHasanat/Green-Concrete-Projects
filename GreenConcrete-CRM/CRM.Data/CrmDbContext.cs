using CRM.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace CRM.Data;

public class CrmDbContext : DbContext
{
    public CrmDbContext(DbContextOptions<CrmDbContext> options) : base(options) { }

    // ── Core CRM tables
    public DbSet<AppUser>          AppUsers          => Set<AppUser>();
    public DbSet<Company>          Companies         => Set<Company>();
    public DbSet<Contact>          Contacts          => Set<Contact>();
    public DbSet<Project>          Projects          => Set<Project>();
    public DbSet<Lead>             Leads             => Set<Lead>();
    public DbSet<LeadStageHistory> LeadStageHistories => Set<LeadStageHistory>();
    public DbSet<Activity>         Activities        => Set<Activity>();
    public DbSet<Opportunity>      Opportunities     => Set<Opportunity>();
    public DbSet<Quotation>        Quotations        => Set<Quotation>();
    public DbSet<Contract>         Contracts         => Set<Contract>();
    public DbSet<SalesOrder>       SalesOrders       => Set<SalesOrder>();
    public DbSet<Document>         Documents         => Set<Document>();

    // ── Lead Acquisition
    public DbSet<RawLeadPayload>   RawLeadPayloads   => Set<RawLeadPayload>();

    // ── Email Module
    public DbSet<EmailTemplate>    EmailTemplates    => Set<EmailTemplate>();
    public DbSet<EmailLog>         EmailLogs         => Set<EmailLog>();

    // ── WhatsApp Live Support Module
    public DbSet<WhatsAppInquiryTicket> WhatsAppInquiryTickets => Set<WhatsAppInquiryTicket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ── AppUser
        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).IsRequired().HasMaxLength(256);
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
        });

        // ── Company
        modelBuilder.Entity<Company>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CRNumber);
            e.HasIndex(x => x.VatNumber);
            e.Property(x => x.Name).IsRequired().HasMaxLength(500);
            e.Property(x => x.Country).HasMaxLength(3);
            e.Property(x => x.Phone).HasMaxLength(50);
        });

        // ── Contact
        modelBuilder.Entity<Contact>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company)
             .WithMany(c => c.Contacts)
             .HasForeignKey(x => x.CompanyId)
             .OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Name).IsRequired().HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(50);
            e.Property(x => x.Email).HasMaxLength(256);
        });

        // ── Project
        modelBuilder.Entity<Project>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company)
             .WithMany(c => c.Projects)
             .HasForeignKey(x => x.CompanyId)
             .OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Name).IsRequired().HasMaxLength(500);
            e.Property(x => x.EstimatedValue).HasColumnType("decimal(18,2)");
            e.Property(x => x.EstimatedVolume).HasColumnType("decimal(18,2)");
        });

        // ── Lead
        modelBuilder.Entity<Lead>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company)
             .WithMany(c => c.Leads)
             .HasForeignKey(x => x.CompanyId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Contact)
             .WithMany(c => c.Leads)
             .HasForeignKey(x => x.ContactId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Project)
             .WithMany(p => p.Leads)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.AssignedTo)
             .WithMany(u => u.AssignedLeads)
             .HasForeignKey(x => x.AssignedToId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RawLeadPayload)
             .WithOne(r => r.ResultLead)
             .HasForeignKey<Lead>(x => x.RawLeadPayloadId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.Stage);
            e.HasIndex(x => x.Source);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.AssignedToId);
        });

        // ── LeadStageHistory
        modelBuilder.Entity<LeadStageHistory>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Lead)
             .WithMany(l => l.StageHistory)
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Trigger).HasMaxLength(50);
        });

        // ── Activity
        modelBuilder.Entity<Activity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Lead)
             .WithMany(l => l.Activities)
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AssignedTo)
             .WithMany(u => u.Activities)
             .HasForeignKey(x => x.AssignedToId)
             .OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Subject).HasMaxLength(500);
        });

        // ── Opportunity
        modelBuilder.Entity<Opportunity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Lead)
             .WithMany(l => l.Opportunities)
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Value).HasColumnType("decimal(18,2)");
            e.Property(x => x.EstimatedVolume).HasColumnType("decimal(18,2)");
            e.Property(x => x.Probability).HasColumnType("decimal(5,2)");
        });

        // ── Quotation
        modelBuilder.Entity<Quotation>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Opportunity)
             .WithMany(o => o.Quotations)
             .HasForeignKey(x => x.OpportunityId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.TotalAmount).HasColumnType("decimal(18,2)");
        });

        // ── Contract
        modelBuilder.Entity<Contract>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Quotation)
             .WithMany(q => q.Contracts)
             .HasForeignKey(x => x.QuotationId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Value).HasColumnType("decimal(18,2)");
        });

        // ── SalesOrder
        modelBuilder.Entity<SalesOrder>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Contract)
             .WithMany(c => c.SalesOrders)
             .HasForeignKey(x => x.ContractId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Volume).HasColumnType("decimal(18,2)");
        });

        // ── Document
        modelBuilder.Entity<Document>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.LinkedEntityType, x.LinkedEntityId });
            e.Property(x => x.FileName).IsRequired().HasMaxLength(500);
        });

        // ── RawLeadPayload
        modelBuilder.Entity<RawLeadPayload>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Source);
            e.HasIndex(x => x.ProcessingStatus);
            e.HasIndex(x => x.ReceivedAt);
            e.HasIndex(x => x.ExternalId);
            e.Property(x => x.Payload).IsRequired().HasColumnType("nvarchar(max)");
            e.Property(x => x.ProcessingStatus).HasMaxLength(50);
            e.Property(x => x.ExternalId).HasMaxLength(500);
        });

        // ── EmailTemplate
        modelBuilder.Entity<EmailTemplate>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Category);
            e.Property(x => x.Name).IsRequired().HasMaxLength(200);
            e.Property(x => x.Subject).IsRequired().HasMaxLength(500);
            e.Property(x => x.HtmlBody).IsRequired().HasColumnType("nvarchar(max)");
            e.Property(x => x.Category).HasMaxLength(100);
            e.HasOne(x => x.CreatedBy)
             .WithMany()
             .HasForeignKey(x => x.CreatedByUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // ── EmailLog
        modelBuilder.Entity<EmailLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SentAt);
            e.HasIndex(x => x.ToEmail);
            e.HasIndex(x => x.Status);
            e.Property(x => x.FromEmail).HasMaxLength(256);
            e.Property(x => x.FromName).HasMaxLength(200);
            e.Property(x => x.ToEmail).IsRequired().HasMaxLength(256);
            e.Property(x => x.ToName).HasMaxLength(200);
            e.Property(x => x.Subject).IsRequired().HasMaxLength(500);
            e.Property(x => x.HtmlBody).IsRequired().HasColumnType("nvarchar(max)");
            e.Property(x => x.Status).HasMaxLength(50);
            e.Property(x => x.ErrorMessage).HasMaxLength(2000);
            e.HasOne(x => x.Lead)
             .WithMany()
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Contact)
             .WithMany()
             .HasForeignKey(x => x.ContactId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Template)
             .WithMany(t => t.EmailLogs)
             .HasForeignKey(x => x.TemplateId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.SentBy)
             .WithMany()
             .HasForeignKey(x => x.SentByUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // ── WhatsAppInquiryTicket
        modelBuilder.Entity<WhatsAppInquiryTicket>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CustomerPhone);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.Department);
            e.Property(x => x.CustomerPhone).IsRequired().HasMaxLength(50);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.Property(x => x.Department).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(50);
            e.Property(x => x.AssignedAgentName).HasMaxLength(100);
            e.HasOne(x => x.AssignedAgent)
             .WithMany()
             .HasForeignKey(x => x.AssignedAgentId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // ── Seed: default Admin user (password: Admin@123 — change in production)
        modelBuilder.Entity<AppUser>().HasData(new AppUser
        {
            Id = 1,
            Email = "admin@greenconcretecrm.sa",
            PasswordHash = "$2a$11$riO9PxfLzULVaRGxDt0zQ.3NplD.RtV40KZCglBQsNL2cLRjd7exG", // Admin@123
            FirstName = "System",
            LastName = "Admin",
            Role = CRM.Shared.Enums.UserRole.Admin,
            IsActive = true,
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
    }
}

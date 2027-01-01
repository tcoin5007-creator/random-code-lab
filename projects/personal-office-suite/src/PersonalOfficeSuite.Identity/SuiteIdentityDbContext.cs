using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace PersonalOfficeSuite.Identity;

public sealed class SuiteIdentityDbContext(
    DbContextOptions<SuiteIdentityDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();

    public DbSet<WorkspaceAuditEvent> WorkspaceAuditEvents => Set<WorkspaceAuditEvent>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<WorkspaceDocument> WorkspaceDocuments => Set<WorkspaceDocument>();

    public DbSet<DatabaseSchemaVersion> DatabaseSchemaVersions => Set<DatabaseSchemaVersion>();

    public DbSet<BootstrapState> BootstrapStates => Set<BootstrapState>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>()
            .HaveConversion<UtcDateTimeOffsetToTicksConverter>();
        configurationBuilder.Properties<DateTimeOffset?>()
            .HaveConversion<NullableUtcDateTimeOffsetToTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.ToTable("AspNetUsers");
            entity.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();
            entity.Property(user => user.CreatedAtUtc).IsRequired();
            entity.Property(user => user.IsDisabled).IsRequired();
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
        });

        builder.Entity<Workspace>(entity =>
        {
            entity.ToTable("Workspaces");
            entity.HasKey(workspace => workspace.Id);
            entity.Property(workspace => workspace.Name).HasMaxLength(120).IsRequired();
            entity.Property(workspace => workspace.Slug).HasMaxLength(96).IsRequired();
            entity.Property(workspace => workspace.Status).HasMaxLength(24).IsRequired();
            entity.Property(workspace => workspace.VersionToken).IsConcurrencyToken();
            entity.HasIndex(workspace => workspace.Slug).IsUnique();
            entity.HasIndex(workspace => workspace.OwnerUserId);
            entity.HasOne(workspace => workspace.Owner)
                .WithMany()
                .HasForeignKey(workspace => workspace.OwnerUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(workspace => workspace.Members)
                .WithOne(member => member.Workspace)
                .HasForeignKey(member => member.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WorkspaceMember>(entity =>
        {
            entity.ToTable("WorkspaceMembers");
            entity.HasKey(member => member.Id);
            entity.Property(member => member.Role)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.HasIndex(member => new { member.WorkspaceId, member.UserId }).IsUnique();
            entity.HasIndex(member => member.UserId);
            entity.HasOne(member => member.User)
                .WithMany()
                .HasForeignKey(member => member.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(member => member.InvitedByUser)
                .WithMany()
                .HasForeignKey(member => member.InvitedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WorkspaceAuditEvent>(entity =>
        {
            entity.ToTable("WorkspaceAuditEvents");
            entity.HasKey(audit => audit.Id);
            entity.Property(audit => audit.Action).HasMaxLength(80).IsRequired();
            entity.Property(audit => audit.ResourceType).HasMaxLength(48).IsRequired();
            entity.Property(audit => audit.ResourceId).HasMaxLength(128);
            entity.Property(audit => audit.CorrelationId).HasMaxLength(64).IsRequired();
            entity.Property(audit => audit.MetadataJson).HasMaxLength(4096).IsRequired();
            entity.HasIndex(audit => new { audit.WorkspaceId, audit.OccurredAtUtc });
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(audit => audit.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(audit => audit.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("IdempotencyRecords");
            entity.HasKey(record => record.Id);
            entity.Property(record => record.Operation).HasMaxLength(64).IsRequired();
            entity.Property(record => record.Key).HasMaxLength(128).IsRequired();
            entity.Property(record => record.RequestHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(record => new { record.ActorUserId, record.Operation, record.Key })
                .IsUnique();
            entity.HasIndex(record => record.ResourceId);
            entity.HasOne(record => record.Actor)
                .WithMany()
                .HasForeignKey(record => record.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WorkspaceDocument>(entity =>
        {
            entity.ToTable("WorkspaceDocuments");
            entity.HasKey(document => document.Id);
            entity.Property(document => document.EngineId).HasMaxLength(24).IsRequired();
            entity.Property(document => document.ResourceId).HasMaxLength(64).IsRequired();
            entity.Property(document => document.ResourceType).HasMaxLength(64).IsRequired();
            entity.Property(document => document.Title).HasMaxLength(120).IsRequired();
            entity.Property(document => document.FileName).HasMaxLength(255).IsRequired();
            entity.Property(document => document.ContentType).HasMaxLength(127).IsRequired();
            entity.Property(document => document.ContentSha256).HasMaxLength(64).IsRequired();
            entity.Property(document => document.Status).HasMaxLength(24).IsRequired();
            entity.Property(document => document.VersionToken).IsConcurrencyToken();
            entity.HasIndex(document => new { document.WorkspaceId, document.ResourceId }).IsUnique();
            entity.HasIndex(document => new { document.WorkspaceId, document.CreatedAtUtc });
            entity.HasIndex(document => document.OwnerUserId);
            entity.HasOne(document => document.Workspace)
                .WithMany()
                .HasForeignKey(document => document.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(document => document.Owner)
                .WithMany()
                .HasForeignKey(document => document.OwnerUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DatabaseSchemaVersion>(entity =>
        {
            entity.ToTable("DatabaseSchemaVersions");
            entity.HasKey(version => version.Id);
            entity.Property(version => version.Version).IsRequired();
            entity.Property(version => version.AppliedAtUtc).IsRequired();
        });

        builder.Entity<BootstrapState>(entity =>
        {
            entity.ToTable("BootstrapStates");
            entity.HasKey(state => state.Id);
            entity.Property(state => state.IsCompleted).IsRequired();
        });
    }
}

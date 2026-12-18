using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<FinancialSpace> FinancialSpaces => Set<FinancialSpace>();
    public DbSet<SpaceMembership> Memberships => Set<SpaceMembership>();
    public DbSet<SpaceInvitation> Invitations => Set<SpaceInvitation>();
    public DbSet<SpaceAuditEvent> SpaceAuditEvents => Set<SpaceAuditEvent>();
    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();
    public DbSet<FinancialCategory> Categories => Set<FinancialCategory>();
    public DbSet<CashOperation> CashOperations => Set<CashOperation>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<CashCommandReceipt> CashCommands => Set<CashCommandReceipt>();
    public DbSet<CashRevision> CashRevisions => Set<CashRevision>();
    public DbSet<CreditCard> CreditCards => Set<CreditCard>();
    public DbSet<CardPurchase> CardPurchases => Set<CardPurchase>();
    public DbSet<CardInvoice> CardInvoices => Set<CardInvoice>();
    public DbSet<CardInvoiceItem> CardInvoiceItems => Set<CardInvoiceItem>();
    public DbSet<CardInvoicePayment> CardInvoicePayments => Set<CardInvoicePayment>();
    public DbSet<CardCommand> CardCommands => Set<CardCommand>();
    public DbSet<RecurringSeries> RecurringSeries => Set<RecurringSeries>();
    public DbSet<RecurrenceRevision> RecurrenceRevisions => Set<RecurrenceRevision>();
    public DbSet<RecurrenceOccurrence> RecurrenceOccurrences => Set<RecurrenceOccurrence>();
    public DbSet<BudgetLimit> BudgetLimits => Set<BudgetLimit>();
    public DbSet<FinancialGoal> FinancialGoals => Set<FinancialGoal>();
    public DbSet<ReserveMovement> ReserveMovements => Set<ReserveMovement>();
    public DbSet<PlanningReceipt> PlanningReceipts => Set<PlanningReceipt>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        FinanceMapping.Register(builder);
        CashRecordMapping.Register(builder);
        CardMapping.Register(builder);
        RecurringMapping.Register(builder);
        PlanningMapping.Register(builder);
        SharingMapping.Register(builder);

        builder.Entity<ApplicationUser>(user =>
        {
            user.Property(u => u.Email).IsRequired();
            user.Property(u => u.NormalizedEmail).IsRequired();
            user.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex");
        });

        builder.Entity<FinancialSpace>(space =>
        {
            space.ToTable("espaco_financeiro", table =>
            {
                table.HasCheckConstraint("ck_espaco_titular", "(tipo = 1 AND titular_id IS NOT NULL) OR (tipo = 2 AND titular_id IS NULL)");
                table.HasCheckConstraint("ck_espaco_moeda", "moeda = 'BRL'");
                table.HasCheckConstraint("ck_espaco_nome", "length(btrim(nome)) > 0");
            });
            space.HasKey(s => s.Id);
            space.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
            space.Property(s => s.Name).HasColumnName("nome").HasMaxLength(FinancialSpace.MaxNameLength);
            space.Property(s => s.Kind).HasColumnName("tipo");
            space.Property(s => s.PersonalOwnerId).HasColumnName("titular_id");
            space.Property(s => s.Currency).HasColumnName("moeda").HasMaxLength(3);
            space.Property(s => s.TimeZone).HasColumnName("fuso").HasMaxLength(64);
            space.Property(s => s.CreatedAt).HasColumnName("criado_em");
            space.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.PersonalOwnerId).OnDelete(DeleteBehavior.Restrict);
            space.HasIndex(s => s.PersonalOwnerId).IsUnique().HasFilter("titular_id IS NOT NULL");
        });

        builder.Entity<SpaceMembership>(member =>
        {
            member.ToTable("associacao", table =>
            {
                table.HasCheckConstraint("ck_associacao_papel", "papel IN (1, 2, 3)");
                table.HasCheckConstraint("ck_associacao_estado", "(ativo AND revogado_em IS NULL) OR (NOT ativo AND revogado_em IS NOT NULL)");
            });
            member.HasKey(m => new { m.SpaceId, m.UserId });
            member.Property(m => m.SpaceId).HasColumnName("espaco_id");
            member.Property(m => m.UserId).HasColumnName("usuario_id");
            member.Property(m => m.Role).HasColumnName("papel");
            member.Property(m => m.IsActive).HasColumnName("ativo");
            member.Property(m => m.JoinedAt).HasColumnName("associado_em");
            member.Property(m => m.RevokedAt).HasColumnName("revogado_em");
            member.Property(m => m.DisplayName).HasColumnName("nome_exibicao").HasMaxLength(SpaceMembership.MaxDisplayName);
            member.HasOne<FinancialSpace>().WithMany().HasForeignKey(m => m.SpaceId).OnDelete(DeleteBehavior.Restrict);
            member.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
            member.HasIndex(m => m.SpaceId).IsUnique().HasFilter("ativo AND papel = 1");
            member.HasIndex(m => new { m.UserId, m.SpaceId }).HasFilter("ativo");
        });

        builder.Entity<SpaceAuditEvent>(audit =>
        {
            audit.ToTable("evento_auditoria_espaco");
            audit.HasKey(e => e.Id);
            audit.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            audit.Property(e => e.SpaceId).HasColumnName("espaco_id");
            audit.Property(e => e.ActorId).HasColumnName("ator_id");
            audit.Property(e => e.Action).HasColumnName("acao").HasMaxLength(64);
            audit.Property(e => e.ResourceId).HasColumnName("recurso_id");
            audit.Property(e => e.OccurredAt).HasColumnName("ocorrido_em");
            audit.HasOne<FinancialSpace>().WithMany().HasForeignKey(e => e.SpaceId).OnDelete(DeleteBehavior.Restrict);
            audit.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.Restrict);
            audit.HasIndex(e => new { e.SpaceId, e.OccurredAt });
            audit.HasIndex(e => new { e.SpaceId, e.ResourceId, e.OccurredAt });
        });
    }
}

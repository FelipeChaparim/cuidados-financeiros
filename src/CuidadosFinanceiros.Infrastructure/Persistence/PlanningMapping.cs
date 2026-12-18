using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class PlanningMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<BudgetLimit>(budget =>
        {
            budget.ToTable("orcamento", table =>
            {
                table.HasCheckConstraint("ck_orcamento_mes_limite", "EXTRACT(DAY FROM mes) = 1 AND limite > 0 AND versao > 0");
            });
            budget.HasKey(b => new { b.SpaceId, b.Id });
            budget.Property(b => b.SpaceId).HasColumnName("espaco_id");
            budget.Property(b => b.Id).HasColumnName("id");
            budget.Property(b => b.Month).HasColumnName("mes");
            budget.Property(b => b.CategoryId).HasColumnName("categoria_id");
            budget.Property(b => b.Version).HasColumnName("versao");
            budget.Property(b => b.Amount).HasColumnName("limite").HasPrecision(19, 2);
            budget.Property(b => b.ActorId).HasColumnName("autor_id");
            budget.Property(b => b.RecordedAt).HasColumnName("registrado_em");
            budget.HasOne<FinancialSpace>().WithMany().HasForeignKey(b => b.SpaceId).OnDelete(DeleteBehavior.Restrict);
            budget.HasOne<FinancialCategory>().WithMany().HasForeignKey(b => new { b.SpaceId, b.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            budget.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.ActorId).OnDelete(DeleteBehavior.Restrict);
            budget.HasIndex(b => new { b.SpaceId, b.Month, b.CategoryId });
            budget.HasIndex(b => new { b.SpaceId, b.Month, b.Version }).IsUnique().HasFilter("categoria_id IS NULL");
            budget.HasIndex(b => new { b.SpaceId, b.Month, b.CategoryId, b.Version }).IsUnique().HasFilter("categoria_id IS NOT NULL");
        });

        builder.Entity<FinancialGoal>(goal =>
        {
            goal.ToTable("meta", table =>
            {
                table.HasCheckConstraint("ck_meta_objetivo", "objetivo > 0 AND prioridade IN (1, 2, 3) AND versao >= 0");
            });
            goal.HasKey(g => new { g.SpaceId, g.Id });
            goal.Property(g => g.SpaceId).HasColumnName("espaco_id");
            goal.Property(g => g.Id).HasColumnName("id");
            goal.Property(g => g.Name).HasColumnName("nome").HasMaxLength(CatalogName.MaxLength);
            goal.Property(g => g.Description).HasColumnName("descricao").HasMaxLength(FinancialGoal.MaxDescriptionLength);
            goal.Property(g => g.Target).HasColumnName("objetivo").HasPrecision(19, 2);
            goal.Property(g => g.Deadline).HasColumnName("prazo");
            goal.Property(g => g.Priority).HasColumnName("prioridade");
            goal.Property(g => g.CreatedAt).HasColumnName("criada_em");
            goal.Property(g => g.ArchivedAt).HasColumnName("arquivada_em");
            goal.Property(g => g.Version).HasColumnName("versao");
            goal.HasOne<FinancialSpace>().WithMany().HasForeignKey(g => g.SpaceId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ReserveMovement>(movement =>
        {
            movement.ToTable("movimento_reserva", table =>
            {
                table.HasCheckConstraint("ck_reserva_tipo_valor",
                    "(tipo = 1 AND valor > 0 AND operacao_id IS NULL) OR " +
                    "(tipo = 2 AND valor < 0 AND operacao_id IS NULL) OR (tipo = 3 AND valor < 0 AND operacao_id IS NOT NULL)");
            });
            movement.HasKey(m => new { m.SpaceId, m.Id });
            movement.Property(m => m.SpaceId).HasColumnName("espaco_id");
            movement.Property(m => m.Id).HasColumnName("id");
            movement.Property(m => m.GoalId).HasColumnName("meta_id");
            movement.Property(m => m.AccountId).HasColumnName("conta_id");
            movement.Property(m => m.Kind).HasColumnName("tipo");
            movement.Property(m => m.Amount).HasColumnName("valor").HasPrecision(19, 2);
            movement.Property(m => m.Date).HasColumnName("data");
            movement.Property(m => m.RecordedAt).HasColumnName("registrado_em");
            movement.Property(m => m.ActorId).HasColumnName("autor_id");
            movement.Property(m => m.OperationId).HasColumnName("operacao_id");
            movement.HasOne<FinancialGoal>().WithMany().HasForeignKey(m => new { m.SpaceId, m.GoalId }).OnDelete(DeleteBehavior.Restrict);
            movement.HasOne<FinancialAccount>().WithMany().HasForeignKey(m => new { m.SpaceId, m.AccountId }).OnDelete(DeleteBehavior.Restrict);
            movement.HasOne<CashOperation>().WithMany().HasForeignKey(m => new { m.SpaceId, m.OperationId }).OnDelete(DeleteBehavior.Restrict);
            movement.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.ActorId).OnDelete(DeleteBehavior.Restrict);
            movement.HasIndex(m => new { m.SpaceId, m.GoalId, m.RecordedAt });
            movement.HasIndex(m => new { m.SpaceId, m.AccountId, m.GoalId });
            movement.HasIndex(m => new { m.SpaceId, m.OperationId, m.GoalId, m.AccountId }).IsUnique().HasFilter("operacao_id IS NOT NULL");
        });

        builder.Entity<PlanningReceipt>(receipt =>
        {
            receipt.ToTable("comando_planejamento");
            receipt.HasKey(r => new { r.SpaceId, r.ActorId, r.Key });
            receipt.Property(r => r.SpaceId).HasColumnName("espaco_id");
            receipt.Property(r => r.ActorId).HasColumnName("autor_id");
            receipt.Property(r => r.Key).HasColumnName("chave");
            receipt.Property(r => r.Hash).HasColumnName("hash").HasMaxLength(64);
            receipt.Property(r => r.ResultId).HasColumnName("resultado_id");
            receipt.HasOne<FinancialSpace>().WithMany().HasForeignKey(r => r.SpaceId).OnDelete(DeleteBehavior.Restrict);
            receipt.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

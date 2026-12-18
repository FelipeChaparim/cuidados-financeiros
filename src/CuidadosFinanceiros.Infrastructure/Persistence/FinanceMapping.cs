using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class FinanceMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<FinancialAccount>(account =>
        {
            account.ToTable("conta", table =>
            {
                table.HasCheckConstraint("ck_conta_nome", "length(btrim(nome)) > 0 AND length(chave_nome) > 0");
                table.HasCheckConstraint("ck_conta_tipo", "tipo BETWEEN 1 AND 5");
                table.HasCheckConstraint("ck_conta_aparencia", "cor BETWEEN 1 AND 6 AND icone BETWEEN 1 AND 10");
            });
            account.HasKey(a => new { a.SpaceId, a.Id });
            account.Property(a => a.SpaceId).HasColumnName("espaco_id");
            account.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            account.Property(a => a.Name).HasColumnName("nome").HasMaxLength(CatalogName.MaxLength);
            account.Property(a => a.NameKey).HasColumnName("chave_nome").HasMaxLength(CatalogName.MaxKeyLength);
            account.Property(a => a.Kind).HasColumnName("tipo");
            account.Property(a => a.Institution).HasColumnName("instituicao").HasMaxLength(FinancialAccount.MaxInstitutionLength);
            account.Property(a => a.Color).HasColumnName("cor");
            account.Property(a => a.Icon).HasColumnName("icone");
            account.Property(a => a.CreatedAt).HasColumnName("criado_em");
            account.Property(a => a.ArchivedAt).HasColumnName("arquivado_em");
            account.HasOne<FinancialSpace>().WithMany().HasForeignKey(a => a.SpaceId).OnDelete(DeleteBehavior.Restrict);
            account.HasIndex(a => new { a.SpaceId, a.NameKey }).IsUnique().HasDatabaseName("ux_conta_nome");
        });

        builder.Entity<FinancialCategory>(category =>
        {
            category.ToTable("categoria", table =>
            {
                table.HasCheckConstraint("ck_categoria_nome", "length(btrim(nome)) > 0 AND length(chave_nome) > 0");
                table.HasCheckConstraint("ck_categoria_tipo", "tipo IN (1, 2) AND (tipo = 2 OR essencial IS NULL)");
                table.HasCheckConstraint("ck_categoria_aparencia", "cor BETWEEN 1 AND 6 AND icone BETWEEN 1 AND 10");
                table.HasCheckConstraint("ck_categoria_pai", "pai_id IS NULL OR pai_id <> id");
            });
            category.HasKey(c => new { c.SpaceId, c.Id });
            category.Property(c => c.SpaceId).HasColumnName("espaco_id");
            category.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            category.Property(c => c.Name).HasColumnName("nome").HasMaxLength(CatalogName.MaxLength);
            category.Property(c => c.NameKey).HasColumnName("chave_nome").HasMaxLength(CatalogName.MaxKeyLength);
            category.Property(c => c.Kind).HasColumnName("tipo");
            category.Property(c => c.ParentId).HasColumnName("pai_id");
            category.Property(c => c.Color).HasColumnName("cor");
            category.Property(c => c.Icon).HasColumnName("icone");
            category.Property(c => c.IsEssential).HasColumnName("essencial");
            category.Property(c => c.IsPreset).HasColumnName("predefinida");
            category.Property(c => c.CreatedAt).HasColumnName("criado_em");
            category.Property(c => c.ArchivedAt).HasColumnName("arquivado_em");
            category.HasOne<FinancialSpace>().WithMany().HasForeignKey(c => c.SpaceId).OnDelete(DeleteBehavior.Restrict);
            category.HasOne<FinancialCategory>().WithMany().HasForeignKey(c => new { c.SpaceId, c.ParentId }).OnDelete(DeleteBehavior.Restrict);
            category.HasIndex(c => new { c.SpaceId, c.Kind, c.NameKey }).IsUnique()
                .HasFilter("pai_id IS NULL").HasDatabaseName("ux_categoria_raiz_nome");
            category.HasIndex(c => new { c.SpaceId, c.ParentId, c.Kind, c.NameKey }).IsUnique()
                .HasFilter("pai_id IS NOT NULL").HasDatabaseName("ux_categoria_filha_nome");
        });

        builder.Entity<CashOperation>(operation =>
        {
            operation.ToTable("operacao", table =>
            {
                table.HasCheckConstraint("ck_operacao_tipo", "tipo BETWEEN 1 AND 8 AND " +
                    "((tipo = 1 AND situacao = 2) OR (tipo = 2 AND valor <> 0 AND situacao = 2) OR " +
                    "(tipo IN (3, 4, 5) AND valor > 0) OR (tipo IN (6, 7, 8) AND situacao = 2 AND valor > 0))");
                table.HasCheckConstraint("ck_operacao_situacao", "(situacao = 2 AND data_efetiva IS NOT NULL) OR " +
                    "(situacao IN (1, 3) AND data_efetiva IS NULL AND vencimento IS NOT NULL)");
                table.HasCheckConstraint("ck_operacao_vinculo", "(vinculo IS NULL AND origem_id IS NULL AND tipo <> 6) OR " +
                    "(origem_id IS NOT NULL AND vinculo IS NOT NULL AND origem_id <> id AND " +
                    "((vinculo IN (1, 2, 4) AND tipo = 6) OR (vinculo = 3 AND tipo IN (2, 3, 4, 5))))");
                table.HasCheckConstraint("ck_operacao_destino", "tarifa >= 0 AND (destino_id IS NULL OR destino_id <> conta_id) AND " +
                    "(tipo = 6 OR (tipo = 5 AND destino_id IS NOT NULL AND ((tarifa = 0 AND categoria_id IS NULL) OR (tarifa > 0 AND categoria_id IS NOT NULL))) OR " +
                    "(tipo IN (1, 2, 3, 4, 7, 8) AND destino_id IS NULL AND tarifa = 0 AND ((tipo IN (1, 2, 7, 8) AND categoria_id IS NULL) OR (tipo IN (3, 4) AND categoria_id IS NOT NULL))))");
            });
            operation.HasKey(o => new { o.SpaceId, o.Id });
            operation.Property(o => o.SpaceId).HasColumnName("espaco_id");
            operation.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
            operation.Property(o => o.AccountId).HasColumnName("conta_id");
            operation.Property(o => o.DestinationId).HasColumnName("destino_id");
            operation.Property(o => o.CategoryId).HasColumnName("categoria_id");
            operation.Property(o => o.RelatedOperationId).HasColumnName("origem_id");
            operation.Property(o => o.Relation).HasColumnName("vinculo");
            operation.Property(o => o.Kind).HasColumnName("tipo");
            operation.Property(o => o.Status).HasColumnName("situacao");
            operation.Property(o => o.Description).HasColumnName("descricao").HasMaxLength(CashOperation.MaxDescriptionLength);
            operation.Property(o => o.Amount).HasColumnName("valor").HasPrecision(19, 2);
            operation.Property(o => o.Fee).HasColumnName("tarifa").HasPrecision(19, 2);
            operation.Property(o => o.Reason).HasColumnName("justificativa").HasMaxLength(CashOperation.MaxReasonLength);
            operation.Property(o => o.Notes).HasColumnName("observacoes").HasMaxLength(CashOperation.MaxNotesLength);
            operation.Property(o => o.Competence).HasColumnName("competencia");
            operation.Property(o => o.DueDate).HasColumnName("vencimento");
            operation.Property(o => o.EffectiveDate).HasColumnName("data_efetiva");
            operation.Property(o => o.OriginalExpectedAmount).HasColumnName("valor_previsto_original").HasPrecision(19, 2);
            operation.Property(o => o.OriginalDueDate).HasColumnName("vencimento_original");
            operation.Property(o => o.OriginalCompetence).HasColumnName("competencia_original");
            operation.Property(o => o.Version).HasColumnName("versao").IsConcurrencyToken();
            operation.Property(o => o.RecordedAt).HasColumnName("registrado_em");
            operation.Property(o => o.ActorId).HasColumnName("autor_id");
            operation.Property(o => o.RequestKey).HasColumnName("chave_solicitacao");
            operation.Property(o => o.RequestHash).HasColumnName("hash_solicitacao").HasMaxLength(64);
            operation.HasOne<FinancialAccount>().WithMany().HasForeignKey(o => new { o.SpaceId, o.AccountId }).OnDelete(DeleteBehavior.Restrict);
            operation.HasOne<FinancialAccount>().WithMany().HasForeignKey(o => new { o.SpaceId, o.DestinationId }).OnDelete(DeleteBehavior.Restrict);
            operation.HasOne<FinancialCategory>().WithMany().HasForeignKey(o => new { o.SpaceId, o.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            operation.HasOne<CashOperation>().WithMany().HasForeignKey(o => new { o.SpaceId, o.RelatedOperationId }).OnDelete(DeleteBehavior.Restrict);
            operation.HasOne<ApplicationUser>().WithMany().HasForeignKey(o => o.ActorId).OnDelete(DeleteBehavior.Restrict);
            operation.HasIndex(o => new { o.SpaceId, o.AccountId }).IsUnique()
                .HasFilter("tipo = 1").HasDatabaseName("ux_operacao_abertura");
            operation.HasIndex(o => new { o.SpaceId, o.AccountId, o.EffectiveDate, o.RecordedAt }).HasDatabaseName("ix_operacao_extrato");
            operation.HasIndex(o => new { o.SpaceId, o.ActorId, o.Kind, o.RequestKey }).IsUnique().HasDatabaseName("ux_operacao_solicitacao");
            operation.HasIndex(o => new { o.SpaceId, o.RelatedOperationId, o.Relation }).IsUnique()
                .HasFilter("vinculo IN (2, 3, 4)").HasDatabaseName("ux_operacao_vinculo_unico");
            operation.HasIndex(o => new { o.SpaceId, o.Status, o.Competence });
        });

        builder.Entity<CashMovement>(movement =>
        {
            movement.ToTable("movimento_caixa", table =>
                table.HasCheckConstraint("ck_movimento_caixa", "valor <> 0 AND componente > 0"));
            movement.HasKey(m => new { m.SpaceId, m.Id });
            movement.Property(m => m.SpaceId).HasColumnName("espaco_id");
            movement.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
            movement.Property(m => m.OperationId).HasColumnName("operacao_id");
            movement.Property(m => m.AccountId).HasColumnName("conta_id");
            movement.Property(m => m.Line).HasColumnName("componente");
            movement.Property(m => m.Amount).HasColumnName("valor").HasPrecision(19, 2);
            movement.Property(m => m.EffectiveDate).HasColumnName("data_efetiva");
            movement.HasOne<FinancialAccount>().WithMany().HasForeignKey(m => new { m.SpaceId, m.AccountId }).OnDelete(DeleteBehavior.Restrict);
            movement.HasOne<CashOperation>().WithMany().HasForeignKey(m => new { m.SpaceId, m.OperationId }).OnDelete(DeleteBehavior.Restrict);
            movement.HasIndex(m => new { m.SpaceId, m.AccountId, m.EffectiveDate });
            movement.HasIndex(m => new { m.SpaceId, m.OperationId, m.Line }).IsUnique();
        });
    }
}

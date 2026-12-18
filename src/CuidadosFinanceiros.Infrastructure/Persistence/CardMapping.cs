using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class CardMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<CreditCard>(card =>
        {
            card.ToTable("cartao_credito", table =>
                table.HasCheckConstraint("ck_cartao_configuracao",
                    "limite > 0 AND bandeira BETWEEN 1 AND 6 AND cor BETWEEN 1 AND 6 AND dia_fechamento BETWEEN 1 AND 31 AND dia_vencimento BETWEEN 1 AND 31 AND (ultimos_digitos IS NULL OR ultimos_digitos ~ '^[0-9]{4}$')"));
            card.HasKey(c => new { c.SpaceId, c.Id });
            card.Property(c => c.SpaceId).HasColumnName("espaco_id");
            card.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            card.Property(c => c.Name).HasColumnName("nome").HasMaxLength(CatalogName.MaxLength);
            card.Property(c => c.NameKey).HasColumnName("chave_nome").HasMaxLength(CatalogName.MaxKeyLength);
            card.Property(c => c.Brand).HasColumnName("bandeira");
            card.Property(c => c.Limit).HasColumnName("limite").HasPrecision(19, 2);
            card.Property(c => c.CloseDay).HasColumnName("dia_fechamento");
            card.Property(c => c.DueDay).HasColumnName("dia_vencimento");
            card.Property(c => c.DefaultAccountId).HasColumnName("conta_padrao_id");
            card.Property(c => c.Color).HasColumnName("cor");
            card.Property(c => c.LastFour).HasColumnName("ultimos_digitos").HasMaxLength(4);
            card.Property(c => c.CreatedAt).HasColumnName("criado_em");
            card.HasOne<FinancialSpace>().WithMany().HasForeignKey(c => c.SpaceId).OnDelete(DeleteBehavior.Restrict);
            card.HasOne<FinancialAccount>().WithMany().HasForeignKey(c => new { c.SpaceId, c.DefaultAccountId }).OnDelete(DeleteBehavior.Restrict);
            card.HasIndex(c => new { c.SpaceId, c.NameKey }).IsUnique();
        });

        builder.Entity<CardPurchase>(purchase =>
        {
            purchase.ToTable("compra_cartao", table => table.HasCheckConstraint("ck_compra_cartao",
                "total > 0 AND parcelas BETWEEN 1 AND 120 AND total * 100 >= parcelas"));
            purchase.HasKey(p => new { p.SpaceId, p.Id });
            purchase.Property(p => p.SpaceId).HasColumnName("espaco_id");
            purchase.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            purchase.Property(p => p.CardId).HasColumnName("cartao_id");
            purchase.Property(p => p.CategoryId).HasColumnName("categoria_id");
            purchase.Property(p => p.Description).HasColumnName("descricao").HasMaxLength(CashOperation.MaxDescriptionLength);
            purchase.Property(p => p.PurchaseDate).HasColumnName("data_compra");
            purchase.Property(p => p.Total).HasColumnName("total").HasPrecision(19, 2);
            purchase.Property(p => p.InstallmentCount).HasColumnName("parcelas");
            purchase.HasOne<CreditCard>().WithMany().HasForeignKey(p => new { p.SpaceId, p.CardId }).OnDelete(DeleteBehavior.Restrict);
            purchase.HasOne<FinancialCategory>().WithMany().HasForeignKey(p => new { p.SpaceId, p.CategoryId }).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CardInvoice>(invoice =>
        {
            invoice.ToTable("fatura_cartao", table =>
            {
                table.HasCheckConstraint("ck_fatura_datas", "inicio <= fechamento AND vencimento > fechamento");
                table.HasCheckConstraint("ck_fatura_fechada", "(fechada_em IS NULL) = (total_fechado IS NULL)");
            });
            invoice.HasKey(i => new { i.SpaceId, i.Id });
            invoice.Property(i => i.SpaceId).HasColumnName("espaco_id");
            invoice.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            invoice.Property(i => i.CardId).HasColumnName("cartao_id");
            invoice.Property(i => i.StartDate).HasColumnName("inicio");
            invoice.Property(i => i.CloseDate).HasColumnName("fechamento");
            invoice.Property(i => i.DueDate).HasColumnName("vencimento");
            invoice.Property(i => i.SuggestedAccountId).HasColumnName("conta_sugerida_id");
            invoice.Property(i => i.ClosedAt).HasColumnName("fechada_em");
            invoice.Property(i => i.ClosedTotal).HasColumnName("total_fechado").HasPrecision(28, 2);
            invoice.HasOne<CreditCard>().WithMany().HasForeignKey(i => new { i.SpaceId, i.CardId }).OnDelete(DeleteBehavior.Restrict);
            invoice.HasOne<FinancialAccount>().WithMany().HasForeignKey(i => new { i.SpaceId, i.SuggestedAccountId }).OnDelete(DeleteBehavior.Restrict);
            invoice.HasIndex(i => new { i.SpaceId, i.CardId, i.CloseDate }).IsUnique();
            invoice.HasIndex(i => i.CloseDate).HasFilter("fechada_em IS NULL");
        });

        builder.Entity<CardInvoiceItem>(item =>
        {
            item.ToTable("item_fatura_cartao", table =>
            {
                table.HasCheckConstraint("ck_item_fatura_tipo",
                    "(tipo = 1 AND valor > 0 AND compra_id IS NOT NULL AND categoria_id IS NOT NULL AND parcela IS NOT NULL AND parcela BETWEEN 1 AND 120 AND item_origem_id IS NULL AND fatura_origem_id IS NULL) OR " +
                    "(tipo = 2 AND valor < 0 AND compra_id IS NOT NULL AND categoria_id IS NOT NULL AND item_origem_id IS NOT NULL AND parcela IS NULL AND fatura_origem_id IS NULL) OR " +
                    "(tipo = 3 AND valor < 0 AND fatura_origem_id IS NOT NULL AND parcela IS NULL AND compra_id IS NULL AND categoria_id IS NULL AND item_origem_id IS NULL)");
                table.HasCheckConstraint("ck_item_fatura_cancelamento",
                    "(cancelado_em IS NULL AND motivo_cancelamento IS NULL) OR (tipo = 1 AND cancelado_em IS NOT NULL AND motivo_cancelamento IS NOT NULL)");
            });
            item.HasKey(i => new { i.SpaceId, i.Id });
            item.Property(i => i.SpaceId).HasColumnName("espaco_id");
            item.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            item.Property(i => i.InvoiceId).HasColumnName("fatura_id");
            item.Property(i => i.PurchaseId).HasColumnName("compra_id");
            item.Property(i => i.CategoryId).HasColumnName("categoria_id");
            item.Property(i => i.SourceItemId).HasColumnName("item_origem_id");
            item.Property(i => i.SourceInvoiceId).HasColumnName("fatura_origem_id");
            item.Property(i => i.InstallmentNumber).HasColumnName("parcela");
            item.Property(i => i.Kind).HasColumnName("tipo");
            item.Property(i => i.Amount).HasColumnName("valor").HasPrecision(28, 2);
            item.Property(i => i.EventDate).HasColumnName("data_evento");
            item.Property(i => i.Note).HasColumnName("observacao").HasMaxLength(CashOperation.MaxReasonLength);
            item.Property(i => i.CancelledAt).HasColumnName("cancelado_em");
            item.Property(i => i.CancellationReason).HasColumnName("motivo_cancelamento").HasMaxLength(CashOperation.MaxReasonLength);
            item.HasOne<CardInvoice>().WithMany().HasForeignKey(i => new { i.SpaceId, i.InvoiceId }).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<CardInvoice>().WithMany().HasForeignKey(i => new { i.SpaceId, i.SourceInvoiceId }).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<CardPurchase>().WithMany().HasForeignKey(i => new { i.SpaceId, i.PurchaseId }).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<FinancialCategory>().WithMany().HasForeignKey(i => new { i.SpaceId, i.CategoryId }).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<CardInvoiceItem>().WithMany().HasForeignKey(i => new { i.SpaceId, i.SourceItemId }).OnDelete(DeleteBehavior.Restrict);
            item.HasIndex(i => new { i.SpaceId, i.PurchaseId, i.InstallmentNumber }).IsUnique().HasFilter("tipo = 1");
            item.HasIndex(i => new { i.SpaceId, i.SourceInvoiceId }).IsUnique().HasFilter("tipo = 3");
        });

        builder.Entity<CardInvoicePayment>(payment =>
        {
            payment.ToTable("pagamento_fatura_cartao");
            payment.HasKey(p => new { p.SpaceId, p.Id });
            payment.Property(p => p.SpaceId).HasColumnName("espaco_id");
            payment.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            payment.Property(p => p.InvoiceId).HasColumnName("fatura_id");
            payment.Property(p => p.OperationId).HasColumnName("operacao_id");
            payment.Property(p => p.ReversalOperationId).HasColumnName("estorno_id");
            payment.HasOne<CardInvoice>().WithMany().HasForeignKey(p => new { p.SpaceId, p.InvoiceId }).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne<CashOperation>().WithMany().HasForeignKey(p => new { p.SpaceId, p.OperationId }).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne<CashOperation>().WithMany().HasForeignKey(p => new { p.SpaceId, p.ReversalOperationId }).OnDelete(DeleteBehavior.Restrict);
            payment.HasIndex(p => new { p.SpaceId, p.InvoiceId }).IsUnique().HasFilter("estorno_id IS NULL");
            payment.HasIndex(p => new { p.SpaceId, p.OperationId }).IsUnique();
            payment.HasIndex(p => new { p.SpaceId, p.ReversalOperationId }).IsUnique();
        });

        builder.Entity<CardCommand>(command =>
        {
            command.ToTable("comando_cartao");
            command.HasKey(c => new { c.SpaceId, c.ActorId, c.Key });
            command.Property(c => c.SpaceId).HasColumnName("espaco_id");
            command.Property(c => c.ActorId).HasColumnName("autor_id");
            command.Property(c => c.Key).HasColumnName("chave");
            command.Property(c => c.Hash).HasColumnName("hash").HasMaxLength(64);
            command.Property(c => c.ResultId).HasColumnName("resultado_id");
            command.HasOne<FinancialSpace>().WithMany().HasForeignKey(c => c.SpaceId).OnDelete(DeleteBehavior.Restrict);
            command.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

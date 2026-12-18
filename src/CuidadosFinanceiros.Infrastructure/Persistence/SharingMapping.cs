using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Persistence;

internal static class SharingMapping
{
    internal static void Register(ModelBuilder builder)
    {
        builder.Entity<SpaceInvitation>(invite =>
        {
            invite.ToTable("convite", table =>
            {
                table.HasCheckConstraint("ck_convite_papel", "papel IN (2, 3)");
                table.HasCheckConstraint("ck_convite_validade", "expira_em > emitido_em");
                table.HasCheckConstraint("ck_convite_aceite",
                    "(aceito_por IS NULL AND aceito_em IS NULL) OR (aceito_por IS NOT NULL AND aceito_em IS NOT NULL AND revogado_em IS NULL)");
            });
            invite.HasKey(i => i.Id);
            invite.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            invite.Property(i => i.SpaceId).HasColumnName("espaco_id");
            invite.Property(i => i.Recipient).HasColumnName("destinatario").HasMaxLength(SpaceInvitation.EmailLength);
            invite.Property(i => i.TokenHash).HasColumnName("resumo_token").HasMaxLength(64);
            invite.Property(i => i.DisplayName).HasColumnName("nome_exibicao").HasMaxLength(SpaceMembership.MaxDisplayName);
            invite.Property(i => i.Role).HasColumnName("papel");
            invite.Property(i => i.IssuedBy).HasColumnName("emitido_por");
            invite.Property(i => i.IssuedAt).HasColumnName("emitido_em");
            invite.Property(i => i.ExpiresAt).HasColumnName("expira_em");
            invite.Property(i => i.RevokedAt).HasColumnName("revogado_em");
            invite.Property(i => i.AcceptedBy).HasColumnName("aceito_por");
            invite.Property(i => i.AcceptedAt).HasColumnName("aceito_em");
            invite.HasOne<FinancialSpace>().WithMany().HasForeignKey(i => i.SpaceId).OnDelete(DeleteBehavior.Restrict);
            invite.HasOne<ApplicationUser>().WithMany().HasForeignKey(i => i.IssuedBy).OnDelete(DeleteBehavior.Restrict);
            invite.HasOne<ApplicationUser>().WithMany().HasForeignKey(i => i.AcceptedBy).OnDelete(DeleteBehavior.Restrict);
            invite.HasIndex(i => i.TokenHash).IsUnique();
            invite.HasIndex(i => new { i.SpaceId, i.Recipient }).IsUnique().HasFilter("aceito_em IS NULL AND revogado_em IS NULL");
            invite.HasIndex(i => new { i.SpaceId, i.IssuedAt });
        });
    }
}

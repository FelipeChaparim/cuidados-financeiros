using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Spaces;

namespace CuidadosFinanceiros.Web.Models;

public sealed class InvitationForm
{
    [Required(ErrorMessage = "Informe o e-mail de quem vai participar.")]
    [EmailAddress(ErrorMessage = "Informe um endereço de e-mail válido.")]
    [StringLength(SpaceInvitation.EmailLength)]
    [Display(Name = "E-mail do destinatário")]
    public string Email { get; set; } = "";

    [StringLength(SpaceMembership.MaxDisplayName, ErrorMessage = "Use até 60 caracteres no nome.")]
    [Display(Name = "Nome no espaço (opcional)")]
    public string? DisplayName { get; set; }

    [Display(Name = "Permissão")]
    public SpaceRole Role { get; set; } = SpaceRole.Reader;
}

public sealed record SharingPage(SpaceSharingPage Data, InvitationForm Invitation, string? Link);

public sealed class InvitationRegistrationForm : RegisterForm
{
    [Required(ErrorMessage = "Informe o código do convite.")]
    [StringLength(SpaceSharing.TokenLength, MinimumLength = SpaceSharing.TokenLength)]
    [Display(Name = "Código do convite")]
    public string Code { get; set; } = "";
}

public static class SharingUi
{
    public static string Role(SpaceRole role) => role switch
    {
        SpaceRole.Owner => "Proprietário",
        SpaceRole.Editor => "Editor",
        _ => "Visualizador"
    };

    public static string Timestamp(DateTimeOffset time, string zone) =>
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(time, zone).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"));

    public static string Action(string action) => action switch
    {
        "espaco_familiar_criado" => "Criação do espaço familiar",
        "espaco_pessoal_criado" => "Criação do espaço pessoal",
        "espaco_renomeado" => "Alteração do nome do espaço",
        "convite_editor_emitido" => "Convite de editor criado",
        "convite_visualizador_emitido" => "Convite de visualizador criado",
        "convite_revogado" => "Convite revogado",
        "convite_aceito_editor" => "Convite aceito como editor",
        "convite_aceito_visualizador" => "Convite aceito como visualizador",
        "participante_editor" => "Permissão alterada para editor",
        "participante_visualizador" => "Permissão alterada para visualizador",
        "participante_removido" => "Participante removido",
        "propriedade_transferida" => "Propriedade transferida",
        _ => action.Length > 0 ? char.ToUpper(action[0], CultureInfo.GetCultureInfo("pt-BR")) + action[1..].Replace('_', ' ') : action
    };
}

using System.ComponentModel.DataAnnotations;

namespace CuidadosFinanceiros.Web.Models;

public sealed class RegisterForm
{
    [Display(Name = "E-mail"), Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "Informe um e-mail válido."), StringLength(254, ErrorMessage = "O e-mail pode ter até 254 caracteres.")]
    public string Email { get; set; } = "";

    [Display(Name = "Senha"), DataType(DataType.Password), Required(ErrorMessage = "Informe a senha.")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Use entre 12 e 128 caracteres na senha.")]
    public string Password { get; set; } = "";

    [Display(Name = "Confirme a senha"), DataType(DataType.Password), Required(ErrorMessage = "Confirme a senha.")]
    [Compare(nameof(Password), ErrorMessage = "As senhas precisam ser iguais.")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class LoginForm
{
    [Display(Name = "E-mail"), Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "Informe um e-mail válido."), StringLength(254, ErrorMessage = "O e-mail pode ter até 254 caracteres.")]
    public string Email { get; set; } = "";

    [Display(Name = "Senha"), DataType(DataType.Password), Required(ErrorMessage = "Informe a senha.")]
    [StringLength(128, ErrorMessage = "A senha pode ter até 128 caracteres.")]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class EmailForm
{
    [Display(Name = "E-mail"), Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "Informe um e-mail válido."), StringLength(254, ErrorMessage = "O e-mail pode ter até 254 caracteres.")]
    public string Email { get; set; } = "";
}

public class TokenForm
{
    public Guid UserId { get; set; }

    [Required, StringLength(4096)]
    public string Code { get; set; } = "";
}

public sealed class ResetForm : TokenForm
{
    [Display(Name = "Nova senha"), DataType(DataType.Password), Required(ErrorMessage = "Informe a nova senha.")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Use entre 12 e 128 caracteres na senha.")]
    public string Password { get; set; } = "";

    [Display(Name = "Confirme a nova senha"), DataType(DataType.Password), Required(ErrorMessage = "Confirme a nova senha.")]
    [Compare(nameof(Password), ErrorMessage = "As senhas precisam ser iguais.")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed record Notice(string Title, string Message, string? NextAction = null, string? NextLabel = null);

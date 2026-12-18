using Microsoft.AspNetCore.Identity;

namespace CuidadosFinanceiros.Web.Services;

internal sealed class PortugueseIdentityErrors : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "Não foi possível concluir a operação." };
    public override IdentityError ConcurrencyFailure() => new() { Code = nameof(ConcurrencyFailure), Description = "O cadastro mudou durante a operação. Tente novamente." };
    public override IdentityError InvalidToken() => new() { Code = nameof(InvalidToken), Description = "O link é inválido ou expirou." };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Use pelo menos {length} caracteres na senha." };
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => new()
    {
        Code = nameof(PasswordRequiresUniqueChars), Description = $"Use pelo menos {uniqueChars} caractere distinto na senha."
    };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = "Informe um e-mail válido." };
}

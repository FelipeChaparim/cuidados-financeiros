using System.ComponentModel.DataAnnotations;
using System.Text;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Web.Setup;

internal static class OwnerCommand
{
    internal static async Task<int> RunAsync(IServiceProvider services, bool create)
    {
        var access = services.GetRequiredService<PrivateAccess>();
        if (access.OwnerId is not Guid id)
        {
            Console.Error.WriteLine("Defina o UUID do proprietário.");
            return 1;
        }

        Console.Error.Write("E-mail do proprietário: ");
        var form = new RegisterForm { Email = Console.ReadLine()?.Trim() ?? "" };
        Console.Error.Write("Senha nova: ");
        form.Password = ReadPassword();
        Console.Error.Write("Repita a senha: ");
        form.ConfirmPassword = ReadPassword();
        if (!Validator.TryValidateObject(form, new ValidationContext(form), null, true))
        {
            Console.Error.WriteLine("Confira o e-mail e as duas senhas de 12 a 128 caracteres.");
            return 1;
        }

        try
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var applied = await db.Database.GetAppliedMigrationsAsync();
            if (!applied.SequenceEqual(db.Database.GetMigrations()))
            {
                Console.Error.WriteLine("Verifique as migrations antes de administrar a conta.");
                return 1;
            }
            var ok = create
                ? await services.GetRequiredService<AccountActivation>()
                    .ProvisionOwnerAsync(id, form.Email, form.Password, CancellationToken.None)
                : await ResetAsync(services.GetRequiredService<UserManager<ApplicationUser>>(), db, id, form);
            if (ok)
            {
                Console.Error.WriteLine("Conta do proprietário configurada.");
                return 0;
            }
            Console.Error.WriteLine("Verifique a política de senha, a identidade e se a base já possui usuários.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Falha na administração da conta ({error.GetType().Name}).");
        }
        return 1;
    }

    private static async Task<bool> ResetAsync(UserManager<ApplicationUser> users, ApplicationDbContext db,
        Guid id, RegisterForm form)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await users.FindByEmailAsync(form.Email);
        if (user is not { EmailConfirmed: true } || user.Id != id) return false;
        var token = await users.GeneratePasswordResetTokenAsync(user);
        if (!(await users.ResetPasswordAsync(user, token, form.Password)).Succeeded ||
            !(await users.SetLockoutEndDateAsync(user, null)).Succeeded ||
            !(await users.ResetAccessFailedCountAsync(user)).Succeeded) return false;
        await transaction.CommitAsync();
        return true;
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && value.Length > 0) value.Length--;
            else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
        Console.Error.WriteLine();
        return value.ToString();
    }
}

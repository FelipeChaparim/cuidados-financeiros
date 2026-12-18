using System.Text;
using System.Net.Mail;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using CuidadosFinanceiros.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("conta")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AccountController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    Setup.PrivateAccess access,
    AccountActivation activation,
    IAccountEmail email,
    IOptions<EmailSettings> emailSettings,
    ILogger<AccountController> logger) : Controller
{
    [AllowAnonymous, HttpGet("cadastro")]
    public IActionResult Register() => View(new RegisterForm());

    [AllowAnonymous, HttpPost("cadastro"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Register(RegisterForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(form);

        var address = form.Email.Trim();
        var user = new ApplicationUser { Id = Guid.NewGuid(), Email = address, UserName = address };
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, form.Password);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" })
        {
            return RegistrationInstructions();
        }

        if (result.Succeeded)
        {
            await SendConfirmationAsync(user, cancellationToken);
            return RegistrationInstructions();
        }

        if (result.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
            or nameof(IdentityErrorDescriber.DuplicateUserName)))
            return RegistrationInstructions();

        AddErrors(result);
        return View(form);
    }

    [AllowAnonymous, HttpGet("confirmar")]
    public IActionResult Confirm(Guid userId, string? code) =>
        TryDecode(userId, code, out _) ? View(new TokenForm { UserId = userId, Code = code! }) : InvalidLink();

    [AllowAnonymous, HttpPost("confirmar"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Confirm(TokenForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || !TryDecode(form.UserId, form.Code, out var token)
            || !await activation.ConfirmAsync(form.UserId, token, cancellationToken))
            return InvalidLink();

        return ShowNotice("Conta confirmada", "Seu espaço pessoal está pronto.", nameof(Login), "Entrar");
    }

    [AllowAnonymous, HttpGet("reenviar-confirmacao")]
    public IActionResult Resend() => View("EmailForm", new EmailForm());

    [AllowAnonymous, HttpPost("reenviar-confirmacao"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Resend(EmailForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View("EmailForm", form);

        var user = await users.FindByEmailAsync(form.Email.Trim());
        if (user is { EmailConfirmed: false })
            await SendConfirmationAsync(user, cancellationToken);

        return RegistrationInstructions();
    }

    [AllowAnonymous, HttpGet("entrar")]
    public IActionResult Login(string? returnUrl = null) =>
        View(new LoginForm { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });

    [AllowAnonymous, HttpPost("entrar"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Login(LoginForm form, [FromServices] SpaceAccess spaces, CancellationToken token)
    {
        if (!ModelState.IsValid)
            return View(form);

        var user = await users.FindByNameAsync(form.Email.Trim());
        var result = user is not null && (!access.Enabled || user.Id == access.OwnerId ||
            (access.FamilyInvites && await spaces.IsFamilyGuestAsync(user.Id, token)))
            ? await signIn.PasswordSignInAsync(user, form.Password, isPersistent: false, lockoutOnFailure: true)
            : Microsoft.AspNetCore.Identity.SignInResult.Failed;
        if (result.Succeeded)
            return Url.IsLocalUrl(form.ReturnUrl)
                ? LocalRedirect(form.ReturnUrl!)
                : RedirectToAction(nameof(SpacesController.Index), "Spaces");

        ModelState.AddModelError("", "Não foi possível entrar. Confira suas credenciais e a confirmação do e-mail.");
        return View(form);
    }

    [Authorize, HttpPost("sair")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(HomeController.Index), "Home");
    }

    [AllowAnonymous, HttpGet("recuperar-senha")]
    public IActionResult Forgot() => View("EmailForm", new EmailForm());

    [AllowAnonymous, HttpPost("recuperar-senha"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Forgot(EmailForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View("EmailForm", form);

        var user = await users.FindByEmailAsync(form.Email.Trim());
        if (user is { EmailConfirmed: true })
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            await SendLinkAsync(user, nameof(Reset), token, "Redefina sua senha",
                "Abra o link para escolher uma nova senha.", cancellationToken);
        }

        return ShowNotice("Recuperação de senha",
            "Se existir uma conta confirmada para o e-mail informado, você receberá as instruções de recuperação.",
            nameof(Login), "Voltar para entrar");
    }

    [AllowAnonymous, HttpGet("redefinir-senha")]
    public IActionResult Reset(Guid userId, string? code) =>
        TryDecode(userId, code, out _) ? View(new ResetForm { UserId = userId, Code = code! }) : InvalidLink();

    [AllowAnonymous, HttpPost("redefinir-senha"), EnableRateLimiting("identidade")]
    public async Task<IActionResult> Reset(ResetForm form)
    {
        if (!TryDecode(form.UserId, form.Code, out var token))
            return InvalidLink();
        if (!ModelState.IsValid)
            return View(form);

        var user = await users.FindByIdAsync(form.UserId.ToString());
        if (user is not { EmailConfirmed: true })
            return InvalidLink();

        var result = await users.ResetPasswordAsync(user, token, form.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken)))
                return InvalidLink();
            AddErrors(result);
            return View(form);
        }

        return ShowNotice("Senha redefinida", "Você já pode entrar com a nova senha.", nameof(Login), "Entrar");
    }

    private async Task SendConfirmationAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await SendLinkAsync(user, nameof(Confirm), token, "Confirme seu e-mail",
            "Abra o link para confirmar seu cadastro no Cuidados Financeiros.", cancellationToken);
    }

    private async Task SendLinkAsync(ApplicationUser user, string action, string token, string subject, string instruction,
        CancellationToken cancellationToken)
    {
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var relativePath = Url.Action(action, "Account", new { userId = user.Id, code })
            ?? throw new InvalidOperationException("A rota de identidade não está disponível.");
        var origin = new Uri(emailSettings.Value.PublicOrigin!);
        var link = new Uri(origin, relativePath);
        try
        {
            await email.SendAsync(user.Email!, subject, instruction, link.AbsoluteUri, cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or IOException)
        {
            logger.LogWarning("Entrega de e-mail de identidade indisponível. Referência {TraceId}.", HttpContext.TraceIdentifier);
        }
    }

    private static bool TryDecode(Guid userId, string? code, out string token)
    {
        token = "";
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(code) || code.Length > 4096)
            return false;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private void AddErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError("", error.Description);
    }

    private ViewResult RegistrationInstructions() => ShowNotice("Confirmação de cadastro",
        "Se o e-mail informado puder ser confirmado, você receberá um link para concluir o cadastro.",
        nameof(Resend), "Reenviar confirmação");

    private ViewResult InvalidLink() => ShowNotice("Link inválido ou expirado",
        "Solicite um novo link de confirmação ou de recuperação.",
        nameof(Login), "Voltar para entrar");

    private ViewResult ShowNotice(string title, string message, string? nextAction = null, string? nextLabel = null) =>
        View("Notice", new Notice(title, message, nextAction, nextLabel));
}

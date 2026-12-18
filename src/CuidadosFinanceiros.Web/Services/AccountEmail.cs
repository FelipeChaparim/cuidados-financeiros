using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace CuidadosFinanceiros.Web.Services;

public sealed class EmailSettings
{
    public string? PublicOrigin { get; set; }
    public string? From { get; set; }
    public string? PickupDirectory { get; set; }
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? SmtpUsername { get; set; }
    public string? SmtpPassword { get; set; }

    public bool HasValidOrigin => Uri.TryCreate(PublicOrigin, UriKind.Absolute, out var origin)
        && origin.Scheme == Uri.UriSchemeHttps && origin.AbsolutePath == "/"
        && string.IsNullOrEmpty(origin.Query) && string.IsNullOrEmpty(origin.Fragment)
        && string.IsNullOrEmpty(origin.UserInfo);

    public bool HasValidSender => MailAddress.TryCreate(From, out _);
    public bool IsSmtpConfigured => !string.IsNullOrWhiteSpace(SmtpHost) && SmtpPort is > 0 and <= 65535
        && string.IsNullOrWhiteSpace(SmtpUsername) == string.IsNullOrWhiteSpace(SmtpPassword);
}

public interface IAccountEmail
{
    Task SendAsync(string recipient, string subject, string instruction, string link, CancellationToken cancellationToken);
}

internal sealed class AccountEmail(IOptions<EmailSettings> options, IWebHostEnvironment environment) : IAccountEmail
{
    public async Task SendAsync(string recipient, string subject, string instruction, string link, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var client = new SmtpClient();
        if (settings.IsSmtpConfigured)
        {
            client.Host = settings.SmtpHost!;
            client.Port = settings.SmtpPort;
            client.EnableSsl = true;
            if (!string.IsNullOrWhiteSpace(settings.SmtpUsername))
                client.Credentials = new NetworkCredential(settings.SmtpUsername, settings.SmtpPassword);
        }
        else
        {
            var directory = Path.GetFullPath(settings.PickupDirectory!, environment.ContentRootPath);
            Directory.CreateDirectory(directory);
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = directory;
        }

        using var message = new MailMessage(settings.From!, recipient, subject, $"{instruction}\n\n{link}\n\nO link expira em duas horas.");
        await client.SendMailAsync(message, cancellationToken);
    }
}

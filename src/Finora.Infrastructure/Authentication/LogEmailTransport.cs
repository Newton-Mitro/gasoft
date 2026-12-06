using System.Text;
using Finora.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Authentication;

public sealed class LogEmailTransport(
    IOptions<EmailOptions> options,
    IHostEnvironment environment) : ISmtpEmailTransport
{
    private static readonly SemaphoreSlim WriteLock = new(1, 1);
    private readonly EmailOptions settings = options.Value;

    public async Task SendAsync(
        SmtpDeliverySettings deliverySettings,
        string email,
        string subject,
        string htmlBody,
        string textBody,
        CancellationToken cancellationToken)
    {
        var path = Path.IsPathRooted(settings.LogPath)
            ? settings.LogPath
            : Path.Combine(environment.ContentRootPath, settings.LogPath);
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("The email log path must include a directory.");
        Directory.CreateDirectory(directory);

        var message = $"""
            [{DateTimeOffset.UtcNow:O}] INFO: Mail sent to log
            From: {SingleLine(deliverySettings.FromName)} <{SingleLine(deliverySettings.FromEmail)}>
            To: {SingleLine(email)}
            Subject: {SingleLine(subject)}
            Content-Type: multipart/alternative

            -- text/plain --
            {textBody}

            -- text/html --
            {htmlBody}
            ----------------------------------------------------------------

            """;

        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(path, message, new UTF8Encoding(false), cancellationToken);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    private static string SingleLine(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();
}

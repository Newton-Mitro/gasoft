using Finora.Application.Abstractions;
using Finora.Infrastructure.Authentication;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class LogEmailTransportTests
{
    [Fact]
    public async Task LogMailerAcceptsAccountEmailAndWritesItToTheConfiguredFile()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), $"finora-mail-{Guid.NewGuid():N}");
        var options = Options.Create(new EmailOptions
        {
            Mailer = "log",
            LogPath = "App_Data/logs/mail.log",
            FrontendBaseUrl = "https://app.example.test",
            FromAddress = "noreply@example.test",
            FromName = "Finora"
        });
        var transport = new LogEmailTransport(options, new TestHostEnvironment(contentRoot));
        var sender = new SmtpEmailSender(options, transport);

        try
        {
            Assert.True(sender.IsConfigured);
            Assert.True(sender.CanSendEmail);

            await sender.SendEmailAsync(
                "customer@example.test",
                "Verify your account",
                "<p>Use this link: <a href=\"https://app.example.test/verify?token=sample\">Verify</a></p>",
                "Use this link: https://app.example.test/verify?token=sample",
                CancellationToken.None);

            var logPath = Path.Combine(contentRoot, "App_Data", "logs", "mail.log");
            var log = await File.ReadAllTextAsync(logPath);
            Assert.Contains("To: customer@example.test", log);
            Assert.Contains("Subject: Verify your account", log);
            Assert.Contains("text/plain", log);
            Assert.Contains("text/html", log);
            Assert.Contains("token=sample", log);
        }
        finally
        {
            if (Directory.Exists(contentRoot))
                Directory.Delete(contentRoot, recursive: true);
        }
    }

    private sealed class TestHostEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(LogEmailTransportTests);
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

using GasStation.Application.Automation;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace GasStation.Infrastructure.Reports;

public sealed class EmailOptions
{
    public const string Section = "Email";
    /// <summary>Mail server name. Empty means no email is sent.</summary>
    public string Host { get; set; } = "";
    /// <summary>587 uses STARTTLS, 465 TLS from the start.</summary>
    public int Port { get; set; } = 587;
    public string UserName { get; set; } = "";
    /// <summary>From the environment or User Secrets only, never from a file in the repo.</summary>
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    public string FromName { get; set; } = "Forecourt";
    /// <summary>Set false only for a mail server on the same private network that has no TLS.</summary>
    public bool RequireTls { get; set; } = true;
    /// <summary>Web address of the app, for the button in the email.</summary>
    public string AppUrl { get; set; } = "";
}

/// <summary>Sends through any SMTP account (Gmail app password, Microsoft 365, the hosting provider…).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    private readonly EmailOptions _o = options.Value;

    public bool IsConfigured => _o.Host.Length > 0 && MailboxAddress.TryParse(_o.From, out _);

    public string? AppUrl => Uri.TryCreate(_o.AppUrl, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" ? _o.AppUrl.TrimEnd('/') : null;

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var mail = new MimeMessage { Subject = message.Subject };
        mail.From.Add(new MailboxAddress(_o.FromName, _o.From));
        foreach (var to in message.To) mail.To.Add(new MailboxAddress("", to));
        var body = new BodyBuilder { HtmlBody = message.Html, TextBody = message.Text };
        foreach (var a in message.Attachments) body.Attachments.Add(a.FileName, a.Content, ContentType.Parse(a.ContentType));
        mail.Body = body.ToMessageBody();

        using var client = new SmtpClient { Timeout = 30_000 };
        try
        {
            var security = _o.Port == 465 ? SecureSocketOptions.SslOnConnect : _o.RequireTls ? SecureSocketOptions.StartTls : SecureSocketOptions.StartTlsWhenAvailable;
            await client.ConnectAsync(_o.Host, _o.Port, security, ct);
            if (_o.UserName.Length > 0) await client.AuthenticateAsync(_o.UserName, _o.Password, ct);
            await client.SendAsync(new SmtpSendRequest(mail), ct);
        }
        catch (AuthenticationException ex) { throw new EmailFailedException("The mail server refused the user name or password.", ex); }
        catch (SmtpCommandException ex) { throw new EmailFailedException($"The mail server refused the email (code {(int)ex.StatusCode}).", ex); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { throw new EmailFailedException("The mail server can't be reached. Check its name, port and security.", ex); }
        // The message is already accepted here, so a problem while saying goodbye must not cause a second email.
        try { await client.DisconnectAsync(true, CancellationToken.None); } catch (Exception) { /* closed by the server */ }
    }
}

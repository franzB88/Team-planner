using System.Reflection;
using System.Text.Json;
using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Options;

namespace TeamPlanner.Api.Common;

/// <summary>A plain-text email. HTML mails can be added later; plain text is enough for links.</summary>
public sealed record EmailMessage(string To, string Subject, string PlainText);

/// <summary>Public service of the Notifications module for sending email.</summary>
public interface IEmailSender
{
    /// <summary>
    /// Hands the message to the mail service. Returns the id the mail service gave the message (the
    /// Communication Services operation id), which its delivery report names later
    /// ; null when the sender has no such id.
    /// </summary>
    Task<string?> SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>
/// The mail service refused a message because too many were sent in a short time (HTTP 429). Azure
/// managed email domains allow only a few mails per minute and hour; a verified own domain allows more.
/// Senders retry later without counting it as a failed attempt.
/// </summary>
public sealed class EmailRateLimitedException(TimeSpan? retryAfter, Exception? inner = null)
    : Exception("The mail service refused the message: too many emails in a short time.", inner)
{
    /// <summary>Shortest wait before the next try; at least <see cref="MinimumWait"/>.</summary>
    public TimeSpan Wait { get; } = retryAfter is { } r && r > MinimumWait ? r : MinimumWait;

    /// <summary>The service often answers "after 0 seconds" while the hourly limit is still used up.</summary>
    public static readonly TimeSpan MinimumWait = TimeSpan.FromMinutes(5);
}

/// <summary>Email settings (configuration section <c>Email</c>).</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary><c>Pickup</c> (write files, local development) or <c>AzureCommunication</c>.</summary>
    public string Provider { get; set; } = "Pickup";

    /// <summary>Folder for the pickup sender.</summary>
    public string PickupDirectory { get; set; } = "../../.local/mail";

    /// <summary>Azure Communication Services endpoint; authentication via managed identity.</summary>
    public string? AzureCommunicationEndpoint { get; set; }

    /// <summary>Verified sender address of the Communication Services email domain.</summary>
    public string SenderAddress { get; set; } = "DoNotReply@teamplanner.local";
}

/// <summary>
/// Development sender: writes each mail as a text file into a folder instead of sending it, so
/// invitation and reset links can be opened locally without a mail server.
/// </summary>
public sealed class PickupDirectoryEmailSender(IOptions<EmailOptions> options, IHostEnvironment env,
    TimeProvider clock, ILogger<PickupDirectoryEmailSender> logger) : IEmailSender
{
    /// <inheritdoc />
    public async Task<string?> SendAsync(EmailMessage message, CancellationToken ct)
    {
        var dir = Path.GetFullPath(Path.Combine(env.ContentRootPath, options.Value.PickupDirectory));
        Directory.CreateDirectory(dir);
        var name = $"{clock.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt";
        var path = Path.Combine(dir, name);
        await File.WriteAllTextAsync(path, $"To: {message.To}\nSubject: {message.Subject}\n\n{message.PlainText}\n", ct);
        logger.LogInformation("Email to {To} written to {Path}", message.To, path);
        return null;
    }
}

/// <summary>
/// Production sender using Azure Communication Services Email in Brazil South. Authenticates with
/// the App Service managed identity, so no secret is configured.
/// </summary>
public sealed class AzureCommunicationEmailSender(EmailClient client, IOptions<EmailOptions> options) : IEmailSender
{
    /// <inheritdoc />
    public async Task<string?> SendAsync(EmailMessage message, CancellationToken ct)
    {
        var mail = new Azure.Communication.Email.EmailMessage(
            options.Value.SenderAddress,
            message.To,
            new EmailContent(message.Subject) { PlainText = message.PlainText });
        try
        {
            // Started: Communication Services queues the mail.
            var operation = await client.SendAsync(WaitUntil.Started, mail, ct);
            return operation.Id;
        }
        catch (RequestFailedException ex) when (ex.Status == 429)
        {
            TimeSpan? retryAfter = ex.GetRawResponse()?.Headers.TryGetValue("Retry-After", out var value) == true
                && int.TryParse(value, out var seconds) ? TimeSpan.FromSeconds(seconds) : null;
            throw new EmailRateLimitedException(retryAfter, ex);
        }
    }
}

/// <summary>
/// Email texts from <c>Localization/{language}/emails.json</c>. User-facing text is never
/// hard-coded (docs/conventions.md). Emails are English only (decided 2026-11-10), whatever the user interface language.
/// </summary>
public sealed class EmailTemplates
{
    private readonly Dictionary<string, Template> _templates;
    private readonly string _appName;

    private sealed record Template(string Subject, string Body);

    public EmailTemplates(IOptions<InstallationOptions> installation)
    {
        _appName = installation.Value.Name;
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("TeamPlanner.Api.Localization.en.emails.json")
            ?? throw new InvalidOperationException("Email templates are missing from the assembly.");
        _templates = JsonSerializer.Deserialize<Dictionary<string, Template>>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Email templates could not be read.");
    }

    /// <summary>
    /// Builds a message from template <paramref name="key"/>, replacing <c>{placeholders}</c>.
    /// <c>{app}</c> is the name of the installation (<see cref="InstallationOptions.Name"/>).
    /// </summary>
    public EmailMessage Render(string key, string to, IReadOnlyDictionary<string, string> values)
    {
        var t = _templates[key];
        return new EmailMessage(to, Fill(t.Subject, values), Fill(t.Body, values));
    }

    // The app name goes in first, so a value that happens to contain "{app}" stays as it is.
    private string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        values.Aggregate(text.Replace("{app}", _appName), (s, kv) => s.Replace("{" + kv.Key + "}", kv.Value));
}

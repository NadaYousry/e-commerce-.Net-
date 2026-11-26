using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Infrastructure.Email;

/// <summary>
/// The values for one template. <see cref="Set"/> values are HTML-encoded when inserted ({{Name}}), so a customer
/// called "&lt;script&gt;" is shown as text. <see cref="SetHtml"/> is only for HTML the server built itself from
/// other templates ({{{Name}}}, three braces).
/// </summary>
public sealed class EmailTemplateModel
{
    internal Dictionary<string, string> Text { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> Html { get; } = new(StringComparer.Ordinal);

    public EmailTemplateModel Set(string name, string? value)
    {
        Text[name] = value ?? string.Empty;
        return this;
    }

    public EmailTemplateModel SetHtml(string name, string html)
    {
        Html[name] = html;
        return this;
    }
}

// The result of rendering a template. The subject is separate from the body because some email clients show the subject in the message list, and the preheader is a short snippet of text that shows in the inbox preview (e.g. Gmail). The preheader is optional; if not provided, the subject is used.
public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);

/// <summary>
/// Fills the HTML templates in Infrastructure/Email/Templates (compiled into the .dll as embedded resources).
/// Content (templates) is kept separate from sending (IEmailSender) and from deciding what to send (NotificationEmails).
/// </summary>
public sealed partial class EmailTemplateRenderer(IOptions<EmailOptions> options, TimeProvider timeProvider)
{
    // {{{Name}}} or {{Name}}. Replaced in ONE pass, so text inserted for one placeholder is never scanned again:
    // a product called "{{Total}}" stays literally "{{Total}}".
    [GeneratedRegex(@"\{\{\{\s*(?<raw>\w+)\s*\}\}\}|\{\{\s*(?<text>\w+)\s*\}\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"[ \t]*\n\s*\n\s*")]
    private static partial Regex BlankLines();

    /// <summary>Renders <paramref name="templateName"/> inside the shared layout (branding, footer).</summary>
    public RenderedEmail Render(string templateName, string subject, EmailTemplateModel model, string? preheader = null)
    {
        var settings = options.Value;
        model.Set("StoreName", settings.StoreName).Set("StorefrontUrl", settings.StorefrontUrl);

        var body = RenderFragment(templateName, model);
        var layout = new EmailTemplateModel()
            .Set("Subject", subject)
            .Set("Preheader", preheader ?? subject)
            .Set("StoreName", settings.StoreName)
            .Set("StorefrontUrl", settings.StorefrontUrl)
            .Set("Year", timeProvider.GetUtcNow().Year.ToString())
            .SetHtml("Body", body);

        return new RenderedEmail(subject, RenderFragment("_Layout", layout), ToPlainText(body));
    }

    /// <summary>Renders one template file without the layout (e.g. a table row).</summary>
    public string RenderFragment(string templateName, EmailTemplateModel model)
    {
        return Placeholder().Replace(LoadTemplate(templateName), match =>
        {
            if (match.Groups["raw"].Success)
            {
                var name = match.Groups["raw"].Value;
                return model.Html.TryGetValue(name, out var html) ? html : throw Missing(templateName, name);
            }

            var textName = match.Groups["text"].Value;
            return model.Text.TryGetValue(textName, out var text) ? WebUtility.HtmlEncode(text) : throw Missing(templateName, textName);
        });
    }

    // A template asking for a value the code doesn't supply is a bug: fail loudly (tests catch it) instead of
    // sending an email with "{{Total}}" in it.
    private static InvalidOperationException Missing(string template, string name) =>
        new($"Email template '{template}' uses {{{{{name}}}}}, but no value was provided.");

    private static string LoadTemplate(string templateName)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"EmailTemplates.{templateName}.html")
            ?? throw new InvalidOperationException($"Email template '{templateName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>A plain-text copy for email clients that don't show HTML.</summary>
    private static string ToPlainText(string html)
    {
        var withBreaks = html.Replace("<br>", "\n").Replace("</p>", "\n\n").Replace("</tr>", "\n").Replace("</h1>", "\n\n");
        var text = WebUtility.HtmlDecode(Tag().Replace(withBreaks, " "));
        var lines = text.Split('\n').Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        return BlankLines().Replace(string.Join('\n', lines), "\n\n").Trim();
    }
}

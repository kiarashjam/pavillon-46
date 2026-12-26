using System.Net;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Localization;
using Pavillon46.Api.Models;

namespace Pavillon46.Api.Services;

public interface IMeetingEmailService
{
    /// <summary>"Nouvelle demande de rendez-vous" to each notification address. Never throws.</summary>
    Task NotifyTeamAsync(MeetingBooking booking, IReadOnlyList<string> recipients, CancellationToken ct = default);

    /// <summary>"We have received your request", in the person's language: what they asked for, not yet confirmed. Never throws; false when it was not sent.</summary>
    Task<bool> SendRequestReceivedAsync(MeetingBooking booking, CancellationToken ct = default);

    /// <summary>The confirmation, once the team approved the request, in the person's language. Never throws; false when it was not sent.</summary>
    Task<bool> SendConfirmationAsync(MeetingBooking booking, CancellationToken ct = default);

    /// <summary>A short note that the team could not take the time asked for, with a link to choose another. Never throws; false when it was not sent.</summary>
    Task<bool> SendDeclinedAsync(MeetingBooking booking, CancellationToken ct = default);

    /// <summary>A short note that the team cancelled a confirmed meeting. Never throws; false when it was not sent.</summary>
    Task<bool> SendCancellationAsync(MeetingBooking booking, CancellationToken ct = default);

    bool IsConfigured { get; }

    /// <summary>The personal booking link someone asked for, in their language. Never throws; false when it was not sent.</summary>
    Task<bool> SendBookingLinkAsync(string email, string firstName, string lang, string url, CancellationToken ct = default);
}

/// <summary>
/// The meeting emails, sent through <see cref="IEmailService"/> (SendGrid).
/// Inline styles only, every value a person typed HTML-encoded. A failure is
/// logged, never thrown: the booking is saved either way.
/// </summary>
public class MeetingEmailService : IMeetingEmailService
{
    public const string ContactEmail = "info@pavillon46.ch";

    private readonly IEmailService _email;
    private readonly SiteOptions _site;
    private readonly ILogger<MeetingEmailService> _logger;

    public MeetingEmailService(IEmailService email, IOptions<SiteOptions> site, ILogger<MeetingEmailService> logger)
    {
        _email = email;
        _site = site.Value;
        _logger = logger;
    }

    public bool IsConfigured => _email.IsConfigured;

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

    private static (DateOnly Date, string Start, string End) When(MeetingBooking b)
    {
        MeetingCalendar.TryParseDate(b.Date, out var date);
        MeetingCalendar.TryParseTime(b.Time, out var start);
        return (date, MeetingCalendar.FormatTime(start), MeetingCalendar.FormatTime(start.AddMinutes(b.DurationMinutes)));
    }

    public async Task NotifyTeamAsync(MeetingBooking booking, IReadOnlyList<string> recipients, CancellationToken ct = default)
    {
        if (recipients.Count == 0) return;
        if (!_email.IsConfigured)
        {
            _logger.LogWarning("meetings.email.team_skipped booking={Booking} reason=sendgrid_not_configured", booking.Id);
            return;
        }

        var t = EmailTranslations.MeetingTeam();
        var (date, start, end) = When(booking);
        var dateText = EmailTranslations.MeetingDate(date, "fr");
        var name = $"{booking.FirstName} {booking.LastName}".Trim();
        var origin = booking.FromInvitation() ? t.FromInvitation(booking.Code) : booking.ViaBookingLink ? t.ViaBookingLink : t.Direct;
        var language = booking.Language == "en" ? "Anglais" : "Français";
        var duration = EmailTranslations.MeetingConfirmation("fr").Duration(booking.DurationMinutes);
        var kind = MeetingKinds.Of(booking.MeetingType);
        var kindText = t.KindValue(kind, booking.Phone);
        var subject = t.Subject(name, $"{dateText} à {start}") + t.KindSubject(kind);
        var adminUrl = _site.Page("admin/meetings");

        var rows = new List<(string Label, string Html, string Plain)>
        {
            (t.NameLabel, $"<strong>{E(name)}</strong>", name),
            (t.EmailLabel, $@"<a href=""mailto:{E(booking.Email)}"" style=""color:#265640;"">{E(booking.Email)}</a>", booking.Email),
            (t.PhoneLabel, $@"<a href=""tel:{E(new string(booking.Phone.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray()))}"" style=""color:#265640;"">{E(booking.Phone)}</a>", booking.Phone),
            (t.DateLabel, E(dateText), dateText),
            (t.TimeLabel, $"{E(start)} – {E(end)}", $"{start} – {end}"),
            (t.DurationLabel, E(duration), duration),
            (t.KindLabel, $"<strong>{E(kindText)}</strong>", kindText),
        };
        // An address or a hotel: where, in the person's own words.
        if (MeetingKinds.NeedsPlace(kind) && !string.IsNullOrWhiteSpace(booking.Place))
            rows.Add((t.PlaceLabel, $"<strong>{E(booking.Place)}</strong>", booking.Place));
        // Who of the team it was given to. An admin's name is typed by an
        // admin: encoded like everything else a person typed.
        if (!string.IsNullOrWhiteSpace(booking.HostName))
            rows.Add((t.HostLabel, E(booking.HostName), booking.HostName));
        rows.AddRange(new (string Label, string Html, string Plain)[]
        {
            (t.OriginLabel, E(origin), origin),
            (t.LanguageLabel, E(language), language),
        });
        if (!string.IsNullOrWhiteSpace(booking.Message))
            rows.Add((t.MessageLabel, E(booking.Message).Replace("\n", "<br/>"), booking.Message));

        var plain = $"{t.Heading}\n\n{t.Intro}\n\n"
            + string.Join("\n", rows.Select(r => $"{r.Label} : {r.Plain}"))
            + $"\n\n{t.Cta} : {adminUrl}";

        var table = string.Concat(rows.Select(r =>
            $@"<tr><td style=""padding:11px 14px;border-bottom:1px solid rgba(38,86,64,0.1);width:32%;font-size:12px;letter-spacing:0.08em;text-transform:uppercase;color:#6f8079;vertical-align:top;"">{E(r.Label)}</td><td style=""padding:11px 14px;border-bottom:1px solid rgba(38,86,64,0.1);font-size:15px;color:#1d2b24;line-height:1.6;"">{r.Html}</td></tr>"));

        var html = Frame("fr", t.Heading, "Pavillon 46 · Rendez-vous", t.Heading, $@"
        <p style=""margin:0 0 20px;font-size:16px;line-height:1.7;color:#3a4a42;"">{E(t.Intro)}</p>
        <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" border=""0"" style=""background:#fff;border:1px solid rgba(38,86,64,0.14);border-radius:12px;border-collapse:separate;overflow:hidden;"">{table}</table>
        <div style=""text-align:center;margin:28px 0 6px;"">
          <a href=""{E(adminUrl)}"" style=""display:inline-block;background:#265640;color:#fff;text-decoration:none;font-size:15px;font-weight:500;padding:13px 30px;border-radius:999px;"">{E(t.Cta)}</a>
        </div>");

        foreach (var to in recipients)
        {
            try
            {
                await _email.SendRawEmailAsync(to, subject, plain, html, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError("meetings.email.team_failed booking={Booking} error={Error}", booking.Id, ex.GetType().Name);
            }
        }
    }

    public Task<bool> SendRequestReceivedAsync(MeetingBooking booking, CancellationToken ct = default) =>
        SendDetailsAsync(booking, confirmed: false, "request", ct);

    public Task<bool> SendConfirmationAsync(MeetingBooking booking, CancellationToken ct = default) =>
        SendDetailsAsync(booking, confirmed: true, "confirmation", ct);

    /// <summary>
    /// The two emails that set out a meeting: the acknowledgement of a request
    /// (what was asked for, and that it waits for the team) and, once approved,
    /// the confirmation (the same details, and what happens on the day).
    /// </summary>
    private async Task<bool> SendDetailsAsync(MeetingBooking booking, bool confirmed, string log, CancellationToken ct)
    {
        if (!_email.IsConfigured)
        {
            _logger.LogWarning("meetings.email.{Kind}_skipped booking={Booking} reason=sendgrid_not_configured", log, booking.Id);
            return false;
        }

        var lang = EmailTranslations.NormalizeLang(booking.Language);
        var t = EmailTranslations.MeetingConfirmation(lang);
        var r = EmailTranslations.MeetingRequest(lang);
        var k = EmailTranslations.MeetingKind(lang);
        var kind = MeetingKinds.Of(booking.MeetingType);
        var (date, start, end) = When(booking);
        var dateText = EmailTranslations.MeetingDate(date, lang);
        var timeText = t.TimeValue(start, end);
        var duration = t.Duration(booking.DurationMinutes);
        var heading = confirmed ? t.Heading(booking.FirstName) : r.Heading(booking.FirstName);
        var intro = confirmed ? t.Intro : r.Intro;

        var details = new List<(string Label, string Value)>
        {
            (t.DateLabel, Capitalise(dateText)),
            (t.TimeLabel, timeText),
            (t.DurationLabel, duration),
            (k.Label, k.Name(kind)),
        };
        // An address or a hotel: the place the person gave. At the club: its
        // address. By phone: the number the team will call. By video: the link
        // comes later, from the team (the confirmation's note says so).
        if (MeetingKinds.NeedsPlace(kind) && !string.IsNullOrWhiteSpace(booking.Place)) details.Add((k.PlaceLabel(kind), booking.Place));
        if (kind == MeetingKinds.InPerson) details.Add((t.PlaceLabel, t.Address));
        if (kind == MeetingKinds.Phone) details.Add((k.PhoneLabel, booking.Phone));
        if (!string.IsNullOrWhiteSpace(booking.Code)) details.Add((t.CodeLabel, booking.Code));
        // A request promises nothing about the day yet: it says only that the
        // team's answer is to come.
        var note = !confirmed ? r.Pending : kind switch
        {
            MeetingKinds.Video => k.VideoNote,
            MeetingKinds.Phone => k.PhoneNote(booking.Phone),
            MeetingKinds.Address or MeetingKinds.Hotel => k.PlaceNote,
            _ => "",
        };

        var plain = $"{heading}\n\n{intro}\n\n"
            // French sets a space before the colon; English does not.
            + string.Join("\n", details.Select(d => lang == "en" ? $"{d.Label}: {d.Value}" : $"{d.Label} : {d.Value}"))
            + (note.Length > 0 ? $"\n\n{note}" : "")
            + $"\n\n{t.Contact} {ContactEmail}\n\n{t.Closing}\n{t.Team}";

        var rows = string.Concat(details.Select((d, i) =>
            $@"<tr><td style=""padding:14px 22px;{(i > 0 ? "border-top:1px solid rgba(38,86,64,0.1);" : "")}"">
              <p style=""margin:0 0 4px;font-size:11px;letter-spacing:0.16em;text-transform:uppercase;color:#8a9a92;"">{E(d.Label)}</p>
              <p style=""margin:0;font-size:17px;font-weight:400;color:#1d2b24;line-height:1.45;"">{E(d.Value)}</p>
            </td></tr>"));

        var html = Frame(lang, heading, confirmed ? t.Eyebrow : r.Eyebrow, heading, $@"
        <p style=""margin:0 0 24px;font-size:16px;line-height:1.75;color:#3a4a42;"">{E(intro)}</p>
        <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" border=""0"" style=""background:#fff;border:1px solid rgba(38,86,64,0.14);border-left:3px solid #ff6e50;border-radius:12px;border-collapse:separate;"">{rows}</table>{(note.Length > 0 ? $@"
        <p style=""margin:22px 0 0;padding:14px 18px;background:#f0ece9;border-radius:10px;font-size:15px;line-height:1.7;color:#1d2b24;"">{E(note)}</p>" : "")}
        <p style=""margin:26px 0 0;font-size:15px;line-height:1.7;color:#3a4a42;"">{E(t.Contact)} <a href=""mailto:{ContactEmail}"" style=""color:#265640;font-weight:500;"">{ContactEmail}</a>.</p>
        <p style=""margin:26px 0 4px;font-size:15px;color:#3a4a42;"">{E(t.Closing)}</p>
        <p style=""margin:0;font-size:16px;color:#265640;font-weight:500;"">{E(t.Team)}</p>");

        try
        {
            var when = $"{dateText}, {start}";
            var subject = !confirmed ? r.Subject(when) : kind == MeetingKinds.InPerson ? t.Subject(when) : k.Subject(kind, when);
            await _email.SendRawEmailAsync(booking.Email, subject, plain, html, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError("meetings.email.{Kind}_failed booking={Booking} error={Error}", log, booking.Id, ex.GetType().Name);
            return false;
        }
    }

    public Task<bool> SendDeclinedAsync(MeetingBooking booking, CancellationToken ct = default)
    {
        var d = EmailTranslations.MeetingDeclined(EmailTranslations.NormalizeLang(booking.Language));
        return SendNoticeAsync(booking, d.Subject, d.Heading, d.Body, d.Body2, d.Cta, d.Contact, "declined", ct);
    }

    public Task<bool> SendCancellationAsync(MeetingBooking booking, CancellationToken ct = default)
    {
        var c = EmailTranslations.MeetingCancellation(EmailTranslations.NormalizeLang(booking.Language));
        return SendNoticeAsync(booking, c.Subject, c.Heading, c.Body, c.Body2, c.Cta, c.Contact, "cancellation", ct);
    }

    /// <summary>
    /// The two short notes that a time will not happen — a request declined, a
    /// confirmed meeting cancelled: what and when, then a button back to the
    /// booking page to choose another time.
    /// </summary>
    private async Task<bool> SendNoticeAsync(
        MeetingBooking booking,
        Func<string, string> subject,
        string heading,
        Func<string, string, string> bodyOf,
        string body2,
        string cta,
        string contact,
        string log,
        CancellationToken ct)
    {
        if (!_email.IsConfigured)
        {
            _logger.LogWarning("meetings.email.{Kind}_skipped booking={Booking} reason=sendgrid_not_configured", log, booking.Id);
            return false;
        }

        var lang = EmailTranslations.NormalizeLang(booking.Language);
        var (date, start, _) = When(booking);
        var when = lang == "en"
            ? $"{EmailTranslations.MeetingDate(date, lang)} at {start}"
            : $"{EmailTranslations.MeetingDate(date, lang)} à {start}";
        var name = string.IsNullOrWhiteSpace(booking.FirstName) ? booking.Email : booking.FirstName;
        var body = bodyOf(name, when);
        var url = _site.Page(lang == "en" ? "en/meeting" : "rendez-vous");

        var plain = $"{heading}\n\n{body}\n\n{body2}\n\n{cta}{(lang == "en" ? ":" : " :")} {url}\n\n{contact} {ContactEmail}";
        var html = Frame(lang, heading, "Pavillon 46", heading, $@"
        <p style=""margin:0 0 18px;font-size:16px;line-height:1.75;color:#3a4a42;"">{E(body)}</p>
        <p style=""margin:0 0 26px;font-size:16px;line-height:1.75;color:#3a4a42;"">{E(body2)}</p>
        <div style=""text-align:center;margin:8px 0;"">
          <a href=""{E(url)}"" style=""display:inline-block;background:#ff6e50;color:#fff;text-decoration:none;font-size:16px;font-weight:500;padding:14px 34px;border-radius:999px;"">{E(cta)}</a>
        </div>
        <p style=""margin:26px 0 0;font-size:14px;line-height:1.7;color:#6f8079;text-align:center;"">{E(contact)} <a href=""mailto:{ContactEmail}"" style=""color:#265640;"">{ContactEmail}</a></p>");

        try
        {
            await _email.SendRawEmailAsync(booking.Email, subject(when), plain, html, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError("meetings.email.{Kind}_failed booking={Booking} error={Error}", log, booking.Id, ex.GetType().Name);
            return false;
        }
    }

    public async Task<bool> SendBookingLinkAsync(string email, string firstName, string lang, string url, CancellationToken ct = default)
    {
        if (!_email.IsConfigured)
        {
            _logger.LogWarning("meetings.email.link_skipped reason=sendgrid_not_configured");
            return false;
        }

        lang = EmailTranslations.NormalizeLang(lang);
        var t = EmailTranslations.MeetingLink(lang);
        var days = (int)MeetingLinkTokenService.Lifetime.TotalDays;
        var greeting = t.Greeting(MeetingRules.OneLine(firstName));
        var note = t.Note(days);

        var plain = $"{greeting}\n\n{t.Body}\n\n{t.Cta}{(lang == "en" ? ":" : " :")} {url}\n\n{note}\n\n{t.Contact} {ContactEmail}";
        var html = Frame(lang, t.Subject, t.Eyebrow, t.Heading, $@"
        <p style=""margin:0 0 14px;font-size:16px;line-height:1.75;color:#3a4a42;"">{E(greeting)}</p>
        <p style=""margin:0 0 28px;font-size:16px;line-height:1.75;color:#3a4a42;"">{E(t.Body)}</p>
        <div style=""text-align:center;margin:8px 0;"">
          <a href=""{E(url)}"" style=""display:inline-block;background:#ff6e50;color:#fff;text-decoration:none;font-size:16px;font-weight:500;padding:14px 34px;border-radius:999px;"">{E(t.Cta)}</a>
        </div>
        <p style=""margin:26px 0 0;font-size:14px;line-height:1.7;color:#6f8079;text-align:center;"">{E(note)}</p>
        <p style=""margin:14px 0 0;font-size:14px;line-height:1.7;color:#6f8079;text-align:center;"">{E(t.Contact)} <a href=""mailto:{ContactEmail}"" style=""color:#265640;"">{ContactEmail}</a></p>");

        try
        {
            await _email.SendRawEmailAsync(email, t.Subject, plain, html, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError("meetings.email.link_failed error={Error}", ex.GetType().Name);
            return false;
        }
    }

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>The club's email frame (<see cref="EmailFrame"/>), shared with the referral notice.</summary>
    private string Frame(string lang, string title, string eyebrow, string heading, string content) =>
        EmailFrame.Html(_site.Page("images/logo.png"), lang, title, eyebrow, heading, content);
}

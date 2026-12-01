using System.Net;

namespace Pavillon46.Api.Services;

/// <summary>
/// The club's email frame, shared by the meeting emails and the referral notice: deep green
/// surround, cream card, logo, eyebrow, light heading, coral rule. Inline styles only; the
/// title, eyebrow and heading are HTML-encoded here, <c>content</c> is HTML the caller built
/// (and encoded) itself.
/// </summary>
internal static class EmailFrame
{
    public static string Html(string logoUrl, string lang, string title, string eyebrow, string heading, string content)
    {
        static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
        var year = DateTime.UtcNow.Year;
        var place = lang == "en" ? "La Croix-sur-Lutry, Switzerland" : "La Croix-sur-Lutry, Suisse";
        return $@"<!DOCTYPE html>
<html lang=""{lang}"">
<head><meta charset=""UTF-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1.0""><title>{E(title)}</title></head>
<body style=""margin:0;padding:0;background:#0e271e;font-family:Jost,'Helvetica Neue',Arial,sans-serif;color:#1d2b24;"">
  <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" border=""0"" style=""background:#0e271e;padding:32px 0;""><tr><td align=""center"" style=""padding:0 12px;"">
    <table role=""presentation"" width=""600"" cellspacing=""0"" cellpadding=""0"" border=""0"" style=""max-width:600px;width:100%;background:#fcf8f7;border-radius:18px;overflow:hidden;box-shadow:0 24px 60px rgba(0,0,0,0.35);"">
      <tr><td style=""background-color:#15362a;background:linear-gradient(135deg,#1f4a39 0%,#15362a 60%,#0e271e 100%);padding:44px 36px 38px;text-align:center;"">
        <img src=""{logoUrl}"" alt=""Pavillon 46"" width=""148"" style=""display:inline-block;max-width:148px;width:100%;height:auto;filter:brightness(0) invert(1);opacity:.96;margin-bottom:22px;""/>
        <p style=""margin:0 0 10px;font-size:11px;letter-spacing:0.28em;text-transform:uppercase;color:#e0bffc;font-weight:600;"">{E(eyebrow)}</p>
        <h1 style=""margin:0;font-size:30px;line-height:1.2;font-weight:300;color:#fff;letter-spacing:0.01em;"">{E(heading)}</h1>
        <div style=""width:46px;height:2px;background:#ff6e50;margin:18px auto 0;border-radius:2px;""></div>
      </td></tr>
      <tr><td style=""padding:36px 36px 34px;"">{content}
      </td></tr>
      <tr><td style=""padding:24px 36px;background:#f0ece9;border-top:1px solid rgba(38,86,64,0.1);text-align:center;"">
        <p style=""margin:0;font-size:12px;color:#8a9a92;line-height:1.7;"">© {year} Pavillon 46 — {E(place)}</p>
      </td></tr>
    </table>
  </td></tr></table>
</body></html>";
    }
}

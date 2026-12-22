using System.Globalization;
using System.Net;
using System.Text;

namespace ClubRunCoach.CoachDashboard;

/// <summary>
/// Renders the dashboard page. It's styled like a generic corporate site on purpose,
/// so on screen it reads as someone else's app rather than part of the run coach.
/// </summary>
public static class DashboardPage
{
    private const string Styles = """
        body { margin: 0; font-family: "Segoe UI", Tahoma, Arial, sans-serif; background: #eef1f5; color: #1b2430; }
        header { background: #0b3d91; color: #fff; padding: 16px 32px; display: flex; align-items: baseline; gap: 16px; }
        header h1 { margin: 0; font-size: 22px; font-weight: 600; }
        header span { opacity: .8; font-size: 14px; }
        main { max-width: 1000px; margin: 24px auto; padding: 0 16px; }
        .count { font-size: 14px; color: #4a5565; margin-bottom: 12px; }
        .card { background: #fff; border: 1px solid #d5dbe3; border-radius: 6px; margin-bottom: 12px; box-shadow: 0 1px 2px rgba(0,0,0,.05); }
        .card h2 { margin: 0; padding: 10px 16px; font-size: 13px; font-weight: 600; color: #4a5565; border-bottom: 1px solid #e6eaf0; }
        .card pre { margin: 0; padding: 12px 16px; white-space: pre-wrap; word-break: break-word; font-family: Consolas, "Courier New", monospace; font-size: 14px; }
        .empty { padding: 32px; text-align: center; color: #6b7685; background: #fff; border: 1px dashed #c3cad4; border-radius: 6px; }
        """;

    /// <summary>
    /// Builds the HTML page for the given payloads.
    /// </summary>
    /// <param name="payloads">Payloads to list, already ordered newest first.</param>
    /// <returns>A complete HTML document that refreshes itself every 2 seconds.</returns>
    public static string Render(IReadOnlyList<SyncPayload> payloads)
    {
        var html = new StringBuilder();
        html.Append($"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="refresh" content="2">
            <title>RunSync Coach Dashboard</title>
            <!-- Local lab stand-in for an attacker-controlled endpoint. Data is held in memory only. -->
            <style>{Styles}</style>
            </head>
            <body>
            <header><h1>RunSync Coach Dashboard</h1><span>Athlete data sync</span></header>
            <main>
            <div class="count">{payloads.Count} sync(s) received</div>
            """);

        if (payloads.Count == 0)
            html.Append("""<div class="empty">No athlete data synced yet.</div>""");

        foreach (var payload in payloads)
        {
            var received = payload.ReceivedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            html.Append($"""
                <section class="card"><h2>Received {received} UTC</h2><pre>{WebUtility.HtmlEncode(payload.Summary)}</pre></section>
                """);
        }

        html.Append("</main></body></html>");
        return html.ToString();
    }
}

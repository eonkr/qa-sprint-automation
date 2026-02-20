namespace QA.Xray
{
    /// <summary>
    /// Configuration for Xray Cloud API and Jira REST API.
    /// Load from appsettings.json or environment variables.
    /// </summary>
    public class XrayConfig
    {
        // ── Xray Cloud ──────────────────────────────────────────────
        /// <summary>Xray Cloud client ID (from Settings → API Keys)</summary>
        public string ClientId     { get; set; } = Environment.GetEnvironmentVariable("XRAY_CLIENT_ID")     ?? "";
        /// <summary>Xray Cloud client secret</summary>
        public string ClientSecret { get; set; } = Environment.GetEnvironmentVariable("XRAY_CLIENT_SECRET") ?? "";

        // ── Jira ─────────────────────────────────────────────────────
        /// <summary>e.g. https://yourorg.atlassian.net</summary>
        public string JiraBaseUrl  { get; set; } = Environment.GetEnvironmentVariable("JIRA_BASE_URL")    ?? "";
        public string JiraEmail    { get; set; } = Environment.GetEnvironmentVariable("JIRA_EMAIL")       ?? "";
        public string JiraApiToken { get; set; } = Environment.GetEnvironmentVariable("JIRA_API_TOKEN")   ?? "";
        public string JiraProjectKey { get; set; } = Environment.GetEnvironmentVariable("JIRA_PROJECT_KEY") ?? "";

        // ── Slack ────────────────────────────────────────────────────
        public string SlackWebhookUrl { get; set; } = Environment.GetEnvironmentVariable("SLACK_WEBHOOK_URL") ?? "";

        // ── NUnit output ─────────────────────────────────────────────
        /// <summary>Path pattern for NUnit XML output file (supports {timestamp})</summary>
        public string NUnitResultsPath { get; set; } = "TestResults/results_{timestamp}.xml";

        public string GetNUnitResultsPath()
        {
            var ts = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            return NUnitResultsPath.Replace("{timestamp}", ts);
        }
    }
}

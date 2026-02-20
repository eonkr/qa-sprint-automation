using NUnit.Framework;
using NUnit.Framework.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace QA.Xray
{
    /// <summary>
    /// NUnit ITestListener that automatically:
    ///  1. Collects test results from the NUnit run
    ///  2. Submits XML to Xray via XrayApiClient
    ///  3. Updates Jira QA labels (SQA→QAR on pass, QA_BLOCKED on fail)
    ///  4. Posts a Jira comment and Slack notification with results
    ///
    /// Usage: Add [assembly: NUnit.Framework.Interfaces.ITestListener(typeof(XrayResultReporter))]
    ///        OR register manually in your test setup.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public class XrayResultReporterAttribute : Attribute { }

    public class XrayResultReporter : ITestListener
    {
        private readonly XrayConfig _config;
        private readonly XrayApiClient _xrayClient;
        private readonly JiraLabelUpdater _jiraUpdater;
        private readonly string _jiraIssueKey;
        private readonly string _xrayTestExecKey;

        private readonly List<TestResultRecord> _results = new();
        private DateTime _runStart;

        /// <summary>
        /// Instantiate via your test fixture or using appsettings / env vars.
        /// </summary>
        /// <param name="jiraIssueKey">The Jira story/bug issue key this test run covers (e.g. "PROJ-42")</param>
        /// <param name="xrayTestExecKey">The Xray Test Execution issue key (e.g. "PROJ-99")</param>
        public XrayResultReporter(string jiraIssueKey, string xrayTestExecKey)
        {
            _config          = new XrayConfig();
            _xrayClient      = new XrayApiClient(_config);
            _jiraUpdater     = new JiraLabelUpdater(_config);
            _jiraIssueKey    = jiraIssueKey;
            _xrayTestExecKey = xrayTestExecKey;
        }

        // ─────────────────────────────────────────────────
        // ITestListener Hooks
        // ─────────────────────────────────────────────────

        public void RunStarted(string name, int testCount)
        {
            _runStart = DateTime.UtcNow;
            Console.WriteLine($"[XrayReporter] Run started: {name} | {testCount} tests");
        }

        public void TestStarted(ITest test)
        {
            // No-op; individual test detail captured in TestFinished
        }

        public void TestFinished(ITestResult result)
        {
            if (result.HasChildren) return; // Only leaf test cases

            _results.Add(new TestResultRecord
            {
                Name      = result.FullName,
                Status    = MapNUnitStatus(result.ResultState),
                Duration  = result.Duration,
                Message   = result.Message ?? string.Empty,
                StackTrace = result.StackTrace ?? string.Empty
            });
        }

        public void RunFinished(ITestResult result)
        {
            Console.WriteLine($"[XrayReporter] Run finished. Reporting to Xray...");
            Task.Run(async () => await ReportAsync()).GetAwaiter().GetResult();
        }

        // ─────────────────────────────────────────────────
        // Main Reporting Logic
        // ─────────────────────────────────────────────────

        private async Task ReportAsync()
        {
            try
            {
                await _xrayClient.AuthenticateAsync();

                // Build NUnit XML in memory
                var xmlPath = BuildNUnitXml();

                // Upload to Xray
                var importResult = await _xrayClient.ImportNUnitResultsAsync(xmlPath, _xrayTestExecKey);

                // Evaluate overall outcome
                bool allPass = _results.All(r => r.Status == XrayStatus.PASSED);
                bool anyFail = _results.Any(r => r.Status == XrayStatus.FAILED);

                // Update Jira labels
                await _jiraUpdater.RotateQALabelAsync(_jiraIssueKey, allPass, anyFail);

                // Post Jira comment
                var comment = BuildJiraComment(importResult.Key, allPass, anyFail);
                await _jiraUpdater.PostCommentAsync(_jiraIssueKey, comment);

                // Post Slack notification
                await PostSlackSummaryAsync(importResult.Key, allPass, anyFail);

                Console.WriteLine($"[XrayReporter] Done. Jira labels and comments updated.");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[XrayReporter] ERROR: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────
        // NUnit XML Builder (NUnit 3 format)
        // ─────────────────────────────────────────────────

        private string BuildNUnitXml()
        {
            var today   = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            var path    = _config.GetNUnitResultsPath();

            int passed  = _results.Count(r => r.Status == XrayStatus.PASSED);
            int failed  = _results.Count(r => r.Status == XrayStatus.FAILED);
            int skipped = _results.Count(r => r.Status == XrayStatus.TODO);
            var total   = _results.Count;
            var result  = failed > 0 ? "Failed" : "Passed";
            var duration = (DateTime.UtcNow - _runStart).TotalSeconds;

            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\"?>");
            sb.AppendLine($"<test-run id=\"1\" name=\"QATestRun\" fullname=\"QATestRun\" " +
                          $"testcasecount=\"{total}\" result=\"{result}\" total=\"{total}\" " +
                          $"passed=\"{passed}\" failed=\"{failed}\" skipped=\"{skipped}\" " +
                          $"duration=\"{duration:F3}\" start-time=\"{_runStart:o}\" end-time=\"{DateTime.UtcNow:o}\">");
            sb.AppendLine($"  <test-suite type=\"Assembly\" name=\"QATests\" result=\"{result}\" " +
                          $"total=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" skipped=\"{skipped}\">");

            foreach (var r in _results)
            {
                var tcResult = r.Status == XrayStatus.PASSED ? "Passed"
                             : r.Status == XrayStatus.FAILED ? "Failed" : "Skipped";
                sb.AppendLine($"    <test-case id=\"{Guid.NewGuid()}\" name=\"{Escape(r.Name)}\" " +
                              $"fullname=\"{Escape(r.Name)}\" result=\"{tcResult}\" duration=\"{r.Duration:F3}\">");
                if (!string.IsNullOrEmpty(r.Message))
                {
                    sb.AppendLine($"      <failure><message><![CDATA[{r.Message}]]></message>");
                    if (!string.IsNullOrEmpty(r.StackTrace))
                        sb.AppendLine($"        <stack-trace><![CDATA[{r.StackTrace}]]></stack-trace>");
                    sb.AppendLine("      </failure>");
                }
                sb.AppendLine("    </test-case>");
            }

            sb.AppendLine("  </test-suite>");
            sb.AppendLine("</test-run>");

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, sb.ToString());
            Console.WriteLine($"[XrayReporter] NUnit XML written to: {path}");
            return path;
        }

        // ─────────────────────────────────────────────────
        // Comment & Slack
        // ─────────────────────────────────────────────────

        private string BuildJiraComment(string execKey, bool allPass, bool anyFail)
        {
            var icon    = allPass ? "✅" : anyFail ? "❌" : "⚠️";
            var outcome = allPass ? "All tests PASSED" : anyFail ? "Tests FAILED" : "Tests SKIPPED/INCONCLUSIVE";
            var passed  = _results.Count(r => r.Status == XrayStatus.PASSED);
            var failed  = _results.Count(r => r.Status == XrayStatus.FAILED);
            var total   = _results.Count;

            var sb = new StringBuilder();
            sb.AppendLine($"{icon} *Xray Test Execution Completed*");
            sb.AppendLine($"• Execution: [{execKey}]");
            sb.AppendLine($"• Outcome: {outcome}");
            sb.AppendLine($"• Results: {passed}/{total} passed | {failed} failed");
            sb.AppendLine($"• Time: {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC");

            if (allPass)
                sb.AppendLine("\n_QA label updated: SQA → QAR (Ready for Review)_");
            else if (anyFail)
                sb.AppendLine($"\n_QA label added: QA_BLOCKED_{DateTime.UtcNow:yyyyMMdd}_");

            return sb.ToString();
        }

        private async Task PostSlackSummaryAsync(string execKey, bool allPass, bool anyFail)
        {
            if (string.IsNullOrWhiteSpace(_config.SlackWebhookUrl)) return;

            var icon    = allPass ? "✅" : anyFail ? "❌" : "⚠️";
            var outcome = allPass ? "All tests PASSED" : anyFail ? "Tests FAILED" : "Inconclusive";
            var passed  = _results.Count(r => r.Status == XrayStatus.PASSED);
            var total   = _results.Count;

            var payload = new
            {
                blocks = new object[]
                {
                    new { type="header", text=new{type="plain_text", text=$"{icon} Xray Execution: {_jiraIssueKey}", emoji=true }},
                    new { type="section", fields=new[]
                    {
                        new{type="mrkdwn", text=$"*Execution:* {execKey}"},
                        new{type="mrkdwn", text=$"*Outcome:* {outcome}"}
                    }},
                    new { type="section", fields=new[]
                    {
                        new{type="mrkdwn", text=$"*Tests:* {passed}/{total} passed"},
                        new{type="mrkdwn", text=$"*Label:* {(allPass ? "→ QAR" : anyFail ? "→ QA_BLOCKED" : "no change")}"}
                    }},
                    new { type="divider" }
                }
            };

            using var http = new HttpClient();
            await http.PostAsJsonAsync(_config.SlackWebhookUrl, payload);
        }

        // ─────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────

        private static XrayStatus MapNUnitStatus(ResultState state)
        {
            if (state == ResultState.Success)            return XrayStatus.PASSED;
            if (state == ResultState.Failure ||
                state == ResultState.Error)              return XrayStatus.FAILED;
            return XrayStatus.TODO;                      // Skipped / Inconclusive
        }

        private static string Escape(string s) =>
            s.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;").Replace("\"","&quot;");

        private enum XrayStatus { PASSED, FAILED, TODO }

        private record TestResultRecord
        {
            public string Name       { get; init; } = "";
            public XrayStatus Status { get; init; }
            public double Duration   { get; init; }
            public string Message    { get; init; } = "";
            public string StackTrace { get; init; } = "";
        }
    }
}

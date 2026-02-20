using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace QA.Xray
{
    /// <summary>
    /// Handles Jira REST API calls for QA label rotation and comments.
    /// Used by XrayResultReporter after test execution completes.
    /// </summary>
    public class JiraLabelUpdater
    {
        private readonly XrayConfig _config;
        private readonly HttpClient _http;

        public JiraLabelUpdater(XrayConfig config)
        {
            _config = config;
            _http   = new HttpClient { BaseAddress = new Uri(config.JiraBaseUrl.TrimEnd('/') + "/") };

            var credentials = Convert.ToBase64String(
                Encoding.ASCII.GetBytes($"{config.JiraEmail}:{config.JiraApiToken}"));
            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", credentials);
            _http.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        }

        /// <summary>
        /// Rotates the QA label on a Jira issue based on Xray test results:
        ///  - All pass  → add QAR_YYYYMMDD  (moves issue to QA Review)
        ///  - Any fail  → add QA_BLOCKED_YYYYMMDD
        ///  - Otherwise → add QA_TODO_YYYYMMDD
        /// </summary>
        public async Task RotateQALabelAsync(string issueKey, bool allPass, bool anyFail)
        {
            var today         = DateTime.UtcNow.ToString("yyyyMMdd");
            string labelToAdd = allPass  ? $"QAR_{today}"
                              : anyFail  ? $"QA_BLOCKED_{today}"
                              :             $"QA_TODO_{today}";

            Console.WriteLine($"[Jira] Adding label '{labelToAdd}' to {issueKey}...");

            var payload = new
            {
                update = new
                {
                    labels = new[] { new { add = labelToAdd } }
                }
            };

            var json     = JsonSerializer.Serialize(payload);
            var content  = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PutAsync($"rest/api/3/issue/{issueKey}", content);

            if (response.IsSuccessStatusCode)
                Console.WriteLine($"[Jira] Label '{labelToAdd}' added to {issueKey}.");
            else
            {
                var err = await response.Content.ReadAsStringAsync();
                Console.Error.WriteLine($"[Jira] Label update failed [{response.StatusCode}]: {err}");
            }
        }

        /// <summary>
        /// Posts a plain-text comment to a Jira issue using Atlassian Document Format (ADF).
        /// </summary>
        public async Task PostCommentAsync(string issueKey, string commentText)
        {
            Console.WriteLine($"[Jira] Posting comment to {issueKey}...");

            var payload = new
            {
                body = new
                {
                    type    = "doc",
                    version = 1,
                    content = new[]
                    {
                        new
                        {
                            type    = "paragraph",
                            content = new[]
                            {
                                new { type = "text", text = commentText }
                            }
                        }
                    }
                }
            };

            var json     = JsonSerializer.Serialize(payload);
            var content  = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync($"rest/api/3/issue/{issueKey}/comment", content);

            if (response.IsSuccessStatusCode)
                Console.WriteLine($"[Jira] Comment posted to {issueKey}.");
            else
            {
                var err = await response.Content.ReadAsStringAsync();
                Console.Error.WriteLine($"[Jira] Comment post failed [{response.StatusCode}]: {err}");
            }
        }
    }
}

using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.IO;
using System.Net.Http.Json;

namespace QA.Xray
{
    /// <summary>
    /// Xray Cloud REST API v2 client.
    /// Handles authentication and test execution operations.
    /// </summary>
    public class XrayApiClient : IDisposable
    {
        private readonly HttpClient _http;
        private readonly XrayConfig _config;
        private string? _bearerToken;

        public XrayApiClient(XrayConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _http = new HttpClient { BaseAddress = new Uri("https://xray.cloud.getxray.app/api/v2/") };
        }

        // ─────────────────────────────────────────────────
        // Authentication
        // ─────────────────────────────────────────────────

        /// <summary>Authenticates with Xray Cloud and stores the bearer token.</summary>
        public async Task AuthenticateAsync()
        {
            var payload = new
            {
                client_id     = _config.ClientId,
                client_secret = _config.ClientSecret
            };

            var response = await _http.PostAsJsonAsync("authenticate", payload);
            response.EnsureSuccessStatusCode();

            // Token is returned as a quoted JSON string
            var raw = await response.Content.ReadAsStringAsync();
            _bearerToken = raw.Trim('"');

            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _bearerToken);

            Console.WriteLine("[Xray] Authenticated successfully.");
        }

        // ─────────────────────────────────────────────────
        // Import NUnit Results
        // ─────────────────────────────────────────────────

        /// <summary>
        /// Imports a NUnit XML results file into an existing Xray Test Execution.
        /// </summary>
        /// <param name="nunitXmlPath">Local path to the NUnit 3 XML results file.</param>
        /// <param name="testExecKey">Jira issue key of the Test Execution (e.g. "PROJ-123").</param>
        /// <returns>The Xray Test Execution issue key.</returns>
        public async Task<XrayImportResult> ImportNUnitResultsAsync(string nunitXmlPath, string testExecKey)
        {
            EnsureAuthenticated();

            if (!File.Exists(nunitXmlPath))
                throw new FileNotFoundException($"NUnit results file not found: {nunitXmlPath}");

            using var form = new MultipartFormDataContent();

            // Attach the NUnit XML file
            var xmlBytes    = await File.ReadAllBytesAsync(nunitXmlPath);
            var fileContent = new ByteArrayContent(xmlBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/xml");
            form.Add(fileContent, "file", Path.GetFileName(nunitXmlPath));

            // Attach execution key so Xray links to existing issue
            if (!string.IsNullOrWhiteSpace(testExecKey))
                form.Add(new StringContent(testExecKey), "testExecKey");

            Console.WriteLine($"[Xray] Importing results to execution {testExecKey}...");

            var response = await _http.PostAsync("import/execution/nunit", form);
            var body     = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Xray import failed [{response.StatusCode}]: {body}");

            var result = JsonSerializer.Deserialize<XrayImportResult>(body,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new XrayImportResult();

            Console.WriteLine($"[Xray] Import successful. Execution key: {result.Key}");
            return result;
        }

        // ─────────────────────────────────────────────────
        // Get Test Execution Results
        // ─────────────────────────────────────────────────

        /// <summary>
        /// Retrieves all test cases and their statuses for a given Test Execution.
        /// </summary>
        public async Task<XrayTestResult[]> GetTestExecutionResultsAsync(string testExecKey)
        {
            EnsureAuthenticated();

            var response = await _http.GetAsync($"testexec/{testExecKey}/test");
            var body     = await response.Content.ReadAsStringAsync();
            response.EnsureSuccessStatusCode();

            return JsonSerializer.Deserialize<XrayTestResult[]>(body,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? Array.Empty<XrayTestResult>();
        }

        // ─────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────

        private void EnsureAuthenticated()
        {
            if (string.IsNullOrWhiteSpace(_bearerToken))
                throw new InvalidOperationException("Not authenticated. Call AuthenticateAsync() first.");
        }

        public void Dispose() => _http.Dispose();
    }

    // ─────────────────────────────────────────────────
    // DTOs
    // ─────────────────────────────────────────────────

    public class XrayImportResult
    {
        public string Key  { get; set; } = string.Empty;
        public string Id   { get; set; } = string.Empty;
        public string Self { get; set; } = string.Empty;
    }

    public class XrayTestResult
    {
        public string Id            { get; set; } = string.Empty;
        public string Key           { get; set; } = string.Empty;
        public string Summary       { get; set; } = string.Empty;
        public string Status        { get; set; } = string.Empty;  // PASSED | FAILED | TODO
        public string? Comment      { get; set; }
    }
}

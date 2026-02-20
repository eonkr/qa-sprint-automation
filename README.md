# QA Sprint Automation System

A complete QA sprint tracking pipeline connecting **Jira**, **Postman Flows**, **Slack**, **Xray**, and an interactive **Sprint Heatmap**.

---

## 📁 Project Structure

```
qa-sprint-automation/
├── jira/
│   ├── qa_dashboard_filter.jql     ← Jira saved filter / board quick filters
│   └── automation_rules.md         ← Step-by-step Jira Automation rule configs
├── postman/
│   ├── QA_Sprint_Env.postman_environment.json  ← Import into Postman
│   ├── QA_Sprint_Collection.postman_collection.json  ← Import into Postman
│   └── flows/                      ← Postman Flow JSONs (import in Postman Flows UI)
├── xray/
│   ├── XrayConfig.cs               ← Config (reads env vars)
│   ├── XrayApiClient.cs            ← Xray Cloud REST client (auth + import)
│   ├── JiraLabelUpdater.cs         ← Jira label rotation + ADF comments
│   ├── XrayResultReporter.cs       ← NUnit ITestListener — auto-reports to Xray
│   └── QA.XrayReporter.csproj      ← .NET 8 project file
├── sprint-heatmap/
│   ├── index.html                  ← Heatmap dashboard (open in browser)
│   └── data/
│       └── sprint_snapshot_sample.json  ← Sample sprint data
└── README.md
```

---

## 🚀 Quick Start

### 1 — Set Environment Variables (Xray / Jira C#)

```bash
export JIRA_BASE_URL="https://yourorg.atlassian.net"
export JIRA_EMAIL="your@email.com"
export JIRA_API_TOKEN="your_jira_token"
export JIRA_PROJECT_KEY="PROJ"
export XRAY_CLIENT_ID="your_xray_client_id"
export XRAY_CLIENT_SECRET="your_xray_client_secret"
export SLACK_WEBHOOK_URL="https://hooks.slack.com/services/..."
```

### 2 — Import into Postman

1. **File → Import** → select `postman/QA_Sprint_Env.postman_environment.json`
2. **File → Import** → select `postman/QA_Sprint_Collection.postman_collection.json`
3. Set active environment to **QA Sprint Automation**
4. Fill in your values in the environment (JIRA_BASE_URL, tokens, etc.)

### 3 — Configure Jira Automations

See `jira/automation_rules.md` for each rule. Set up via:
**Jira → Project Settings → Automation → Create Rule**

### 4 — Save JQL Dashboard Filter

Copy from `jira/qa_dashboard_filter.jql` and save via **Jira → Filters → Create filter**.

### 5 — Run the Sprint Heatmap

```bash
open sprint-heatmap/index.html
```

Click **Load Sample Data** to see the heatmap with demo sprint data.  
To use live data: configure the **Daily Sprint Status** Postman Flow to write `data/sprint_snapshot_YYYYMMDD.json`, then update the `loadData()` call in `index.html`.

### 6 — NUnit + Xray Integration

Add to your NUnit test project:

```csharp
// In your test fixture:
[SetUp]
public void Setup()
{
    var reporter = new XrayResultReporter(
        jiraIssueKey:    "PROJ-42",   // The Jira story being tested
        xrayTestExecKey: "PROJ-99"    // The Xray Test Execution issue
    );
    TestContext.AddFormatter(obj => reporter); // Register as listener
}
```

Or register via your test runner configuration. Run tests normally:

```bash
dotnet test --logger "trx;LogFileName=results.trx"
```

The reporter will automatically:
- Upload NUnit XML to Xray
- Rotate Jira QA label (SQA → QAR on pass, QA_BLOCKED on fail)
- Post a comment on the Jira issue
- Send a Slack notification

---

## 🏷️ QA Label Schema

| Label | Meaning | Set By |
|---|---|---|
| `EDD_YYYYMMDD` | Estimated Delivery Date | Dev (manual) |
| `RQA_YYYYMMDD` | Ready for QA | Jira Automation |
| `EQA_YYYYMMDD` | Expected QA Done (RQA+2) | Postman Flow |
| `SQA_YYYYMMDD` | QA Started | Jira Automation |
| `QAR_YYYYMMDD` | QA Ready for Review | Jira Automation / Xray Reporter |
| `QAC_YYYYMMDD` | QA Closure | Jira Automation |
| `QA_BLOCKED_YYYYMMDD` | QA Blocked / tests failed | Xray Reporter |

---

## 📣 Slack Messages

**Daily digest** (run via Postman Flow at 08:00):
- Total items, user stories, EDDs
- Story points done vs total, velocity %
- Days remaining, items remaining

**Per-item summary** (triggered on status change or test run):
- Issue key + summary
- All QA date labels in one card

---

## 🧪 Newman (CLI) Test Run

```bash
npm install -g newman
newman run postman/QA_Sprint_Collection.postman_collection.json \
  -e postman/QA_Sprint_Env.postman_environment.json \
  --reporters cli,json \
  --reporter-json-export results/test_results.json
```

---

## 📋 Postman Collection Requests

| # | Name | Description |
|---|---|---|
| 01 | Get Active Sprint | Resolves SPRINT_ID, sets TODAY |
| 02 | Xray Authenticate | Gets bearer token |
| 03 | Get Sprint Issues | Aggregates stats + snapshot |
| 04 | Add Label to Issue | Generic label PATCH |
| 05 | Get Issue Labels | Reads current labels |
| 06 | Compute & Set EQA Label | RQA+2 calculation |
| 07 | Post Comment on Issue | ADF comment POST |
| 08 | Post Daily Sprint Status | Formatted Slack Block Kit message |
| 09 | Post Item QA Summary | Per-item Slack card |
| 10 | Import NUnit Results to Xray | Multipart XML upload |
| 11 | Get Test Execution Status | Parse PASSED/FAILED counts |
| 12 | Update Jira Label After Xray | Rotate label based on result |

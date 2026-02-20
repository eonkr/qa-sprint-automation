# Jira Automation Rules — QA Label Lifecycle
## Setup: Project Settings → Automation → Create Rule

---

## Rule A — Set RQA label when item transitions to "Ready for QA"

**Trigger:** Issue transitioned
- From: Any
- To: `Ready for QA`

**Condition:** (none — applies to all issue types)

**Actions (in order):**

1. **Edit labels**
   - Add label: `RQA_{{now.format("YYYYMMdd")}}`

2. **Add comment** (Internal)
   ```
   🟡 *QA Handover*
   • Ready for QA: {{now.format("dd MMM yyyy")}}
   • EQA Target (RQA+2): {{now.plusDays(2).format("dd MMM yyyy")}}
   • Assigned QA: {{issue.assignee.displayName}}
   
   _Label added: RQA_{{now.format("YYYYMMdd")}}_
   _EQA label will be set automatically by Postman Flow._
   ```

3. **Send Slack notification** (optional — configure Slack step with webhook)
   ```
   🟡 [{{issue.key}}] {{issue.summary}} is Ready for QA
   EQA target: {{now.plusDays(2).format("dd MMM yyyy")}}
   ```

---

## Rule B — Set SQA label when item transitions to "In QA"

**Trigger:** Issue transitioned
- From: Any
- To: `In QA`

**Actions:**

1. **Edit labels**
   - Add label: `SQA_{{now.format("YYYYMMdd")}}`

2. **Add comment**
   ```
   🔵 *QA Started*
   • QA Started: {{now.format("dd MMM yyyy HH:mm")}}
   • Tester: {{issue.assignee.displayName}}
   
   _Label added: SQA_{{now.format("YYYYMMdd")}}_
   ```

---

## Rule C — Set QAR label when item transitions to "QA Review"

**Trigger:** Issue transitioned
- From: Any
- To: `QA Review`

**Actions:**

1. **Edit labels**
   - Add label: `QAR_{{now.format("YYYYMMdd")}}`

2. **Add comment**
   ```
   🟣 *Ready for QA Review*
   • Review requested: {{now.format("dd MMM yyyy HH:mm")}}
   • Reviewer: @{{issue.reporter.displayName}}
   
   _Label added: QAR_{{now.format("YYYYMMdd")}}_
   ```

---

## Rule D — Set QAC label when item transitions to "Done" (from QA flow)

**Trigger:** Issue transitioned
- From: `QA Review`
- To: `Done`

**Actions:**

1. **Edit labels**
   - Add label: `QAC_{{now.format("YYYYMMdd")}}`

2. **Add comment**
   ```
   ✅ *QA Closed*
   • Closed: {{now.format("dd MMM yyyy HH:mm")}}
   
   QA Lifecycle Summary:
   {{#if issue.labels contains "RQA_"}}• RQA: ✓{{/if}}
   {{#if issue.labels contains "SQA_"}}• SQA: ✓{{/if}}
   {{#if issue.labels contains "QAR_"}}• QAR: ✓{{/if}}
   • QAC: {{now.format("dd MMM yyyy")}}
   
   _Label added: QAC_{{now.format("YYYYMMdd")}}_
   ```

---

## Rule E — Alert when EQA date is overdue

**Trigger:** Scheduled — Daily at 09:00
**JQL scope:** `project = "YOUR_PROJECT_KEY" AND sprint in openSprints() AND labels ~ "EQA_" AND NOT labels ~ "QAC_"`

**Condition:** Smart value check — compare today vs EQA date extracted from label
> ⚠️ Native JQL cannot parse date values from labels. Use this rule with Scriptrunner
> or handle via the Postman Daily Flow which evaluates dates programmatically.

**Actions:**
1. **Add comment** (on overdue items):
   ```
   ⚠️ *EQA Date Overdue*
   This item's expected QA completion date has passed.
   Please update the QA status or raise a blocker.
   ```
2. **Add label:** `QA_OVERDUE_{{now.format("YYYYMMdd")}}`

---

## Rule F — On Dev "Done" → prompt dev to add EDD label

**Trigger:** Issue transitioned
- From: Any
- To: `Ready for QA` (or your equivalent "Dev Done" status)

**Condition:** Issue does NOT have label matching `EDD_`

**Actions:**
1. **Add comment:**
   ```
   📅 *EDD Label Missing*
   Please add an EDD label before handing over to QA.
   Format: EDD_YYYYMMDD (e.g. EDD_{{now.format("YYYYMMdd")}})
   
   This is required for QA planning and the sprint heatmap.
   ```

---

## Notes on Jira Smart Values for Dates
```
{{now}}                          → current datetime
{{now.format("YYYYMMdd")}}       → e.g. 20260219
{{now.plusDays(2).format(...)}}  → RQA + 2 for EQA
{{now.format("dd MMM yyyy")}}    → e.g. 19 Feb 2026
```

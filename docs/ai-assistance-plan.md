# AI Assistance Module Plan

## Objective

Add an authenticated AI assistant to Finora that helps users understand financial data while preserving the application's company and user access boundaries.

## Initial implementation

- Provider: local Ollama server, using `qwen2.5:3b` by default; the server URL and model can be overridden with server configuration.
- Conversation history: ephemeral in the authenticated browser session; it is not stored in the application database.
- Report access: read-only tools for cash flow, trial balance, income statement, balance sheet, and receivables aging. No write-capable tools are exposed.
- The assistant responds naturally to greetings and help requests, and redirects unsupported questions toward its reporting capabilities.
- Company access is checked against the authenticated tenant before report data is read.
- The assistant appears in the authenticated shell. If Ollama is not configured, the UI explains that an administrator must configure it.
- Before sending a question, users acknowledge in the UI and API request that their question and limited report summaries will be sent to the configured Ollama server.

Install Ollama, pull the model, and optionally configure the local server URL or model:

```sh
ollama pull qwen2.5:3b
dotnet user-secrets set "Ai:Ollama:BaseUrl" "http://localhost:11434" --project src/Finora.Api
dotnet user-secrets set "Ai:Ollama:Model" "qwen2.5:3b" --project src/Finora.Api
```

For hosted environments, configure `Ai__Ollama__BaseUrl` and `Ai__Ollama__Model`. The assistant sends the current question, recent in-memory conversation, and bounded report summaries to the configured Ollama server; keep the server local if company data should not leave the machine.

## Recommended MVP

Deliver a read-only assistant that answers questions about existing reports, explains figures, and links users to the source report and selected reporting period. The first release covers cash flow, trial balance, income statement, balance sheet, and receivables aging. Add bank reconciliation after its report data has a suitable bounded summary interface.

The MVP must not post journals, edit records, initiate payments, or perform other write operations.

## Implementation phases

### 1. Confirm scope and data policy

- Prioritize supported questions and reports.
- Decide which company data may be sent to an AI provider.
- Select a provider only after reviewing data residency, retention, and training-use terms.
- Decide whether conversations are transient or persisted, and define retention and deletion behavior if persisted.

**Deliverable:** approved MVP requirements, provider criteria, and data-retention policy.

### 2. Establish the backend assistant boundary

- Add an assistant API and application service; keep provider-specific code behind an interface so the provider can be changed independently.
- Keep provider credentials in server-side configuration, such as environment variables or secret storage. Never expose them to the Angular client.
- Reuse authentication and tenant-membership enforcement in [`Program.cs`](../src/Finora.Api/Program.cs) and [`TenantMembershipMiddleware.cs`](../src/Finora.Api/Middleware/TenantMembershipMiddleware.cs).
- Expose a small allowlist of typed, read-only report operations. Each operation must independently enforce company access and return bounded, structured data.
- Do not allow arbitrary SQL, unrestricted database access, or model-generated API destinations.
- Add request-size limits, timeouts, rate limits, cancellation, and explicit handling for provider failures.

**Deliverable:** provider-neutral service boundary and secured, read-only report tools.

### 3. Add the user experience

- Add an assistant entry point to the authenticated application shell in [`shell.ts`](../erp-frontend/src/app/layout/shell/shell.ts).
- Use a responsive chat drawer or panel that fits the existing application layout.
- Provide loading, empty, error, and cancellation states, plus follow-up questions.
- Include report links, reporting periods, and source figures with answers so users can verify them.
- Label responses as AI-generated assistance and communicate uncertainty rather than presenting unsupported conclusions as fact.

**Deliverable:** accessible assistant UI connected to the secured API.

### 4. Verify privacy, security, and answer quality

- Test that users cannot access another company’s data through direct requests or prompt manipulation.
- Minimize data sent to the provider; omit personal and transaction details unless explicitly needed.
- Treat retrieved content and user-provided text as untrusted input.
- Test incorrect, incomplete, and conflicting report data; ensure the assistant explains limitations and does not invent figures.
- Record operational metrics such as latency, error rate, token use, and estimated cost. Avoid retaining raw prompts or responses unless the data policy explicitly allows it.

**Deliverable:** authorization, privacy, reliability, and quality test results.

### 5. Pilot and expand cautiously

- Pilot with a small set of read-only report questions.
- Review answer quality, user feedback, provider reliability, and cost before increasing usage.
- Add reports or capabilities incrementally, keeping each operation explicitly allowlisted and permission-checked.
- Consider write-capable workflows only in a later phase, with previews, user confirmation, authorization checks, and audit records.

**Deliverable:** measured pilot decision and prioritized follow-up scope.

## Acceptance criteria

- The assistant is available only to authenticated users and is scoped to the currently authorized company.
- It can answer supported questions using the approved report operations and provide traceable source context.
- It cannot read arbitrary database data or trigger financial writes.
- Provider secrets are not present in frontend code or responses.
- Provider outages, timeouts, rate limits, and invalid responses produce clear errors without disrupting normal application use.
- Automated tests cover tenant isolation, tool restrictions, provider failures, and key chat states.

## Decisions for production rollout

- Ollama server location, access controls, and retention terms.
- Whether a later phase should persist conversations; the first release does not.
- Usage limits and cost budget per user or company.

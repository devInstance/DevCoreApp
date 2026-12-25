# Core sync tasks

_From the [2026-12-24 comparison](CoreSyncReport.md). Workflow and document format: [migration/README.md](migration/README.md)._

DevCoreApp comes first: every fix lands here, then goes to the forks once. The exception is **T1**, a security fix that
ThreadIQ can apply today.

**Size:** S = a few files, M = one feature, L = several projects or a large review.
**Migration** = needs an EF migration for Postgres, generated with `dotnet ef`. SQL Server migrations are paused (decision 6).

## Phase 0: Unblock the process

- [x] **P1. Deliver the 6 waiting documents** (S). Copy them into DevCoreApp's `docs/migration/in/`: two from ThreadIQ's
  `out/`, four from NoCrast's `out/`. The names are in the report.
- [x] **P2. Write the missing documents** (M). From ThreadIQ: personal access tokens and MCP host; feature flags on the
  client; thumbnails and files by entity; import aliases and sample values; organization contact fields and pages. From
  Tentrie: Terraform, `deploy.sh` and the release pipeline.
- [x] **P3. Add NoCrast as a fork** (S) in the root `CLAUDE.md` and `docs/migration/README.md`. Say which parts of Core it
  leaves out, so documents about those skip it.
- [x] **P4. Correct old statuses** (S). Mark documents in DevCoreApp's `out/` as applied where the forks have them.

## Phase 1: Fix DevCoreApp bugs

- [x] **D1. Make background tasks save** (M, migration). Make `CreatedById` optional; it stays empty when nobody is signed in.
  Keep `OrganizationId` required: use the caller's organization, otherwise the root one, and throw if neither exists
  (decision 1). NoCrast's `BackgroundWorker` already does this. Remove the `BackgroundTask` exemption from
  `OrganizationStampInterceptor`, and correct the comments and the `CLAUDE.md` paragraph that call unscoped tasks legitimate.
  _Done when:_ a database-backed test submits an email without an organization and the row is saved under the root
  organization, and a password-reset email arrives.
- [x] **D2. Update vulnerable packages** (S). Use the versions in the report. NoCrast's document names 10.0.13; that is out
  of date, so use 10.0.16. MailKit moves from 4 to 5: compare `MailKitEmailSender` with ThreadIQ's copy.
  _Done when:_ `dotnet list package --vulnerable --include-transitive` is clean for every project, and a test email is sent.
- [x] **D3. Secure file storage and add S3** (M). Apply `2026-11-18-storage-path-and-s3-provider`.
  _Done when:_ an uploaded file is not reachable by its path without signing in, and the storage tests pass.
- [x] **D4. Stop random sign-outs, add "Stay logged in"** (M). Apply NoCrast's document, which already includes ThreadIQ's fixes.
  _Done when:_ two open tabs stay signed in past a token refresh, and restarting the server signs nobody out.
- [x] **D5. Write log timestamps in UTC** (S). Apply NoCrast's document.
  _Done when:_ `ApplicationLogs` gets rows on a machine that is not on UTC.

## Phase 2: Make DevCoreApp deployable

- [x] **D6. Keep data-protection keys in the database** (S, migration). Apply `2026-11-18-data-protection-keys-in-db`. Keep the
  application name configurable; ThreadIQ needs that (T4).
- [x] **D7. Add the Linux deployment kit** (L; after D3, D6, P2). Apply `2026-11-18-container-deployment`, then Terraform,
  `deploy.sh` and the pipeline. Replace the product name with one variable where possible, and use the SES provider.
  _Done when:_ the local trial in the runbook passes for DevCoreApp, including a restore.
- [x] **D8. Add the IIS deployment kit** (M). Merge the ThreadIQ and NoCrast scripts: ThreadIQ's chunked upload and JSON
  handling, NoCrast's wait for the worker process and refusal to deploy without a JWT secret. Add a backup before
  deploy and a health check after it.
- [x] **D9. Remove dead deployment files** (S): the .NET 8 Azure workflow and the two old scripts per provider in `deployment/sql`.
- [x] **D10. Finish [Deployment.md](Deployment.md)** (S; after D7, D8). Point its links at the local files.

## Phase 3: Bring features into DevCoreApp

- [x] **D11. Add product extension points** (L). Provide hooks at the places listed in the report. Doing this early makes every
  later sync smaller.
  _Done when:_ a sample `App/` feature plugs in without editing a shared file.
- [x] **D12. Multi-word search** (M). Apply `2026-11-25-search-tokenize`.
- [x] **D13. Personal access tokens and MCP host** (L, migration; after P2, D11).
- [x] **D14. OAuth for MCP clients** (L, migration; after D13).
- [x] **D15. Feature flags on the client** (M; after P2).
- [x] **D16. Thumbnails, inline content, files by entity** (M; after D3, P2).
- [x] **D17. Import improvements** (S; after P2).
- [x] **D18. Organization contact fields and pages** (M, migration; after P2). Replace
  `OrganizationTreePage` with ThreadIQ's list and detail pages (decision 2).
- [x] **D19. Mailbox and calendar integrations** (L). Apply four documents in order: inbound integrations, send, HTML body,
  resumable sync.
- [x] **D20. BlazorToolkit 10.8** (S), with WebServiceToolkit 10.3.4 and WebServiceToolkit.Common 10.4.1. Upgrade packages and
  code in one commit, or values are URL-encoded twice.
- [x] **D21. One type per file, service-call pattern** (M). Do it between features; it touches many files.
- [x] **D22. Split `CLAUDE.md` into area guides** (S).
- [x] **D23. Database-backed integration tests** (M). Start from Tentrie's `tests/Server/Integration`. D1 shows why
  in-memory tests are not enough.
- [x] **D24. Keep password hashes out of the audit log** (S, migration). **Security.** The PostgreSQL trigger on `AspNetUsers`
  copied `PasswordHash` and `SecurityStamp`. Migration `ExcludeSecretsFromAuditLog` stops that and removes hashes and webhook
  secrets from old `AuditLogs` rows, without touching the secrets themselves (decision 7). SQL Server has no trigger, and its old
  rows are not cleaned.
  _Done when:_ no `AuditLogs` row contains `PasswordHash` or `SecurityStamp`.
- [x] **D25. Organization filter fails closed, registration closed by default** (M). **Security.** An empty organization set turned the
  filter off, so a user without an organization read every organization's files, notifications, jobs and tokens, and anyone could
  register such a user. Work across organizations now asks for it with `RepositoryFactory.CreateSystem()`. Self-registration needs the
  system setting `Account.OpenRegistration`. Send [2026-12-24-organization-filter-fails-closed](migration/out/2026-12-24-organization-filter-fails-closed.md).
  _Done when:_ a user without an organization sees no organization data, and background jobs of two organizations still run.
- [x] **D26. Limit administration to the administrator's own organizations** (L, migration; after D25). **Security.** Admin pages and
  their API checked permissions but not organizations. Now users, organizations, email logs, webhooks, API keys, feature flags, settings
  and audit logs show only the administrator's visible organizations, and anything else is 404. Rows without an organization, system
  settings and role definitions are for system administrators: users assigned to the root organization with its children. Nobody grants
  access they do not have. Migration `AddEmailLogOrganization` adds the column to `EmailLogs`; existing rows stay without an organization.
  Send [2026-12-24-organization-scoped-administration](migration/out/2026-12-24-organization-scoped-administration.md).
  _Done when:_ on PostgreSQL, an administrator of organization A cannot list, open or change anything of organization B or raise
  their own access, and the Owner still can do all of it.
- [x] **D27. Language support** (L). Sign-in, account and profile pages, their errors and the account emails follow the user's
  language; Ukrainian ships as the second one, and a product without the `Languages` setting stays English only. See
  [Localization.md](Localization.md). Send [2026-12-25-language-support](migration/out/2026-12-25-language-support.md).
  _Done when:_ a user who chose Ukrainian sees it in both clients and in emails, and an English-only product is unchanged.

After each task, write the `out/` document for the forks.

## Phase 4: Update the forks

### Tentrie

- [ ] **E1. Amazon SES provider** (S). Can start now. Turns email on in production, but queued email also needs D1.
- [ ] **E2. Fixes from D1, D2, D4, D5, D24** (M, migration).
- [ ] **E3. Take DevCoreApp's `ReverseProxyHosting` and `SerilogConfiguration`** (S).
- [ ] **E4. Features from D11 to D18** as they arrive (M each). Skip what the product does not need, and record that.
- [ ] **E5. Delete the old GitHub workflow; bring `DeploymentPlan.md` checkboxes up to date** (S).

### ThreadIQ

- [ ] **T1. Reject API keys of deactivated users** (S). **Security. Can start now.**
- [ ] **T2. Apply the two catch-up documents of 2026-11-07** (L). They replace direct `DbContext` use and fix the settings and
  duplicate-email problems. The code to copy is already in DevCoreApp.
- [ ] **T3. Fixes from D1, D3, D5, D24** (M, migration). Keep its files where they are; only the default path and path checks change.
- [ ] **T4. Move data-protection keys to the database** (M, migration; after D6). **Import the existing keys first and keep the
  application name `ThreadIQ`.** They encrypt stored AI, mail and social credentials; losing them makes those unreadable.
- [ ] **T5. Prepare for Linux** (S): reverse proxy support, SkiaSharp for Linux, production log format.
- [ ] **T6. Replace fences with the extension points from D11** (L).
- [ ] **T7. Take back the shared versions of its own features** (M; after D12 to D19) and remove their fences.
- [ ] **T8. Move product code out of shared paths** (S): `_crm.scss`, the product scripts and the unmarked Social integration projects.

### NoCrast

- [ ] **N1. Update packages** (S) as in D2.
- [ ] **N2. Replace its four fenced fixes with the shared versions** (S; after D1, D4, D5).
- [ ] **N3. Data-protection keys in the database** (S, migration; after D6).
- [ ] **N4. BlazorToolkit 10.8 and the Components package** (M). Without the Components package the build only
  warns, and components disappear from pages.
- [ ] **N5. Reverse proxy support** (S). Needed before a move to Linux.

## Suggested order

1. **Now, independent of each other:** T1, D1, D2, D3, E1, P1.
2. **Next:** D4, D5, D6, P2, P3, P4, then send Phase 1 to the forks (E2, T3, N1, N2). T2 can run in parallel.
3. **Then:** D7 to D11.
4. **After that:** the remaining features, one at a time, each sent to the forks before the next begins.

## Decisions

Made on 2026-12-24.

1. **Every background task belongs to an organization (D1).** Setup always creates at least one, so a task never goes
   without. When the caller has no organization, as in a password reset, the task goes to the root organization.
2. **Organization pages come from ThreadIQ (D18)**, for now.
3. **Soft delete is a separate project** after this sync. Its document stays in `in/` until then.
4. **NoCrast stays a small subset.** It takes a Core feature only when it needs one.
5. **Entra sign-in waits** until a product needs it. Its document stays in `in/` until then.
6. **SQL Server stays supported but is not actively developed** until there is a live SQL Server client. Keep it
   compiling, but add no migrations and do not run or test against it. Its migrations already lack 24 tables, so it needs
   catch-up work before a client can use it. See
   [Database/ReadMe.md](../src/Server/Database/ReadMe.md#sql-server-status).
7. **Audit rows are cleaned by migration (D24).** Raw SQL is approved for this. It changes only `AuditLogs`, never the live hashes
   and secrets.

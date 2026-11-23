---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ]
scope:
  - Server.EmailProcessor.Ses (new project: ConfigurationExtensions, Core.SesEmailProvider, Core.SesEmailOptions)
  - Server.Api Program (AddEmailProvider replaces the direct AddMailKit call)
  - Server.Services csproj (reference to the Ses project)
  - Server.Api appsettings.json (EmailConfiguration:Provider, Region, ConfigurationSetName)
  - tests Server.Tests.Core.Email.SesEmailProviderTests
  - docs/AmazonSes.md (new), docs/EmailSystem.md, CLAUDE.md
status: pending   # pending | applied
related:
  - "#1326: Create Amazon SES provider"
  - docs/AmazonSes.md — AWS-side setup (identity, DKIM, sandbox, IAM)
---

# Amazon SES email provider, selected by `EmailConfiguration:Provider`

## Why

Both forks deploy to AWS EC2 and send their account mail (confirmation, password reset,
invitations) through MailKit over SMTP, which needs a mailbox password stored and injected at
deploy time. Tentrie already provisions an SES domain identity and grants its instance role
`ses:SendEmail`, but has no provider to use them, so **production mail in Tentrie currently fails**
(`SMTP_*` is empty in `.env`). SES through its HTTPS API uses the server's IAM role and needs no
secret at all. The provider is generic shared surface (`Email/*` projects + host shell), so it lives
in the template.

## Current state

| Repo | Provider | Where the settings come from | Consequence |
|---|---|---|---|
| DevCoreApp (before) | `AddMailKit` hard-wired in `Program.cs` | `appsettings.json` | SMTP only |
| Tentrie | `AddMailKit` hard-wired (`Program.cs:218`) | `deploy/docker-compose.yml` → `EmailConfiguration__*` from `SMTP_*` in `/opt/tentrie/.env`, all empty "until SES is wired in" | Every email fails and is logged `Failed`. `deploy/terraform/ses.tf` creates `aws_sesv2_email_identity.domain` (Easy DKIM); `iam.tf` grants `ses:SendEmail`/`ses:SendRawEmail` on it to the instance role; IMDS hop limit is already 2 |
| ThreadIQ | `AddMailKit` hard-wired (`Program.cs:333`) to `smtp.gmail.com:465` | `ec2/deploy-to-iis.ps1` writes `EmailConfiguration.Username/Password` from the Azure Pipelines variables `SmtpUser` / `SmtpPassword` (IIS on Windows EC2) | Works, with a Gmail account password living in the pipeline |

## Proposed change

Replace `DevInstance.DevCoreApp` with `DevInstance.{Product}` in every namespace / assembly name.

1. **New project** `src/Server/Email/Ses/EmailProcessor.Ses.csproj` — copy the three files verbatim
   from DevCoreApp (`ConfigurationExtensions.cs`, `Core/SesEmailOptions.cs`,
   `Core/SesEmailProvider.cs`) and the csproj (`AWSSDK.SimpleEmailV2` 4.1.x,
   `<Nullable>enable</Nullable>`, reference to `..\Processor\EmailProcessor.csproj`). Add it to the
   `.slnx` under `/Server/Email/`.
   - `SesEmailProvider` sends via SES v2 `SendEmail` (simple content, UTF-8), `From` formatted as
     `"Name" <addr>` (RFC 2047 for non-ASCII), applies `ConfigurationSetName` when set, returns
     `MessageId` as `ProviderId`, and maps `AmazonSimpleEmailServiceV2Exception` to
     `Success = false, ErrorMessage = "SES <ErrorCode>: <message>"`.
   - `AddSesEmail` reads `EmailConfiguration:Region|ConfigurationSetName|ServiceUrl`, registers a
     singleton `IAmazonSimpleEmailServiceV2` and `IEmailProvider`. **No credentials from config** —
     the AWS default chain.
2. **`Server.Services` csproj** — add
   `<ProjectReference Include="..\Email\Ses\EmailProcessor.Ses.csproj" />` next to the MailKit one.
3. **`Program.cs`** (host shell) — `using …Server.EmailProcessor.Ses;`, replace
   `builder.Services.AddMailKit(builder.Configuration);` with
   `AddEmailProvider(builder.Services, builder.Configuration);` and add the method:

   ```csharp
   private static void AddEmailProvider(IServiceCollection services, IConfiguration configuration)
   {
       var provider = configuration["EmailConfiguration:Provider"];

       if (string.IsNullOrWhiteSpace(provider) || string.Equals(provider, "MailKit", StringComparison.OrdinalIgnoreCase))
       {
           services.AddMailKit(configuration);
       }
       else if (string.Equals(provider, "Ses", StringComparison.OrdinalIgnoreCase))
       {
           services.AddSesEmail(configuration);
       }
       else
       {
           throw new InvalidOperationException($"Unknown EmailConfiguration:Provider '{provider}'. Use 'MailKit' or 'Ses'.");
       }
   }
   ```

   Empty `Provider` = MailKit, so applying the code alone changes nothing at runtime.
4. **`appsettings.json`** — in `EmailConfiguration` add `"Provider": "MailKit"` first and
   `"Region": ""`, `"ConfigurationSetName": ""` after `FromName`.
5. **Tests** — copy `tests/Server/Api/Core/Email/SesEmailProviderTests.cs` (5 tests; real SDK
   against a Kestrel stub of `POST /v2/email/outbound-emails`, no AWS needed). The test project
   already references `Microsoft.AspNetCore.App` and Server.Services.
6. **Docs** — copy `docs/AmazonSes.md`; port the `EmailSystem.md` changes (Active Provider /
   Configuration tables, SES section, the removed stale caveats: `UserName` vs `Username` is the
   same key because configuration is case-insensitive, and invitations already use `FromEmail`);
   in `CLAUDE.md` update the `EmailConfiguration` row of the configuration table, the `Email/`
   line of the tree, and the Feature Documentation list.

## Per-fork rollout

### Tentrie — switch production to SES

The AWS side is mostly in place; what is left is wiring and the two slow manual steps.

1. **Verify the identity is live**:
   `aws sesv2 get-email-identity --profile tentrie --region us-east-1 --email-identity <DOMAIN>` →
   `VerificationStatus: SUCCESS`, `DkimAttributes.Status: SUCCESS`. If not, publish the DKIM CNAMEs
   from `terraform output dns_records`.
2. **Request production access** for the account in `us-east-1` (AmazonSes.md step 4) — about a day.
   Until then mail reaches only verified addresses.
3. **`deploy/docker-compose.yml`** — replace the SMTP comment/vars in the `app` service:

   ```yaml
         # Email: Amazon SES API with the instance role (no secret). EMAIL_PROVIDER=MailKit + SMTP_*
         # switches to SMTP (the local stack does that).
         EmailConfiguration__Provider: ${EMAIL_PROVIDER:-Ses}
         EmailConfiguration__Region: ${AWS_REGION:-us-east-1}
         EmailConfiguration__ConfigurationSetName: ${SES_CONFIGURATION_SET:-}
         EmailConfiguration__SmtpServer: ${SMTP_SERVER:-}
         EmailConfiguration__Port: ${SMTP_PORT:-587}
         EmailConfiguration__Username: ${SMTP_USERNAME:-}
         EmailConfiguration__Password: ${SMTP_PASSWORD:-}
         EmailConfiguration__FromEmail: ${SMTP_FROM_EMAIL:-noreply@${DOMAIN}}
         EmailConfiguration__FromName: ${SMTP_FROM_NAME:-Tentrie}
   ```

   `noreply@${DOMAIN}` is on the verified identity (`var.domain` is the identity), so the default
   sender already passes SES.
4. **`deploy/.env.example`** — rewrite the Email block: `EMAIL_PROVIDER=Ses`,
   `SES_CONFIGURATION_SET=` (optional), keep `SMTP_FROM_EMAIL` / `SMTP_FROM_NAME` (consider renaming
   to `EMAIL_FROM_*`), and mark `SMTP_SERVER…PASSWORD` as "only with EMAIL_PROVIDER=MailKit".
   **`deploy/.env.local.example`** — add `EMAIL_PROVIDER=MailKit` (the local stack has no AWS
   credentials).
5. **Terraform comments** — drop "not wired into the app yet" from `ses.tf` and `iam.tf`'s
   `SesSend` statement. If you add a configuration set, add its ARN to that statement's `resources`.
6. **`deploy/RUNBOOK.md`** — the `# … SMTP stays empty for now` note in section 2 → "email goes through SES; needs
   production access"; the secrets table row `HEALTH_READY_SECRET, SMTP` keeps working for the
   MailKit fallback.
7. Deploy (`docker compose up -d app`), trigger a password reset, check `/admin/email-log` for
   **Sent** with an SES message id.

### ThreadIQ — apply the code; switching is optional

Applying the code changes nothing (Provider defaults to MailKit, Gmail keeps working). To move to SES:

1. Verify ThreadIQ's sending domain in SES (AmazonSes.md steps 2–4) in the EC2 instance's region,
   and request production access.
2. Give the Windows EC2 instance an **instance profile** with the `ses:SendEmail` policy (check
   whether it already has a role; add the statement to it). IIS app pools reach the instance
   metadata service directly — no hop-limit change on a non-container host.
3. In `ec2/deploy-to-iis.ps1`, set `EmailConfiguration.Provider = "Ses"`,
   `EmailConfiguration.Region = "<region>"` and `EmailConfiguration.FromEmail` to an address on the
   verified domain (Windows PowerShell 5.1 `ConvertFrom-Json` objects need `Add-Member` for keys
   missing from the deployed `appsettings.json`; after step 4 above they exist). Then retire the
   `SmtpUser` / `SmtpPassword` pipeline variables.
4. ThreadIQ's own mailbox integration (`Server/Integrations/Email`, `IMailProvider`) is a separate
   path and is not affected.

## Affected shared surface

- New: `Server.EmailProcessor.Ses.ConfigurationExtensions`, `…Ses.Core.SesEmailProvider`,
  `…Ses.Core.SesEmailOptions`, `Server.Tests.Core.Email.SesEmailProviderTests`, `docs/AmazonSes.md`.
- Changed: `Server.Api.Program` (host shell — check for `project-specific` fences near the provider
  registration; Tentrie's `Program.cs` also has its own `AddFileStorage` helper below, keep it),
  `Server.Services` csproj, `Server.Api` `appsettings.json` `EmailConfiguration`,
  `docs/EmailSystem.md`, `CLAUDE.md`.
- No database change, no migration.

## Verification

- `dotnet build <Product>.slnx` — clean.
- `dotnet test tests/Server/Api/Api.Tests.csproj --filter "FullyQualifiedName~SesEmailProviderTests"` — 5 pass.
- Start the app with no `Provider` set → MailKit as before. With `Provider=Ses` and no AWS
  credentials, a send fails with a credentials error in the `EmailLog` (startup still succeeds).
- On the AWS host: password reset → `EmailLog` **Sent**, `ProviderMessageId` is an SES id, the
  received message shows `dkim=pass`.

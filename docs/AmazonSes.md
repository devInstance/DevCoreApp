# Amazon SES Email Provider

DevCoreApp can send its outbound mail (account confirmation, password reset, invitations, anything
queued through `IBackgroundWorker`) through **Amazon Simple Email Service** instead of an SMTP
mailbox. This guide covers what the provider does, how to set up SES in AWS, and how to switch an
environment over. The rest of the email pipeline — templates, `EmailLog`, resend, the stuck-email
health check — is unchanged; see [EmailSystem.md](EmailSystem.md).

## What the provider is

| | |
|---|---|
| Project | `src/Server/Email/Ses/EmailProcessor.Ses.csproj` → `DevInstance.DevCoreApp.Server.EmailProcessor.Ses` |
| Provider | `Core/SesEmailProvider.cs` — `IEmailProvider` over the **SES v2 HTTPS API** (`SendEmail`, simple content) |
| Registration | `ConfigurationExtensions.AddSesEmail(configuration)`, picked by `EmailConfiguration:Provider = Ses` in `Program.AddEmailProvider` |
| Package | `AWSSDK.SimpleEmailV2` |
| Credentials | **None in configuration.** The AWS SDK default chain: EC2 instance profile / ECS task role → `AWS_ACCESS_KEY_ID`+`AWS_SECRET_ACCESS_KEY` env vars → `AWS_PROFILE` / `~/.aws` profile |

Why the API and not SES's SMTP interface: no long-lived SMTP password to store, rotate, and inject
at deploy time — on AWS the server's IAM role is the only credential. SES returns its `MessageId`,
which lands in `EmailLog.ProviderMessageId` and matches what SES puts in bounce/complaint
notifications. (SES SMTP still works with the existing MailKit provider if you prefer it — see
[Alternative: SES over SMTP](#alternative-ses-over-smtp-no-code-change).)

**Failure behaviour.** A rejection by SES (`MessageRejected`, unverified sender, sandbox recipient,
paused sending, `AccessDenied`, …) comes back as `EmailSendResult { Success = false }` with
`ErrorMessage = "SES <ErrorCode>: <message>"`, so the `EmailLog` row shows the exact SES reason.
Network errors throw (the handler marks the log `Failed` either way). Throttling is retried by the
SDK. Email jobs still make one attempt (`MaxRetries = 1`); resend from `/admin/email-log`.

## Configuration

All keys live in the existing `EmailConfiguration` section:

| Key | Required | Meaning |
|---|---|---|
| `Provider` | yes, `Ses` | `MailKit` (default when empty) or `Ses` |
| `FromEmail` | yes | Sender address. Must be a verified SES identity **or** an address on a verified domain |
| `FromName` | no | Sender display name. Non-ASCII names are RFC 2047-encoded for you |
| `Region` | recommended | SES region, e.g. `us-east-1`. Identities, quotas and sandbox status are **per region**. Empty = the SDK's lookup (`AWS_REGION`, profile) |
| `ConfigurationSetName` | no | SES configuration set to apply to every message (event publishing, reputation metrics) |
| `ServiceUrl` | no | Endpoint override for an emulator such as LocalStack (`http://localhost:4566`) |

`SmtpServer` / `Port` / `UserName` / `Password` are ignored when `Provider` is `Ses`.

As environment variables (Docker, App Service, systemd):

```bash
EmailConfiguration__Provider=Ses
EmailConfiguration__Region=us-east-1
EmailConfiguration__FromEmail=noreply@app.example.com
EmailConfiguration__FromName=MyProduct
# EmailConfiguration__ConfigurationSetName=myproduct-prod
```

## Setting up SES — step by step

Replace `app.example.com` with the domain you send from and `us-east-1` with your region. Every
step can be done in the SES console; the CLI equivalents are given for scripting.

### 1. Pick the region

Use the region your app runs in (or the closest one that has SES). Everything below — identity,
production access, IAM resource ARNs, `EmailConfiguration:Region` — must use **the same region**.

### 2. Verify the sending domain (Easy DKIM)

Console: **SES → Configuration → Identities → Create identity → Domain**, enter the domain, leave
*Easy DKIM* on with **RSA 2048-bit**, create.

```bash
aws sesv2 create-email-identity --region us-east-1 \
  --email-identity app.example.com \
  --dkim-signing-attributes NextSigningKeyLength=RSA_2048_BIT
aws sesv2 get-email-identity --region us-east-1 --email-identity app.example.com \
  --query 'DkimAttributes.Tokens'
```

Publish the **three CNAME records** at your DNS provider:

| Type | Name | Value |
|---|---|---|
| CNAME | `<token>._domainkey.app.example.com` | `<token>.dkim.amazonses.com` |

(Route 53 in the same account: the console offers to publish them for you.) Verification usually
completes within minutes, at most 72 hours; the identity status turns **Verified**.

Verifying the domain lets you send from **any** address at it (`noreply@`, `support@`, …).

### 3. Recommended DNS for deliverability

DKIM alone already gives DMARC alignment. Two more records are worth adding:

- **DMARC** — tells receivers what to do with mail that fails alignment, and sends you reports.
  Start with monitoring only:

  | Type | Name | Value |
  |---|---|---|
  | TXT | `_dmarc.app.example.com` (or on the organizational domain) | `v=DMARC1; p=none; rua=mailto:dmarc@example.com` |

  Tighten to `p=quarantine` once the reports show only legitimate senders.

- **Custom MAIL FROM domain** (optional) — makes the envelope sender your subdomain instead of
  `amazonses.com`, so SPF aligns too. Console: identity → *Custom MAIL FROM domain* → e.g.
  `mail.app.example.com`, then add:

  | Type | Name | Value |
  |---|---|---|
  | MX | `mail.app.example.com` | `10 feedback-smtp.us-east-1.amazonses.com` |
  | TXT | `mail.app.example.com` | `v=spf1 include:amazonses.com ~all` |

### 4. Leave the sandbox (request production access)

New SES accounts start in the **sandbox** in each region: you can send **only to verified
addresses** (plus the mailbox simulator), at most 200 messages/day and 1 message/second. Real users
cannot receive mail until you leave it.

Console: **SES → Account dashboard → Request production access**. Choose mail type
**Transactional**, give the website URL, and describe the use case concretely (e.g. *"Account
confirmation, password reset and invitation emails for users of our business application. Users
are created by their organization's administrator. Bounces and complaints are handled by the SES
account-level suppression list."*).

```bash
aws sesv2 put-account-details --region us-east-1 \
  --production-access-enabled --mail-type TRANSACTIONAL \
  --website-url https://app.example.com --contact-language EN \
  --use-case-description "Account confirmation, password reset and invitation emails ..."
```

Review usually takes about a day. **Do this early** — it is the slowest step. Check status with
`aws sesv2 get-account --region us-east-1` (`ProductionAccessEnabled`, `SendQuota`).

While still in the sandbox you can test by verifying your own address
(**Identities → Create identity → Email address**, click the link in the mail) or by sending to the
[mailbox simulator](https://docs.aws.amazon.com/ses/latest/dg/send-an-email-from-console.html#send-email-simulator):
`success@simulator.amazonses.com`, `bounce@simulator.amazonses.com`,
`complaint@simulator.amazonses.com`.

### 5. Grant the app permission to send

The app needs exactly one action: `ses:SendEmail` (the SES v2 `SendEmail` API). Scope it to the
domain identity:

```json
{
  "Version": "2012-10-17",
  "Statement": [{
    "Sid": "SesSend",
    "Effect": "Allow",
    "Action": ["ses:SendEmail", "ses:SendRawEmail"],
    "Resource": [
      "arn:aws:ses:us-east-1:<account-id>:identity/app.example.com"
    ]
  }]
}
```

If you set `ConfigurationSetName`, add its ARN to `Resource` too
(`arn:aws:ses:us-east-1:<account-id>:configuration-set/<name>`) — SES authorizes the send against
both. Without it the call fails with `AccessDenied` and the `EmailLog` shows that error.

Attach the policy to **whatever identity the app runs as**:

| Where the app runs | Identity | Config needed |
|---|---|---|
| EC2 (Linux or Windows/IIS) | Instance profile role | none. **In Docker on EC2** set the instance metadata hop limit to 2 (`http_put_response_hop_limit = 2`), otherwise containers find no credentials |
| ECS / Fargate | Task role | none |
| Elastic Beanstalk | The `aws-elasticbeanstalk-ec2-role` (or your own) instance profile | none |
| Outside AWS (Azure, on-prem) | Dedicated IAM user with only this policy | `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` (and `AWS_REGION`) as secret env vars; rotate the key |
| Developer machine | Your own profile | `aws login` / `aws configure --profile x`, then `AWS_PROFILE=x` |

### 6. (Optional) Bounces, complaints and event history

- Confirm the **account-level suppression list** covers *Bounces* and *Complaints*
  (**SES → Configuration → Suppression list**). SES then stops sending to addresses that hard-bounced
  or complained, which protects your sending reputation.
- For visibility, create a **configuration set** with an event destination (SNS topic or CloudWatch)
  for `BOUNCE`, `COMPLAINT`, `DELIVERY`, `REJECT`, and set `EmailConfiguration:ConfigurationSetName`.
  DevCoreApp does not consume these events yet — `EmailLog.ProviderMessageId` holds the SES
  `MessageId` to correlate them by hand or in a future webhook handler.
- Watch **SES → Reputation metrics**: AWS reviews accounts whose bounce rate passes ~5% or
  complaint rate ~0.1%.

### 7. Switch the app over and verify

1. Set the environment (see [Configuration](#configuration)) and restart the app.
2. Trigger a password reset for a user whose address you can read (in the sandbox: a verified one).
3. `/admin/email-log` → the entry is **Sent** and *Provider message id* holds an SES id like
   `0100019a…-000000`.
4. In the received message's headers: `DKIM-Signature: … d=app.example.com` and
   `dkim=pass`, `dmarc=pass` in `Authentication-Results`.

If the entry is **Failed**, its error message is the SES error:

| Error | Cause / fix |
|---|---|
| `SES MessageRejected: Email address is not verified … ` | Still in the sandbox and the recipient is not verified — or `FromEmail` is not on the verified domain |
| `SES AccessDeniedException` / `AccessDenied` | IAM policy missing, wrong region in the ARN, or the configuration set ARN not included |
| `SES MailFromDomainNotVerifiedException` | Custom MAIL FROM records missing; fix DNS or set the identity to fall back to `amazonses.com` |
| `SES AccountSuspendedException` / `SendingPausedException` | SES paused the account (reputation) — check the Account dashboard |
| `SES NotFoundException` | `ConfigurationSetName` does not exist in this region |
| `Unable to get IAM security credentials from EC2 Instance Metadata Service` (thrown, not `SES …`) | No credentials reached the SDK: no instance profile attached, or Docker with hop limit 1 |

## Terraform reference

The same setup as Terraform (`hashicorp/aws` ≥ 5). Tentrie's `deploy/terraform/ses.tf` and
`iam.tf` already contain the identity and the IAM statement.

```hcl
resource "aws_sesv2_email_identity" "domain" {
  email_identity = var.domain
  dkim_signing_attributes { next_signing_key_length = "RSA_2048_BIT" }
}

output "ses_dkim_records" {
  value = [for t in aws_sesv2_email_identity.domain.dkim_signing_attributes[0].tokens : {
    type = "CNAME", name = "${t}._domainkey.${var.domain}", value = "${t}.dkim.amazonses.com"
  }]
}

data "aws_iam_policy_document" "ses_send" {
  statement {
    sid       = "SesSend"
    actions   = ["ses:SendEmail", "ses:SendRawEmail"]
    resources = [aws_sesv2_email_identity.domain.arn]
  }
}
```

Production access (step 4) has no Terraform resource — request it once per account and region.

## Local development

Keep `Provider = MailKit` (or the `ServiceMocks` configuration) day to day. To exercise the SES path
locally:

- **Against real SES (sandbox)** — `aws login`, `set AWS_PROFILE=…`, set `Provider=Ses`,
  `Region`, and a `FromEmail` on a verified identity; send to a verified address or the simulator.
- **Against LocalStack** — `EmailConfiguration:ServiceUrl=http://localhost:4566`, any dummy
  credentials (`AWS_ACCESS_KEY_ID=test`, `AWS_SECRET_ACCESS_KEY=test`); verify the sender in
  LocalStack first (`awslocal ses verify-email-identity --email-address noreply@app.example.com`).

The provider's tests (`tests/Server/Api/Core/Email/SesEmailProviderTests.cs`) run the real SDK
against a local HTTP stub of the SES endpoint, so they need no AWS account.

## Alternative: SES over SMTP (no code change)

Any fork can use SES today with the MailKit provider: **SES → SMTP settings → Create SMTP
credentials** (creates an IAM user and derives an SMTP password from its key), then

```bash
EmailConfiguration__Provider=MailKit
EmailConfiguration__SmtpServer=email-smtp.us-east-1.amazonaws.com
EmailConfiguration__Port=587
EmailConfiguration__UserName=<SMTP username>
EmailConfiguration__Password=<SMTP password>
```

Steps 2–4 and 6 still apply. Prefer the API provider on AWS hosts: it needs no stored secret.

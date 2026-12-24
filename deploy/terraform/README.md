# DevCoreApp — AWS infrastructure (Terraform)

Creates everything the production stack runs on, in **us-east-1**:

| What | Notes |
| --- | --- |
| EC2 `t4g.medium` (Graviton), Ubuntu 24.04 arm64 | 40 GB encrypted gp3; IMDSv2 only, hop limit 2; termination protection; first boot installs Docker, the ECR helper, AWS CLI, unattended upgrades (`user-data.sh.tftpl`) |
| Elastic IP | the address the DNS A record points at |
| Security group | 80/tcp, 443/tcp, 443/udp in; everything out. **No port 22**: shell access is Session Manager only |
| IAM instance role | SSM; pull from the two ECR repos; files bucket read/write/delete; backups bucket read/write, **no delete**; SES send from the domain |
| S3 `devcoreapp-prod-files-<account>` | uploads; versioned, old versions kept 30 days |
| S3 `devcoreapp-prod-backups-<account>` | `walg/` (30 days), `dumps/` (35 days), `deploy/` (deploy bundles, kept); versioned |
| ECR `devcoreapp/app`, `devcoreapp/postgres-walg` | immutable tags, scan on push, last 20 images kept |
| Daily root-volume snapshots (DLM) | 05:00 UTC, last 7 kept — a whole-disk safety net, not the database backup |
| SES domain identity | Easy DKIM. The app sends through the SES API with the instance role |
| Monthly budget | email at 80 % actual and 100 % forecast. **Covers the whole account** |

The default VPC is used as is. DNS is not in Route 53: Terraform prints the records to add.

## 1. Tools (once, on your Windows machine)

In PowerShell:

```powershell
winget install --id Amazon.AWSCLI
winget install --id Amazon.SessionManagerPlugin
winget install --id Hashicorp.Terraform
```

Open a new terminal, then check: `aws --version` (2.x), `terraform version` (1.10 or later),
`session-manager-plugin` (prints a "successfully installed" message).

## 2. AWS credentials (once)

You need an IAM identity that can create all of the above (an administrator, for now). Pick one:

- **IAM Identity Center (recommended, no long-lived keys):** if your account uses it,
  `aws configure sso --profile devcoreapp` (start URL and region from the Identity Center console),
  then `aws sso login --profile devcoreapp` whenever the session expires.
- **Access key of an IAM user:** IAM → Users → your user → Security credentials → Create access
  key ("Command Line Interface"). Then `aws configure --profile devcoreapp` and paste it in, with
  region `us-east-1` and output `json`. Never use the root user's keys.

Check: `aws sts get-caller-identity --profile devcoreapp` prints your account id.

Every command below uses that profile. In PowerShell set it once per terminal:

```powershell
$env:AWS_PROFILE = "devcoreapp"
```

## 3. State bucket (once)

Terraform keeps its state in S3 (locking with a lock file in the same bucket, no DynamoDB).
Create the bucket by hand, because Terraform cannot store its state in a bucket it creates itself:

```powershell
$acct = aws sts get-caller-identity --query Account --output text
$b = "devcoreapp-tfstate-$acct"
aws s3api create-bucket --bucket $b --region us-east-1
aws s3api put-bucket-versioning --bucket $b --versioning-configuration Status=Enabled
aws s3api put-public-access-block --bucket $b --public-access-block-configuration "BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true"
```

(`create-bucket` takes no location constraint in us-east-1. New buckets are encrypted with SSE-S3
by default.)

## 4. Configure and apply

```powershell
cd deploy\terraform
Copy-Item backend.hcl.example backend.hcl          # put your account id in the bucket name
Copy-Item terraform.tfvars.example terraform.tfvars # domain, alert_email
terraform init -backend-config=backend.hcl
terraform plan -out tfplan
terraform apply tfplan
```

`backend.hcl` and `terraform.tfvars` are git-ignored. Read the plan before applying: the first
one creates about 40 resources and changes nothing that exists. Approximate cost: EC2 ~$25/month,
40 GB gp3 ~$3, Elastic IP ~$3.60, snapshots and S3 a few dollars, ECR cents.

The budget email asks you to confirm the subscription — click the link, or alerts never arrive.

## 5. DNS records (at your DNS provider)

```powershell
terraform output dns_records
```

Add:

- **A** `<domain>` → the Elastic IP. Caddy requests the Let's Encrypt certificate once this
  resolves and the app is running.
- **3 CNAMEs** `<token>._domainkey.<domain>` → `<token>.dkim.amazonses.com` (SES DKIM). Some
  providers want only the part before your zone name (`<token>._domainkey` or
  `<token>._domainkey.app` for a subdomain) — check how the provider shows existing records.

SES shows the identity as verified (SES console → Identities) once the CNAMEs resolve, usually
within an hour.

## 6. Leave the SES sandbox (manual, start early)

New SES accounts can only send to verified addresses. In the SES console → Account dashboard →
**Request production access**: mail type Transactional, website URL, and a sentence on use
(account invitations, password resets for users of the app). AWS answers in about a day. Until
then the app can only mail verified addresses. More: [`docs/AmazonSes.md`](../../docs/AmazonSes.md).

## 7. The server

```powershell
terraform output ssm_command      # aws ssm start-session --target i-… --region us-east-1
terraform output -raw env_values  # infrastructure values for the server's .env
```

The instance needs a few minutes after `apply` to finish first boot and register with Session
Manager. Then continue with [`../RUNBOOK.md`](../RUNBOOK.md): section 1 (build and push the
images), section 2 (bundle, `.env`, `docker compose up -d`, owner account, backup jobs).

## Changing things later

- Edit the `.tf` files, `terraform plan`, read it, `terraform apply`.
- **The server is not replaced by accident:** `ami`, `user_data` and `subnet_id` changes are
  ignored and termination protection is on. To rebuild it deliberately (new AMI, changed
  first-boot script): take a dump, then
  `terraform apply -replace=aws_instance.server` after turning `disable_api_termination` off, and
  follow RUNBOOK.md "Whole server lost". The Elastic IP and the buckets stay.
- `terraform destroy` stops at the instance (termination protection) and at non-empty buckets.
  That is on purpose.

## Decisions

- **Object Lock is off** on the backups bucket. Object-Lock buckets require a Content-MD5 or
  checksum header on every upload, and it is untested whether WAL-G sends one. Versioning plus a
  role without delete rights already stops the server from destroying its own backups. To add
  it later (it can be enabled on an existing versioned bucket): enable Object Lock with a default
  retention (compliance, 14 days), run `backup/base-backup.sh` and `backup/dump.sh`, and turn it
  off again if uploads fail with "Content-MD5 OR x-amz-checksum- HTTP header is required".
- **CPU credits: unlimited** (the t4g default). Bursts above the 20 % baseline per vCPU are
  billed (about $0.04 per vCPU-hour) instead of throttled. A two-vCPU instance at full load all
  month would add ~$47; normal use adds nothing. Switch `cpu_credits` to `"standard"` in
  `ec2.tf` to cap the cost at the price of throttling.
- **Session Manager only.** No key pair exists; nobody can SSH in even with port 22 opened.
- **One AZ, default VPC.** One instance; the subnet is the first default subnet in an AZ that
  offers the instance type.
- **No CORS on the files bucket.** Downloads stream through the app
  (`/api/files/{id}/download`); a pre-signed URL used as a link or image needs no CORS either.
- **Budget covers the whole account.** Restricting it to DevCoreApp needs the `Project` tag
  activated as a cost allocation tag (Billing → Cost allocation tags) and a `cost_filter` in
  `budget.tf`.

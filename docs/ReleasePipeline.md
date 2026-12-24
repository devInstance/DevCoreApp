# Release pipeline

`azure-pipelines-release.yml` builds and deploys a release to the production server (EC2,
Docker Compose; see [`deploy/RUNBOOK.md`](../deploy/RUNBOOK.md)) whenever a `v*` tag is pushed:

```bash
git tag v0.1.1 && git push origin v0.1.1
```

| Stage | Agent | What it does |
| --- | --- | --- |
| Build | Microsoft-hosted `ubuntu-latest` | Checks the ref is a `v*` tag; `docker buildx build --platform linux/arm64` → `ECR/devcoreapp/app:<tag>` (skipped if that tag is already in ECR); uploads `git archive HEAD:deploy` as `s3://<backups bucket>/deploy/devcoreapp-deploy-<tag>.tgz` |
| Deploy | Microsoft-hosted `ubuntu-latest`, environment `devcoreapp-production` | SSM Run Command on the instance: download and unpack the bundle into `/opt/devcoreapp` (`.env` is untouched), then `deploy.sh <tag>`; then a smoke test of `https://<domain>/health` and `/health/ready` |

[`deploy/deploy.sh`](../deploy/deploy.sh) on the server: pull the image → `backup/dump.sh pre-deploy`
→ `TAG=<tag>` in `.env` → `docker compose up -d` → wait for the app container to report healthy. The
app runs pending migrations on start. A failure leaves the new version in place and prints the
rollback command; nothing is rolled back automatically.

**The tag is the version everywhere**: the image tag in ECR (immutable — a tag is built once), the
`TAG` in the server's `.env`, the build name in Azure DevOps.

## Rollback

Run the pipeline on the previous tag: *Pipelines → devcoreapp-release → Run pipeline → Branch/tag →
Tags → v0.1.0*. Its image is already in ECR, so the build is skipped and that version (with its
own deploy bundle) is deployed. Or on the server: `sudo /opt/devcoreapp/deploy.sh v0.1.0`.

If the bad release ran a migration the old code cannot read, restore the database first
(RUNBOOK.md section 5; the pre-deploy dump is in `dumps/` as `<time>-pre-deploy.dump`).

## One-time setup

### 1. AWS: the CI user

`deploy/terraform/ci.tf` adds an IAM user `devcoreapp-prod-ci` that can push the app image, put
objects under the backups bucket's `deploy/` prefix, and run `AWS-RunShellScript` on the server
only. Apply it, then create its access key by hand (so the secret is never in the Terraform state):

```powershell
cd deploy\terraform
$env:AWS_PROFILE = "devcoreapp"
terraform plan -out tfplan      # adds the user and its inline policy; changes nothing else
terraform apply tfplan
aws iam create-access-key --user-name (terraform output -raw ci_user)
terraform output -raw pipeline_variables
```

### 2. Azure DevOps: variable group

*Pipelines → Library → + Variable group*, named **`devcoreapp-release`**:

| Variable | Value | Secret |
| --- | --- | --- |
| `AWS_ACCESS_KEY_ID` | from `create-access-key` | yes |
| `AWS_SECRET_ACCESS_KEY` | from `create-access-key` | yes |
| `AWS_REGION` | `pipeline_variables` output | |
| `ECR_REGISTRY` | `pipeline_variables` output | |
| `INSTANCE_ID` | `pipeline_variables` output | |
| `BACKUPS_BUCKET` | `pipeline_variables` output | |
| `APP_DOMAIN` | `pipeline_variables` output (e.g. `app.example.com`) | |
| `HEALTH_READY_SECRET` | `HEALTH_READY_SECRET` from the server's `.env` | yes |

### 3. Azure DevOps: environment and pipeline

1. *Pipelines → Environments → New environment*: **`devcoreapp-production`**, resource *None*. To
   require an approval before each deploy, add it under *Approvals and checks*; the YAML does not
   change.
2. *Pipelines → New pipeline → Azure Repos Git → DevCoreApp → Existing YAML file* →
   `/azure-pipelines-release.yml`. Save (do not run: it only works on a tag). Rename it
   `devcoreapp-release`.
3. The first run asks to permit the pipeline to use the variable group and the environment
   (*Permit*), or grant that up front in each one's *Pipeline permissions*.

Both stages run on Microsoft-hosted agents, so the organization needs Microsoft-hosted
parallelism (*Organization settings → Parallel jobs*). The build needs linux/amd64 with Docker,
which the self-hosted `Default` agent (a Windows service) does not provide.

## Cutting a release

```bash
git switch master && git pull
git tag v0.1.1            # annotated is fine too: git tag -a v0.1.1 -m "..."
git push origin v0.1.1
```

Watch the run; the *Deploy over SSM* step prints the server's output (dump, pull, health wait).
A rebuilt tag is not possible: to change a release, tag a new version.

## Troubleshooting

| Symptom | Look at |
| --- | --- |
| Build: "Run this pipeline on a v* tag" | It was run on a branch; pick a tag in *Run pipeline* |
| Build: `AccessDenied` from ECR/S3 | Variable group keys; `ci.tf` applied |
| Deploy: SSM `InvalidInstanceId` | Instance not registered with SSM (RUNBOOK.md troubleshooting); `INSTANCE_ID` |
| Deploy: status `Failed`, app unhealthy | The printed `docker compose logs app`; usually a failed migration or a missing `.env` value |
| Deploy: status `TimedOut` | The command ran past 25 min (very slow pull?) — check on the server with `docker compose ps` |
| Smoke test fails, deploy succeeded | Caddy/DNS/certificate (`docker compose logs caddy`); `HEALTH_READY_SECRET` matches `.env` |

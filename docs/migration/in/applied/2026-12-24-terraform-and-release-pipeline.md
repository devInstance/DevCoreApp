---
origin: Tentrie
targets: [DevCoreApp]
scope:
  - deploy/terraform/
  - deploy/deploy.sh
  - azure-pipelines-release.yml
  - docs/ReleasePipeline.md
status: applied
change: "Tentrie 78a5999"
related:
  - 2026-11-18-container-deployment.md   # apply first
---

# AWS infrastructure as code, a deploy script and a release pipeline

_Written at the hub on 2026-12-24 from Tentrie's code, which was added after its container document._

## Proposed change

| File | What it does |
|---|---|
| `deploy/terraform/` | One ARM EC2 server, Elastic IP, security group without SSH, buckets, ECR, IAM, snapshots, budget, SES identity, CI user |
| `deploy/deploy.sh <tag>` | Pulls the image, dumps the database, switches the version, waits until healthy |
| `azure-pipelines-release.yml` | On a `v*` tag: build for arm64, push, deploy over SSM, check the public URL |

Replace the product name, account and domain. **Do not copy** `tfplan`, `terraform.tfvars` or `backend.hcl`: a plan file
contains state. Ignore `tfplan`, `*.tfplan`, `*.tfstate*` and `.terraform/`.

## Verification

`terraform fmt -check` and `terraform validate`; `bash -n` on the scripts.

output "elastic_ip" {
  description = "Public IP of the server. Point the domain's A record here."
  value       = aws_eip.server.public_ip
}

output "instance_id" {
  value = aws_instance.server.id
}

output "ssm_command" {
  description = "Open a shell on the server (needs the Session Manager plugin)."
  value       = "aws ssm start-session --target ${aws_instance.server.id} --region ${var.region}"
}

output "ecr_registry" {
  description = "Registry host for docker login / image names (RUNBOOK.md section 1)."
  value       = "${local.account_id}.dkr.ecr.${var.region}.amazonaws.com"
}

output "ecr_repositories" {
  value = { for k, r in aws_ecr_repository.repo : k => r.repository_url }
}

output "files_bucket" {
  value = aws_s3_bucket.files.bucket
}

output "backups_bucket" {
  value = aws_s3_bucket.backups.bucket
}

output "deploy_bundle_prefix" {
  description = "Where deploy bundles (tar of deploy/) go; RUNBOOK.md section 2."
  value       = "s3://${aws_s3_bucket.backups.bucket}/deploy/"
}

output "env_values" {
  description = "Infrastructure values for the server's .env (secrets are added by hand)."
  value       = <<-EOT
    AWS_REGION=${var.region}
    DOMAIN=${var.domain}
    APP_IMAGE=${aws_ecr_repository.repo["app"].repository_url}
    PG_IMAGE=${aws_ecr_repository.repo["postgres"].repository_url}
    STORAGE_PROVIDER=S3
    FILES_BUCKET=${aws_s3_bucket.files.bucket}
    WALG_S3_PREFIX=s3://${aws_s3_bucket.backups.bucket}/walg
    DUMPS_S3_PREFIX=s3://${aws_s3_bucket.backups.bucket}/dumps
  EOT
}

output "ci_user" {
  description = "IAM user of the release pipeline; create its access key by hand (ci.tf)."
  value       = aws_iam_user.ci.name
}

output "pipeline_variables" {
  description = "Non-secret values for the Azure DevOps variable group devcoreapp-release (docs/ReleasePipeline.md)."
  value       = <<-EOT
    AWS_REGION=${var.region}
    ECR_REGISTRY=${local.account_id}.dkr.ecr.${var.region}.amazonaws.com
    INSTANCE_ID=${aws_instance.server.id}
    BACKUPS_BUCKET=${aws_s3_bucket.backups.bucket}
    APP_DOMAIN=${var.domain}
  EOT
}

output "dns_records" {
  description = "Add these at the DNS provider (not Route 53)."
  value = concat(
    [{ type = "A", name = var.domain, value = aws_eip.server.public_ip, purpose = "app" }],
    [for t in aws_sesv2_email_identity.domain.dkim_signing_attributes[0].tokens : {
      type    = "CNAME"
      name    = "${t}._domainkey.${var.domain}"
      value   = "${t}.dkim.amazonses.com"
      purpose = "SES DKIM"
    }]
  )
}

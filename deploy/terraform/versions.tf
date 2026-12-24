terraform {
  required_version = ">= 1.10"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.0"
    }
  }

  # Partial configuration: bucket, key and region come from backend.hcl
  # (terraform init -backend-config=backend.hcl). use_lockfile = S3-native locking, no DynamoDB.
  backend "s3" {
    use_lockfile = true
    encrypt      = true
  }
}

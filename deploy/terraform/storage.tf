# Two buckets, both private, versioned, SSE-S3, TLS only.
#
# files   — uploaded files (StorageConfiguration:Provider = S3). The app reads and writes through
#           the instance role; downloads stream through the app, so no CORS rule is needed.
# backups — WAL-G (walg/), logical dumps (dumps/) and deploy bundles (deploy/). The instance role
#           cannot delete here; lifecycle rules do the expiry. Object Lock is OFF for now: whether
#           WAL-G sends the checksum header Object-Lock buckets require is untested. It can be
#           turned on later on this (versioned) bucket — see README.md.

locals {
  files_bucket   = "${local.name}-files-${local.account_id}"
  backups_bucket = "${local.name}-backups-${local.account_id}"
}

# --- files -------------------------------------------------------------------------------------

resource "aws_s3_bucket" "files" {
  bucket = local.files_bucket
}

resource "aws_s3_bucket_ownership_controls" "files" {
  bucket = aws_s3_bucket.files.id
  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

resource "aws_s3_bucket_public_access_block" "files" {
  bucket                  = aws_s3_bucket.files.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_versioning" "files" {
  bucket = aws_s3_bucket.files.id
  versioning_configuration {
    status = "Enabled"
  }
}

resource "aws_s3_bucket_server_side_encryption_configuration" "files" {
  bucket = aws_s3_bucket.files.id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_s3_bucket_lifecycle_configuration" "files" {
  bucket     = aws_s3_bucket.files.id
  depends_on = [aws_s3_bucket_versioning.files]

  rule {
    id     = "old-versions"
    status = "Enabled"
    filter {}

    # Overwritten or deleted files stay recoverable for 30 days.
    noncurrent_version_expiration {
      noncurrent_days = 30
    }
    expiration {
      expired_object_delete_marker = true
    }
    abort_incomplete_multipart_upload {
      days_after_initiation = 7
    }
  }
}

resource "aws_s3_bucket_policy" "files" {
  bucket     = aws_s3_bucket.files.id
  policy     = data.aws_iam_policy_document.tls_only["files"].json
  depends_on = [aws_s3_bucket_public_access_block.files]
}

# --- backups -----------------------------------------------------------------------------------

resource "aws_s3_bucket" "backups" {
  bucket = local.backups_bucket
}

resource "aws_s3_bucket_ownership_controls" "backups" {
  bucket = aws_s3_bucket.backups.id
  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

resource "aws_s3_bucket_public_access_block" "backups" {
  bucket                  = aws_s3_bucket.backups.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_versioning" "backups" {
  bucket = aws_s3_bucket.backups.id
  versioning_configuration {
    status = "Enabled"
  }
}

resource "aws_s3_bucket_server_side_encryption_configuration" "backups" {
  bucket = aws_s3_bucket.backups.id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_s3_bucket_lifecycle_configuration" "backups" {
  bucket     = aws_s3_bucket.backups.id
  depends_on = [aws_s3_bucket_versioning.backups]

  # WAL segments and base backups: nightly full backups make age-based expiry safe
  # (restorable window ≈ the last 29 days). RUNBOOK.md section 4.
  rule {
    id     = "walg"
    status = "Enabled"
    filter {
      prefix = "walg/"
    }
    expiration {
      days = 30
    }
  }

  rule {
    id     = "dumps"
    status = "Enabled"
    filter {
      prefix = "dumps/"
    }
    expiration {
      days = 35
    }
  }

  # Applies to every prefix (deploy/ included, whose current objects never expire).
  rule {
    id     = "cleanup"
    status = "Enabled"
    filter {}

    noncurrent_version_expiration {
      noncurrent_days = 1
    }
    abort_incomplete_multipart_upload {
      days_after_initiation = 7
    }
  }

  # Removes delete markers left once all their noncurrent versions are gone. Must be its own
  # rule: a rule with expired_object_delete_marker cannot also expire by days.
  rule {
    id     = "delete-markers"
    status = "Enabled"
    filter {}

    expiration {
      expired_object_delete_marker = true
    }
  }
}

resource "aws_s3_bucket_policy" "backups" {
  bucket     = aws_s3_bucket.backups.id
  policy     = data.aws_iam_policy_document.tls_only["backups"].json
  depends_on = [aws_s3_bucket_public_access_block.backups]
}

# --- shared ------------------------------------------------------------------------------------

data "aws_iam_policy_document" "tls_only" {
  for_each = {
    files   = aws_s3_bucket.files.arn
    backups = aws_s3_bucket.backups.arn
  }

  statement {
    sid     = "DenyInsecureTransport"
    effect  = "Deny"
    actions = ["s3:*"]
    resources = [
      each.value,
      "${each.value}/*",
    ]
    principals {
      type        = "*"
      identifiers = ["*"]
    }
    condition {
      test     = "Bool"
      variable = "aws:SecureTransport"
      values   = ["false"]
    }
  }
}

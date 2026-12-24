# The server: one Graviton instance running Docker Compose (RUNBOOK.md).

data "aws_ssm_parameter" "ubuntu_arm64" {
  name = "/aws/service/canonical/ubuntu/server/24.04/stable/current/arm64/hvm/ebs-gp3/ami-id"
}

resource "aws_instance" "server" {
  ami                    = data.aws_ssm_parameter.ubuntu_arm64.insecure_value
  instance_type          = var.instance_type
  subnet_id              = local.subnet_id
  vpc_security_group_ids = [aws_security_group.server.id]
  iam_instance_profile   = aws_iam_instance_profile.server.name

  # No key pair: shell access is Session Manager only.
  disable_api_termination = true

  user_data = templatefile("${path.module}/user-data.sh.tftpl", {
    project = var.project
    region  = var.region
  })

  metadata_options {
    http_endpoint = "enabled"
    http_tokens   = "required" # IMDSv2 only
    # Containers reach the metadata service through one extra network hop (the Docker bridge);
    # with the default of 1 the SDKs inside the containers find no credentials.
    http_put_response_hop_limit = 2
  }

  # t4g default is "unlimited": CPU bursts above baseline cost extra instead of being throttled.
  # "standard" caps cost but throttles when credits run out; switch if bills show surplus charges.
  credit_specification {
    cpu_credits = "unlimited"
  }

  root_block_device {
    volume_type           = "gp3"
    volume_size           = var.root_volume_gb
    encrypted             = true
    delete_on_termination = true
    tags = {
      Name     = "${local.name}-root"
      Snapshot = "${local.name}-daily"
    }
  }

  tags = {
    Name = "${local.name}-server"
  }

  lifecycle {
    # A newer Ubuntu AMI or an edited user-data script must not replace the running server
    # (user data runs on first boot only). Rebuild deliberately with -replace instead.
    # subnet_id: a new default subnet must not move the server either.
    ignore_changes = [ami, user_data, subnet_id]
  }
}

resource "aws_eip" "server" {
  domain = "vpc"
  tags = {
    Name = "${local.name}-server"
  }
}

resource "aws_eip_association" "server" {
  instance_id   = aws_instance.server.id
  allocation_id = aws_eip.server.id
}

# --- Daily root-volume snapshots (Data Lifecycle Manager) -------------------------------------
# A cheap whole-disk safety net next to the WAL-G backups: restores the server's state as of a
# day, e.g. after a bad OS upgrade. Not a database backup (a snapshot of a running Postgres is
# only crash-consistent).

data "aws_iam_policy_document" "dlm_assume" {
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["dlm.amazonaws.com"]
    }
  }
}

resource "aws_iam_role" "dlm" {
  name               = "${local.name}-dlm"
  assume_role_policy = data.aws_iam_policy_document.dlm_assume.json
}

resource "aws_iam_role_policy_attachment" "dlm" {
  role       = aws_iam_role.dlm.name
  policy_arn = "arn:${local.partition}:iam::aws:policy/service-role/AWSDataLifecycleManagerServiceRole"
}

resource "aws_dlm_lifecycle_policy" "root_snapshots" {
  description        = "${local.name} daily root volume snapshots - keep 7"
  execution_role_arn = aws_iam_role.dlm.arn
  state              = "ENABLED"

  policy_details {
    resource_types = ["VOLUME"]
    target_tags = {
      Snapshot = "${local.name}-daily"
    }

    schedule {
      name      = "daily"
      copy_tags = true

      create_rule {
        interval      = 24
        interval_unit = "HOURS"
        times         = ["05:00"] # UTC, after the 02:00 base backup and 03:00 dump
      }

      retain_rule {
        count = 7
      }
    }
  }
}

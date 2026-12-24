# Release pipeline identity (azure-pipelines-release.yml). It can push the app image, drop deploy
# bundles into the backups bucket's deploy/ prefix, and run a shell command on this one server.
# Nothing else: it cannot read backups, pull the Postgres image or touch any other instance.
#
# The access key is created by hand, not here, so the secret never lands in the Terraform state:
#   aws iam create-access-key --user-name <ci_user> --profile devcoreapp
# and goes into the Azure DevOps variable group `devcoreapp-release` (docs/ReleasePipeline.md).

resource "aws_iam_user" "ci" {
  name = "${local.name}-ci"
}

data "aws_iam_policy_document" "ci" {
  statement {
    sid       = "EcrAuth"
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }
  statement {
    sid = "EcrPushApp"
    actions = [
      "ecr:BatchCheckLayerAvailability",
      "ecr:BatchGetImage",
      "ecr:CompleteLayerUpload",
      "ecr:DescribeImages",
      "ecr:GetDownloadUrlForLayer",
      "ecr:InitiateLayerUpload",
      "ecr:PutImage",
      "ecr:UploadLayerPart",
    ]
    resources = [aws_ecr_repository.repo["app"].arn]
  }

  statement {
    sid       = "DeployBundles"
    actions   = ["s3:PutObject"]
    resources = ["${aws_s3_bucket.backups.arn}/deploy/*"]
  }

  # Run Command on the server only, and only with the stock shell-script document.
  statement {
    sid     = "RunOnServer"
    actions = ["ssm:SendCommand"]
    resources = [
      aws_instance.server.arn,
      "arn:${local.partition}:ssm:${var.region}::document/AWS-RunShellScript",
    ]
  }
  # Reading a command's status and output has no resource-level permissions.
  statement {
    sid       = "ReadCommandResults"
    actions   = ["ssm:GetCommandInvocation", "ssm:ListCommandInvocations"]
    resources = ["*"]
  }
}

resource "aws_iam_user_policy" "ci" {
  name   = "${local.name}-ci"
  user   = aws_iam_user.ci.name
  policy = data.aws_iam_policy_document.ci.json
}

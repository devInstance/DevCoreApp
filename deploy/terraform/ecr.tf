# Image repositories. Tags are immutable: a tag (the commit SHA, or 17-3.0.9 for Postgres) always
# means the same image, so rollback by tag is exact.

locals {
  repositories = {
    app      = "${var.project}/app"
    postgres = "${var.project}/postgres-walg"
  }
}

resource "aws_ecr_repository" "repo" {
  for_each = local.repositories

  name                 = each.value
  image_tag_mutability = "IMMUTABLE"

  image_scanning_configuration {
    scan_on_push = true
  }

  encryption_configuration {
    encryption_type = "AES256"
  }
}

resource "aws_ecr_lifecycle_policy" "repo" {
  for_each   = aws_ecr_repository.repo
  repository = each.value.name

  policy = jsonencode({
    rules = [{
      rulePriority = 1
      description  = "Keep the last 20 images"
      selection = {
        tagStatus   = "any"
        countType   = "imageCountMoreThan"
        countNumber = 20
      }
      action = { type = "expire" }
    }]
  })
}

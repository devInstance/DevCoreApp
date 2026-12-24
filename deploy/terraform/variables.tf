variable "project" {
  description = "Short product name; prefixes every resource name."
  type        = string
  default     = "devcoreapp"
}

variable "environment" {
  description = "Environment name (prod, staging, ...)."
  type        = string
  default     = "prod"
}

variable "region" {
  description = "AWS region for everything except the budget (global)."
  type        = string
  default     = "us-east-1"
}

variable "domain" {
  description = "Public host name of the app (DNS A record -> the Elastic IP). Also the SES identity."
  type        = string
}

variable "instance_type" {
  description = "EC2 instance type. Must be arm64 (Graviton): the images are built for linux/arm64."
  type        = string
  default     = "t4g.medium"
}

variable "root_volume_gb" {
  description = "Root volume size (gp3). Holds Docker images and the Postgres volume."
  type        = number
  default     = 40
}

variable "budget_limit_usd" {
  description = "Monthly cost budget for the whole account, in USD."
  type        = number
  default     = 50
}

variable "alert_email" {
  description = "Receives budget alerts."
  type        = string
}

# SES domain identity with Easy DKIM: the app sends through the SES API with the instance role.
# Verification (3 CNAMEs at the DNS provider) and leaving the SES sandbox (a manual request,
# ~1 day) take time, so start both early.

resource "aws_sesv2_email_identity" "domain" {
  email_identity = var.domain

  dkim_signing_attributes {
    next_signing_key_length = "RSA_2048_BIT"
  }
}

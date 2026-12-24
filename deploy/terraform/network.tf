# The account's default VPC: one public instance needs nothing more. No port 22 — shell access is
# Session Manager only, which needs outbound HTTPS and no inbound rule.

data "aws_vpc" "default" {
  default = true
}

data "aws_subnets" "default" {
  filter {
    name   = "vpc-id"
    values = [data.aws_vpc.default.id]
  }
  filter {
    name   = "default-for-az"
    values = ["true"]
  }
}

# t4g is not offered in every AZ (e.g. use1-az3): pick a default subnet in an AZ that has it.
data "aws_ec2_instance_type_offerings" "available" {
  location_type = "availability-zone"
  filter {
    name   = "instance-type"
    values = [var.instance_type]
  }
}

data "aws_subnet" "default" {
  for_each = toset(data.aws_subnets.default.ids)
  id       = each.value
}

locals {
  usable_subnets = sort([
    for s in data.aws_subnet.default : s.id
    if contains(data.aws_ec2_instance_type_offerings.available.locations, s.availability_zone)
  ])
  subnet_id = local.usable_subnets[0]
}

resource "aws_security_group" "server" {
  name        = "${local.name}-server"
  description = "DevCoreApp: HTTP/HTTPS in (Caddy), everything out. No SSH."
  vpc_id      = data.aws_vpc.default.id
}

locals {
  ingress = {
    http_v4  = { port = 80, protocol = "tcp", cidr = "0.0.0.0/0" }
    http_v6  = { port = 80, protocol = "tcp", cidr = "::/0" }
    https_v4 = { port = 443, protocol = "tcp", cidr = "0.0.0.0/0" }
    https_v6 = { port = 443, protocol = "tcp", cidr = "::/0" }
    h3_v4    = { port = 443, protocol = "udp", cidr = "0.0.0.0/0" }
    h3_v6    = { port = 443, protocol = "udp", cidr = "::/0" }
  }
}

resource "aws_vpc_security_group_ingress_rule" "server" {
  for_each = local.ingress

  security_group_id = aws_security_group.server.id
  description       = each.key
  ip_protocol       = each.value.protocol
  from_port         = each.value.port
  to_port           = each.value.port
  cidr_ipv4         = strcontains(each.value.cidr, ":") ? null : each.value.cidr
  cidr_ipv6         = strcontains(each.value.cidr, ":") ? each.value.cidr : null
}

resource "aws_vpc_security_group_egress_rule" "all_v4" {
  security_group_id = aws_security_group.server.id
  ip_protocol       = "-1"
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_vpc_security_group_egress_rule" "all_v6" {
  security_group_id = aws_security_group.server.id
  ip_protocol       = "-1"
  cidr_ipv6         = "::/0"
}

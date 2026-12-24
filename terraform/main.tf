terraform {
  backend "cos" {
    prefix = "mainapp-infrastructure"
  }

  required_providers {
    tencentcloud = {
      source  = "tencentcloudstack/tencentcloud"
      version = ">= 1.80.0"
    }
    tls = {
      source  = "hashicorp/tls"
      version = "~> 4.0"
    }
  }
}

provider "tencentcloud" {
  region = var.region
}

locals {
  name_suffix = "${var.project_name}-${var.environment}"
  key_hash    = substr(md5(local.name_suffix), 0, 10)
}

data "tencentcloud_instance_types" "mainapp" {
  availability_zone = var.availability_zone
  cpu_core_count    = var.mainapp_cvm_cpu_core_count
  memory_size       = var.mainapp_cvm_memory_size
  exclude_sold_out  = true
}

locals {
  mainapp_resolved_instance_type = length(trimspace(var.mainapp_cvm_instance_type)) > 0 ? var.mainapp_cvm_instance_type : data.tencentcloud_instance_types.mainapp.instance_types[0].instance_type
}

# --- VPC & Subnet ---
resource "tencentcloud_vpc" "main" {
  name         = "vpc-${local.name_suffix}"
  cidr_block   = "10.0.0.0/16"
  is_multicast = false
}

resource "tencentcloud_subnet" "main" {
  vpc_id            = tencentcloud_vpc.main.id
  name              = "subnet-${local.name_suffix}"
  cidr_block        = "10.0.1.0/24"
  availability_zone = var.availability_zone
  is_multicast      = false
}

# --- Security Group ---
resource "tencentcloud_security_group" "web" {
  name        = "mainapp-web-sg"
  description = "Security group for MainApp Web Server"
}

resource "tencentcloud_security_group_rule_set" "web_rules" {
  security_group_id = tencentcloud_security_group.web.id

  # Inbound Rules
  ingress {
    action      = "ACCEPT"
    cidr_block  = "0.0.0.0/0"
    protocol    = "TCP"
    port        = "22"
    description = "SSH"
  }
  ingress {
    action      = "ACCEPT"
    cidr_block  = "0.0.0.0/0"
    protocol    = "TCP"
    port        = "80"
    description = "HTTP (Frontend)"
  }
  ingress {
    action      = "ACCEPT"
    cidr_block  = "0.0.0.0/0"
    protocol    = "TCP"
    port        = "443"
    description = "HTTPS"
  }
  ingress {
    action      = "ACCEPT"
    cidr_block  = "0.0.0.0/0"
    protocol    = "TCP"
    port        = "5250"
    description = "Backend API / SignalR"
  }

  # MongoDB (27017)
  # Allow StreamerPortal CVM to connect to MongoDB on MainApp CVM (use private IP inside VPC).
  ingress {
    action      = "ACCEPT"
    cidr_block  = "${tencentcloud_instance.streamer_server.private_ip}/32"
    protocol    = "TCP"
    port        = "27017"
    description = "MongoDB from StreamerPortal CVM (private IP)"
  }

  # Optionally allow additional CIDRs (e.g. your IP for Compass) via var.mongo_allowed_cidr_blocks
  dynamic "ingress" {
    for_each = toset(var.mongo_allowed_cidr_blocks)
    content {
      action      = "ACCEPT"
      cidr_block  = ingress.value
      protocol    = "TCP"
      port        = "27017"
      description = "MongoDB (allowed cidr)"
    }
  }

  # Outbound Rules
  egress {
    action      = "ACCEPT"
    cidr_block  = "0.0.0.0/0"
    protocol    = "ALL"
    port        = "ALL"
    description = "Allow all outbound traffic"
  }
}

# --- SSH Key Pair ---
resource "tls_private_key" "deploy" {
  algorithm = "ED25519"
}

resource "tencentcloud_key_pair" "deploy" {
  key_name   = "deploy_${replace(local.name_suffix, "-", "_")}"
  public_key = tls_private_key.deploy.public_key_openssh
}

# --- CVM Instance ---
resource "tencentcloud_instance" "web_server" {
  instance_name              = "cvm-${local.name_suffix}"
  availability_zone          = var.availability_zone
  image_id                   = var.cvm_image_id
  instance_type              = local.mainapp_resolved_instance_type
  system_disk_type           = "CLOUD_PREMIUM"
  system_disk_size           = 50
  allocate_public_ip         = true
  internet_max_bandwidth_out = var.bandwidth_out
  vpc_id                     = tencentcloud_vpc.main.id
  subnet_id                  = tencentcloud_subnet.main.id
  orderly_security_groups    = [tencentcloud_security_group.web.id]
  key_ids                    = [tencentcloud_key_pair.deploy.id]

  lifecycle {
    precondition {
      condition     = length(trimspace(var.mainapp_cvm_instance_type)) > 0 || length(data.tencentcloud_instance_types.mainapp.instance_types) > 0
      error_message = "No CVM instance type is available for the requested cpu/memory in this availability_zone. Try lowering cpu/memory or changing availability_zone."
    }
  }

  # User data to install Docker and Docker Compose on Ubuntu
  user_data_raw = base64encode(<<-EOF
    #!/bin/bash
    apt-get update
    apt-get install -y ca-certificates curl gnupg
    install -m 0755 -d /etc/apt/keyrings
    curl -fsSL https://download.docker.com/linux/ubuntu/gpg | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
    chmod a+r /etc/apt/keyrings/docker.gpg
    echo "deb [arch="$(dpkg --print-architecture)" signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu "$(. /etc/os-release && echo "$VERSION_CODENAME")" stable" | tee /etc/apt/sources.list.d/docker.list > /dev/null
    apt-get update
    apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
    usermod -aG docker ubuntu
    mkdir -p /opt/football247
    chown ubuntu:ubuntu /opt/football247
  EOF
  )
}

# --- SSH Key Pair for Streamer Portal ---
resource "tls_private_key" "streamer_deploy" {
  algorithm = "ED25519"
}

resource "tencentcloud_key_pair" "streamer_deploy" {
  key_name   = "sdeploy_${local.key_hash}"
  public_key = tls_private_key.streamer_deploy.public_key_openssh
}

# --- Streamer Portal CVM Instance ---
resource "tencentcloud_instance" "streamer_server" {
  instance_name              = "cvm-streamer-${local.name_suffix}"
  availability_zone          = var.availability_zone
  image_id                   = var.cvm_image_id
  instance_type              = var.streamer_cvm_instance_type
  system_disk_type           = "CLOUD_PREMIUM"
  system_disk_size           = 50
  allocate_public_ip         = true
  internet_max_bandwidth_out = var.bandwidth_out
  vpc_id                     = tencentcloud_vpc.main.id
  subnet_id                  = tencentcloud_subnet.main.id
  orderly_security_groups    = [tencentcloud_security_group.web.id]
  key_ids                    = [tencentcloud_key_pair.streamer_deploy.id]

  # User data to install Docker and Docker Compose on Ubuntu
  user_data_raw = base64encode(<<-EOF
    #!/bin/bash
    apt-get update
    apt-get install -y ca-certificates curl gnupg
    install -m 0755 -d /etc/apt/keyrings
    curl -fsSL https://download.docker.com/linux/ubuntu/gpg | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
    chmod a+r /etc/apt/keyrings/docker.gpg
    echo "deb [arch="$(dpkg --print-architecture)" signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu "$(. /etc/os-release && echo "$VERSION_CODENAME")" stable" | tee /etc/apt/sources.list.d/docker.list > /dev/null
    apt-get update
    apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
    usermod -aG docker ubuntu
    mkdir -p /opt/streamerportal
    chown ubuntu:ubuntu /opt/streamerportal
  EOF
  )
}

output "public_ip" {
  value       = tencentcloud_instance.web_server.public_ip
  description = "The public IP address of the CVM"
}

output "private_ip" {
  value       = tencentcloud_instance.web_server.private_ip
  description = "The private IP address of the Goals247 CVM (inside VPC)"
}

output "ssh_username" {
  value       = "ubuntu"
  description = "Default SSH username for the CVM image"
}

output "football247_candidate_instance_types" {
  value       = slice([for t in data.tencentcloud_instance_types.mainapp.instance_types : t.instance_type], 0, 10)
  description = "First 10 available instance types that match cpu/memory in the selected zone (for troubleshooting)."
}

output "ssh_private_key" {
  value       = tls_private_key.deploy.private_key_openssh
  sensitive   = true
  description = "The private key to SSH into the CVM"
}

output "streamer_public_ip" {
  value       = tencentcloud_instance.streamer_server.public_ip
  description = "The public IP address of the Streamer Portal CVM"
}

output "streamer_private_ip" {
  value       = tencentcloud_instance.streamer_server.private_ip
  description = "The private IP address of the Streamer Portal CVM (inside VPC)"
}

output "streamer_ssh_private_key" {
  value       = tls_private_key.streamer_deploy.private_key_openssh
  sensitive   = true
  description = "The private key to SSH into the Streamer Portal CVM"
}

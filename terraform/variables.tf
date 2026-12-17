variable "environment" {
  description = "Environment name (dev, staging, prod)"
  type        = string
  default     = "dev"
}

variable "region" {
  description = "Tencent Cloud region (e.g. ap-guangzhou)"
  type        = string
  default     = "ap-guangzhou"
}

variable "project_name" {
  description = "Project name prefix for resource naming"
  type        = string
  default     = "mainapp"
}

variable "availability_zone" {
  description = "Tencent Cloud availability zone (e.g. ap-guangzhou-6)"
  type        = string
  default     = "ap-guangzhou-6"
}

variable "mainapp_cvm_instance_type" {
  description = "CVM instance type override for MainApp server (leave empty to auto-pick by cpu/memory in the given zone)"
  type        = string
  default     = ""
}

variable "mainapp_cvm_cpu_core_count" {
  description = "Desired CPU cores for MainApp server"
  type        = number
  default     = 8
}

variable "mainapp_cvm_memory_size" {
  description = "Desired memory size (GB) for MainApp server"
  type        = number
  default     = 16
}

variable "streamer_cvm_instance_type" {
  description = "CVM instance type for Streamer Portal server"
  type        = string
  default     = "S5.MEDIUM4"
}

variable "cvm_image_id" {
  description = "CVM image ID (Ubuntu 22.04 LTS)"
  type        = string
  default     = "img-487zeit5" # Standard Ubuntu 22.04 ID in ap-guangzhou (might vary by region, but acceptable as default)
}

variable "bandwidth_out" {
  description = "Max outbound bandwidth in Mbps"
  type        = number
  default     = 5
}

variable "mongo_allowed_cidr_blocks" {
  description = "CIDR blocks allowed to access MongoDB (port 27017) on the MainApp CVM, in addition to StreamerPortal CVM private IP. Default allows from anywhere (0.0.0.0/0) - restrict to specific IPs for security."
  type        = list(string)
  default     = ["0.0.0.0/0"]
}

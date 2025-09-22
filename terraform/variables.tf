variable "aws_region" {
  description = "AWS region"
  type        = string
  default     = "ap-south-1"
}

variable "environment" {
  description = "Environment name"
  type        = string
  default     = "dev"
}

variable "project_name" {
  description = "Project name for resource naming"
  type        = string
  default     = "16Score"
}

variable "static_bucket_name" {
  description = "S3 bucket name for static HTML files"
  type        = string
  default     = "16score-static-html"
}

variable "images_bucket_name" {
  description = "S3 bucket name for images"
  type        = string
  default     = "16score-images"
}

variable "custom_domain_name" {
  description = "Custom domain name (optional)"
  type        = string
  default     = ""
}

variable "acm_certificate_arn" {
  description = "ACM Certificate ARN for custom domain (optional)"
  type        = string
  default     = ""
}
output "cloudfront_distribution_id" {
  description = "CloudFront Distribution ID"
  value       = aws_cloudfront_distribution.main.id
}

output "cloudfront_domain_name" {
  description = "CloudFront Distribution Domain Name"
  value       = aws_cloudfront_distribution.main.domain_name
}

output "cloudfront_distribution_url" {
  description = "CloudFront Distribution URL"
  value       = "https://${aws_cloudfront_distribution.main.domain_name}"
}

output "origin_access_identity_id" {
  description = "Origin Access Identity ID"
  value       = aws_cloudfront_origin_access_identity.main.id
}

output "article_url_pattern" {
  description = "Clean URL pattern for articles"
  value       = "https://${aws_cloudfront_distribution.main.domain_name}/{category}/{id}/{slug}/"
}

output "image_url_pattern" {
  description = "URL pattern for images"
  value       = "https://${aws_cloudfront_distribution.main.domain_name}/{image-filename}.{ext}"
}

output "deployment_commands" {
  description = "Commands to update .env file"
  value = <<-EOT
    Update your .env file with:
    CLOUDFRONT_DISTRIBUTION_ID=${aws_cloudfront_distribution.main.id}
    CDN_DOMAIN=${aws_cloudfront_distribution.main.domain_name}
    SITE_DOMAIN=${aws_cloudfront_distribution.main.domain_name}
  EOT
}
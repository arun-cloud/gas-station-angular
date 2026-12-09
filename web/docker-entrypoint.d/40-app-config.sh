#!/bin/sh
# Writes runtime settings at container start so one image serves every environment.
set -e

# 1. The API location for the Angular app. Empty means same origin (nginx forwards /api).
printf '{\n  "apiBaseUrl": "%s"\n}\n' "${API_BASE_URL:-}" > /usr/share/nginx/html/config.json

# 2. Security headers. connect-src must allow the API origin when it is on another host.
api_origin=""
if [ -n "${API_BASE_URL:-}" ]; then
  api_origin=$(printf '%s' "$API_BASE_URL" | sed -E 's#^(https?://[^/]+).*#\1#')
fi
mkdir -p /etc/nginx/snippets
{
  echo "add_header X-Content-Type-Options \"nosniff\" always;"
  echo "add_header X-Frame-Options \"DENY\" always;"
  echo "add_header Referrer-Policy \"strict-origin-when-cross-origin\" always;"
  echo "add_header Permissions-Policy \"camera=(), microphone=(), geolocation=(), payment=()\" always;"
  echo "add_header Cross-Origin-Opener-Policy \"same-origin\" always;"
  echo "add_header Content-Security-Policy \"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self' ${api_origin}; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'\" always;"
  # Only behind HTTPS: browsers then refuse plain HTTP for a year.
  if [ "${ENABLE_HSTS:-false}" = "true" ]; then
    echo "add_header Strict-Transport-Security \"max-age=31536000; includeSubDomains\" always;"
  fi
} > /etc/nginx/snippets/security-headers.conf

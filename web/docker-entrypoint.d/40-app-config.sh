#!/bin/sh
set -e
printf '{\n  "apiBaseUrl": "%s"\n}\n' "${API_BASE_URL:-}" > /usr/share/nginx/html/config.json

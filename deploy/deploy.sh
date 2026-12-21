#!/usr/bin/env bash
# Runs on the server (sent by the GitHub Actions deploy job through Systems Manager).
# Usage: deploy.sh <image URI with tag>
set -euo pipefail
cd "$(dirname "$0")"

IMAGE="$1"
TOKEN=$(curl -fsS -X PUT http://169.254.169.254/latest/api/token -H "X-aws-ec2-metadata-token-ttl-seconds: 60")
REGION=$(curl -fsS -H "X-aws-ec2-metadata-token: $TOKEN" http://169.254.169.254/latest/meta-data/placement/region)

# Secrets and settings from Parameter Store: /vivabev/app/<Name> becomes <Name>=<value> for the app.
# Names use __ for nesting, e.g. /vivabev/app/ConnectionStrings__VivaBev
aws ssm get-parameters-by-path --region "$REGION" --path /vivabev/app/ --with-decryption \
  --query "Parameters[*].[Name,Value]" --output text |
  while IFS=$'\t' read -r name value; do
    # Compose reads $ in this file as the start of a variable: double it so a secret arrives unchanged
    printf '%s=%s\n' "${name#/vivabev/app/}" "${value//\$/\$\$}"
  done > app.env.new
if [ ! -s app.env.new ]; then echo "No parameters under /vivabev/app/ in $REGION" >&2; exit 1; fi
install -m 600 app.env.new app.env && rm app.env.new

DOMAIN=$(aws ssm get-parameter --region "$REGION" --name /vivabev/domain --query Parameter.Value --output text)
printf 'IMAGE=%s\nDOMAIN=%s\n' "$IMAGE" "$DOMAIN" > .env

# Pull the new image from ECR and swap it in; Caddy keeps running
aws ecr get-login-password --region "$REGION" | docker login --username AWS --password-stdin "${IMAGE%%/*}"
docker compose pull app
docker compose up -d --remove-orphans

# Wait for the app to answer (it migrates the database on startup)
for i in $(seq 1 60); do
  if docker compose exec -T caddy wget -qO- http://app:8080/health >/dev/null 2>&1; then
    echo "Deployed $IMAGE"
    docker image prune -af --filter "until=72h" >/dev/null || true
    exit 0
  fi
  sleep 5
done
echo "The app didn't become healthy. Last logs:" >&2
docker compose logs --tail 80 app >&2
exit 1

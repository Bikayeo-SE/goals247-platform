#!/bin/bash
# Deploy SRS + Coturn + Tracker to a Contabo VPS
# Usage: SRS_HOST=<ip> ./deploy.sh
set -euo pipefail

SRS_HOST="${SRS_HOST:?Set SRS_HOST env var (Contabo VPS IP or domain)}"
SSH_USER="${SSH_USER:-root}"
REMOTE_DIR="/opt/goals247/srs"
CONF_DIR="/opt/srs/conf"

echo "=== Syncing SRS config to ${SRS_HOST} ==="
ssh "${SSH_USER}@${SRS_HOST}" "mkdir -p ${REMOTE_DIR} ${CONF_DIR}"

# Copy config files
scp docker-compose.yml srs.conf "${SSH_USER}@${SRS_HOST}:${REMOTE_DIR}/"

# Copy .env if exists (contains CALLBACK_URL, TURN credentials)
if [ -f .env ]; then
  scp .env "${SSH_USER}@${SRS_HOST}:${REMOTE_DIR}/"
fi

# Generate srs.conf from template (thay ${CALLBACK_URL} placeholder)
echo "=== Generating srs.conf ==="
ssh "${SSH_USER}@${SRS_HOST}" "cd ${REMOTE_DIR} && \
  [ -f .env ] && export \$(grep -v '^#' .env | xargs) ; \
  envsubst < srs.conf > ${CONF_DIR}/srs.conf"

# Pull latest images and restart
echo "=== Starting services ==="
ssh "${SSH_USER}@${SRS_HOST}" "cd ${REMOTE_DIR} && docker compose pull && docker compose up -d"

echo "=== Done! ==="
echo "RTMP ingest: rtmp://${SRS_HOST}/live"
echo "HTTP output: http://${SRS_HOST}:8080/live/<streamName>.flv"
echo "HLS output:  http://${SRS_HOST}:8080/live/<streamName>.m3u8"
echo "SRS API:     http://${SRS_HOST}:1985/api/v1/versions"

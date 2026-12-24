#!/bin/sh
set -eu

BACKEND_HOST="${BACKEND_HOST:-mainapp_backend:8080}"
SRS_HOST="${SRS_HOST:-127.0.0.1:1}"
echo "[frontend] BACKEND_HOST=${BACKEND_HOST}"
echo "[frontend] SRS_HOST=${SRS_HOST}"
export BACKEND_HOST
export SRS_HOST

ORACLE_REFRESH_INTERVAL_MS="${ORACLE_REFRESH_INTERVAL_MS:-300000}"

SRS_TRACKER_HOST="${SRS_TRACKER_HOST:-}"
SRS_STUN_HOST="${SRS_STUN_HOST:-}"

ENV_JS_PATH="/app/dist/Frontend/browser/env.js"
cat > "$ENV_JS_PATH" <<EOF
window.__MAINAPP_CONFIG__ = window.__MAINAPP_CONFIG__ || {};
window.__MAINAPP_CONFIG__.oracleRefreshIntervalMs = "${ORACLE_REFRESH_INTERVAL_MS}";
window.__MAINAPP_CONFIG__.p2pTrackerHost = "${SRS_TRACKER_HOST}";
window.__MAINAPP_CONFIG__.p2pStunHost = "${SRS_STUN_HOST}";
EOF

PORT="${PORT:-4000}"
export PORT
echo "[frontend] Starting SSR server on PORT=${PORT}..."
exec node /app/dist/Frontend/server/server.mjs

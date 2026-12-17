#!/bin/sh
set -eu

# Backend host - defaults to docker-compose service name, override via env var for Railway/other platforms
BACKEND_HOST="${BACKEND_HOST:-streamerportal_backend:8080}"

# SRS host for live streaming - defaults to localhost (graceful failure if not set)
SRS_HOST="${SRS_HOST:-127.0.0.1:1}"

# Auto-detect DNS resolver
RESOLVER=$(awk '/^nameserver/ { print $2; exit }' /etc/resolv.conf 2>/dev/null || echo "127.0.0.11")
case "$RESOLVER" in
  *:*) RESOLVER="[${RESOLVER}]" ;;
esac

echo "[streamerportal-frontend] BACKEND_HOST=${BACKEND_HOST}"
echo "[streamerportal-frontend] SRS_HOST=${SRS_HOST}"
echo "[streamerportal-frontend] RESOLVER=${RESOLVER}"

sed -i "s/__BACKEND_HOST__/${BACKEND_HOST}/g" /etc/nginx/conf.d/default.conf
sed -i "s/__SRS_HOST__/${SRS_HOST}/g" /etc/nginx/conf.d/default.conf
sed -i "s/__RESOLVER__/${RESOLVER}/g" /etc/nginx/conf.d/default.conf

echo "[streamerportal-frontend] Starting nginx..."
exec nginx -g "daemon off;"

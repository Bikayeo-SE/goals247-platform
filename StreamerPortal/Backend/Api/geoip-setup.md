# GeoIP setup

1. Download `GeoLite2-Country.mmdb` from MaxMind.
2. Place the file at `StreamerPortal/Backend/Api/Data/GeoLite2-Country.mmdb`.
3. If you want another location, set `GeoIp:DatabasePath` or environment variable `GEOIP_DATABASE_PATH`.
4. Restart the API.

Behavior:
- Uses MaxMind database first when the file is available.
- Falls back to CDN/proxy country headers when the database is missing or lookup fails.
- Local/private IP addresses are ignored for database lookup.

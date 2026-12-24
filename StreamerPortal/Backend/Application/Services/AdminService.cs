using Application.Interfaces;
using Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Threading.Tasks;
using BCrypt.Net;

namespace Application.Services
{
    public class AdminService : IAdminService
    {
        private readonly IUserRepository _userRepository;
        private readonly IStreamSessionRepository _streamSessionRepository;
        private readonly IStreamerHourlyRateRepository _streamerHourlyRateRepository;
        private readonly ITrackingEventRepository _trackingEventRepository;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AdminService> _logger;

        public AdminService(
            IUserRepository userRepository,
            IStreamSessionRepository streamSessionRepository,
            IStreamerHourlyRateRepository streamerHourlyRateRepository,
            ITrackingEventRepository trackingEventRepository,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            ILogger<AdminService> logger)
        {
            _userRepository = userRepository;
            _streamSessionRepository = streamSessionRepository;
            _streamerHourlyRateRepository = streamerHourlyRateRepository;
            _trackingEventRepository = trackingEventRepository;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<IEnumerable<User>> GetStreamersAsync()
        {
            return await _userRepository.GetStreamersAsync();
        }

        public async Task<IReadOnlyList<User>> GetUsersAsync()
        {
            return await _userRepository.GetAllAsync();
        }

        public async Task<User?> CreateStreamerAsync(string username, string password)
        {
            var existingUser = await _userRepository.GetByUsernameAsync(username);
            if (existingUser != null)
            {
                return null; // or throw exception
            }

            var user = new User
            {
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "Streamer"
            };

            await _userRepository.CreateAsync(user);
            return user;
        }

        public async Task<User?> UpdateUserProfileAsync(string id, string name, string nickname, DateTime birthdayUtc, string email)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(nickname) ||
                string.IsNullOrWhiteSpace(email))
            {
                throw new InvalidOperationException("Profile fields are required.");
            }

            var normalizedNickname = NormalizeNickname(nickname);
            var existing = await _userRepository.GetByNicknameNormalizedAsync(normalizedNickname);
            if (existing != null && existing.Id != id)
            {
                throw new InvalidOperationException("Nickname already exists.");
            }

            var birthday = DateTime.SpecifyKind(birthdayUtc.Date, DateTimeKind.Utc);

            await _userRepository.UpdateProfileAsync(id, name.Trim(), nickname.Trim(), normalizedNickname, birthday, email.Trim());
            return await _userRepository.GetByIdAsync(id);
        }

        public async Task<bool> DeleteStreamerAsync(string id)
        {
            return await _userRepository.DeleteStreamerAsync(id);
        }

        public async Task<IReadOnlyList<StreamSession>> GetSessionsAsync(string status, int limit, string? nicknameNormalized)
        {
            return await _streamSessionRepository.GetByStatusAsync(status, limit, nicknameNormalized);
        }

        public async Task<object> GetLiveHoursOverviewAsync(DateTime fromUtc, DateTime toUtc)
        {
            var streamers = (await _userRepository.GetStreamersAsync()).ToList();
            var sessions = await _streamSessionRepository.GetOverlappingRangeAsync(fromUtc, toUtc, 5000);

            var nowUtc = DateTime.UtcNow;
            var totals = new Dictionary<string, (long totalSeconds, int sessionCount, string? nicknameFromSession)>();
            var payTotals = new Dictionary<string, (decimal totalPay, bool hasAnyRate)>();

            var streamerIds = sessions.Select(s => s.StreamerId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            var rates = await _streamerHourlyRateRepository.GetByStreamersUpToAsync(streamerIds, toUtc);
            var ratesByStreamer = new Dictionary<string, List<StreamerHourlyRate>>();
            foreach (var r in rates)
            {
                if (!ratesByStreamer.TryGetValue(r.StreamerId, out var list))
                {
                    list = new List<StreamerHourlyRate>();
                    ratesByStreamer[r.StreamerId] = list;
                }
                list.Add(r);
            }

            foreach (var s in sessions)
            {
                var seconds = CalculateOverlapSeconds(s, fromUtc, toUtc, nowUtc);
                if (seconds <= 0)
                {
                    continue;
                }

                if (!totals.TryGetValue(s.StreamerId, out var cur))
                {
                    cur = (0, 0, s.StreamerNickname);
                }

                totals[s.StreamerId] = (cur.totalSeconds + seconds, cur.sessionCount + 1, cur.nicknameFromSession ?? s.StreamerNickname);

                if (ratesByStreamer.TryGetValue(s.StreamerId, out var ratesAsc) && ratesAsc.Count > 0)
                {
                    var overlapStart = GetOverlapStartUtc(s, fromUtc);
                    var overlapEnd = GetOverlapEndUtc(s, toUtc, nowUtc);
                    var (pay, hasRateForSession) = CalculatePayForInterval(overlapStart, overlapEnd, ratesAsc);
                    if (hasRateForSession)
                    {
                        if (!payTotals.TryGetValue(s.StreamerId, out var p))
                        {
                            p = (0m, false);
                        }
                        payTotals[s.StreamerId] = (p.totalPay + pay, true);
                    }
                }
            }

            var rows = streamers.Select(u =>
            {
                var has = totals.TryGetValue(u.Id!, out var t);
                var totalSeconds = has ? t.totalSeconds : 0;
                var sessionCount = has ? t.sessionCount : 0;
                var nickname = !string.IsNullOrWhiteSpace(u.Nickname) ? u.Nickname : (has ? t.nicknameFromSession : null);
                decimal? totalPay = null;
                if (u.Id != null && payTotals.TryGetValue(u.Id, out var pay) && pay.hasAnyRate)
                {
                    totalPay = Decimal.Round(pay.totalPay, 2);
                }

                decimal? currentRatePerHour = null;
                if (u.Id != null && ratesByStreamer.TryGetValue(u.Id, out var ratesAsc) && ratesAsc.Count > 0)
                {
                    var current = FindCurrentRateAtAsc(ratesAsc, toUtc);
                    if (current != null)
                    {
                        currentRatePerHour = Decimal.Round(current.RatePerHour, 2);
                    }
                }

                return new
                {
                    streamerId = u.Id,
                    streamerUsername = u.Username,
                    streamerNickname = nickname,
                    sessionCount,
                    totalSeconds,
                    totalHours = totalSeconds / 3600.0,
                    currency = "CNY",
                    currentRatePerHour,
                    totalPay
                };
            })
            .OrderByDescending(r => r.totalSeconds)
            .ThenBy(r => r.streamerNickname ?? r.streamerUsername)
            .ToList();

            return new
            {
                fromUtc,
                toUtc,
                rows
            };
        }

        public async Task<object?> GetLiveHoursDetailAsync(string streamerId, DateTime fromUtc, DateTime toUtc)
        {
            var user = await _userRepository.GetByIdAsync(streamerId);
            if (user == null)
            {
                return null;
            }

            var sessions = await _streamSessionRepository.GetOverlappingRangeByStreamerAsync(streamerId, fromUtc, toUtc, 2000);
            var ratesAsc = (await _streamerHourlyRateRepository.GetByStreamerAsync(streamerId, 500))
                .OrderBy(r => r.EffectiveFromUtc)
                .ToList();
            var nowUtc = DateTime.UtcNow;

            long totalSeconds = 0;
            decimal totalPay = 0m;
            var hasAnyRate = false;
            var sessionRows = new List<object>();

            foreach (var s in sessions)
            {
                var seconds = CalculateOverlapSeconds(s, fromUtc, toUtc, nowUtc);
                if (seconds <= 0)
                {
                    continue;
                }

                var overlapStart = GetOverlapStartUtc(s, fromUtc);
                var overlapEnd = GetOverlapEndUtc(s, toUtc, nowUtc);
                var (pay, hasRateForSession) = CalculatePayForInterval(overlapStart, overlapEnd, ratesAsc);
                if (hasRateForSession)
                {
                    hasAnyRate = true;
                    totalPay += pay;
                }

                totalSeconds += seconds;
                sessionRows.Add(new
                {
                    id = s.Id,
                    title = s.Title,
                    status = s.Status,
                    startDatetime = s.StartDatetime,
                    endDatetime = s.EndDatetime,
                    durationSeconds = seconds,
                    pay = hasRateForSession ? Decimal.Round(pay, 2) : (decimal?)null
                });
            }

            return new
            {
                streamerId = user.Id,
                streamerUsername = user.Username,
                streamerNickname = user.Nickname,
                fromUtc,
                toUtc,
                totalSeconds,
                totalHours = totalSeconds / 3600.0,
                currency = "CNY",
                totalPay = hasAnyRate ? Decimal.Round(totalPay, 2) : (decimal?)null,
                sessionCount = sessionRows.Count,
                sessions = sessionRows
            };
        }

        public async Task<object?> GetStreamerRatesAsync(string streamerId, int limit)
        {
            var user = await _userRepository.GetByIdAsync(streamerId);
            if (user == null)
            {
                return null;
            }

            var safeLimit = Math.Clamp(limit, 1, 200);
            var history = await _streamerHourlyRateRepository.GetByStreamerAsync(streamerId, safeLimit);
            var current = GetCurrentRateAt(history, DateTime.UtcNow);

            return new
            {
                streamerId = user.Id,
                streamerUsername = user.Username,
                streamerNickname = user.Nickname,
                currency = "CNY",
                currentRate = current == null
                    ? null
                    : new
                    {
                        ratePerHour = Decimal.Round(current.RatePerHour, 2),
                        currency = current.Currency,
                        effectiveFromUtc = current.EffectiveFromUtc
                    },
                history = history.Select(r => new
                {
                    ratePerHour = Decimal.Round(r.RatePerHour, 2),
                    currency = r.Currency,
                    effectiveFromUtc = r.EffectiveFromUtc,
                    createdAtUtc = r.CreatedAtUtc
                })
            };
        }

        public async Task<object?> AddStreamerRateAsync(string streamerId, decimal ratePerHour, DateTime effectiveFromUtc)
        {
            var user = await _userRepository.GetByIdAsync(streamerId);
            if (user == null)
            {
                return null;
            }

            if (ratePerHour <= 0m)
            {
                throw new InvalidOperationException("Rate must be greater than 0.");
            }

            effectiveFromUtc = DateTime.SpecifyKind(effectiveFromUtc, DateTimeKind.Utc);
            var exists = await _streamerHourlyRateRepository.ExistsByEffectiveFromAsync(streamerId, effectiveFromUtc);
            if (exists)
            {
                throw new InvalidOperationException("Rate effectiveFrom already exists.");
            }

            var rate = new StreamerHourlyRate
            {
                StreamerId = streamerId,
                Currency = "CNY",
                RatePerHour = Decimal.Round(ratePerHour, 2),
                EffectiveFromUtc = effectiveFromUtc,
                CreatedAtUtc = DateTime.UtcNow
            };

            await _streamerHourlyRateRepository.CreateAsync(rate);
            return await GetStreamerRatesAsync(streamerId, 50);
        }

        public async Task<object> GetTrackingDataAsync(int days)
        {
            var safeDays = Math.Clamp(days, 1, 30);
            var toUtc = DateTime.UtcNow;
            var fromUtc = toUtc.AddDays(-safeDays);
            var onlineSinceUtc = toUtc.AddMinutes(-5);
            var health = await GetTrackingHealthAsync();

            var totalEvents = await _trackingEventRepository.CountAsync(fromUtc, toUtc);
            var totalPageViews = await _trackingEventRepository.CountAsync(fromUtc, toUtc, "page_view");
            var uniqueVisitors = await _trackingEventRepository.CountUniqueVisitorsAsync(fromUtc, toUtc);
            var uniqueSessions = await _trackingEventRepository.CountUniqueSessionsAsync(fromUtc, toUtc);
            var onlineNow = await _trackingEventRepository.CountOnlineVisitorsAsync(onlineSinceUtc);
            var topPages = await _trackingEventRepository.GetTopPagesAsync(fromUtc, toUtc, 8);
            var topCountries = await _trackingEventRepository.GetCountriesAsync(fromUtc, toUtc, 8);
            var eventTypes = await _trackingEventRepository.GetEventTypeCountsAsync(fromUtc, toUtc, 8);
            var daily = await _trackingEventRepository.GetDailySummariesAsync(fromUtc, toUtc);
            var recent = await _trackingEventRepository.GetRecentEventsAsync(fromUtc, toUtc, 12);

            return new
            {
                fromUtc,
                toUtc,
                days = safeDays,
                health = new
                {
                    isHealthy = health.IsHealthy,
                    state = health.State,
                    messageKey = health.MessageKey,
                    lastAttemptUtc = health.LastAttemptUtc,
                    lastSuccessUtc = health.LastSuccessUtc,
                    consecutiveFailures = health.ConsecutiveFailures
                },
                overview = new
                {
                    totalEvents,
                    totalPageViews,
                    uniqueVisitors,
                    uniqueSessions,
                    onlineNow
                },
                topPages = topPages.Select(x => new
                {
                    path = x.Path,
                    views = x.Views,
                    uniqueVisitors = x.UniqueVisitors,
                    lastSeenUtc = x.LastSeenUtc
                }),
                topCountries = topCountries.Select(x => new
                {
                    countryCode = x.CountryCode,
                    countryName = x.CountryName,
                    events = x.Events,
                    uniqueVisitors = x.UniqueVisitors,
                    lastSeenUtc = x.LastSeenUtc
                }),
                eventTypes = eventTypes.Select(x => new
                {
                    eventType = x.EventType,
                    count = x.Count
                }),
                daily = daily.Select(x => new
                {
                    dayUtc = x.DayUtc,
                    pageViews = x.PageViews,
                    sessions = x.Sessions,
                    uniqueVisitors = x.UniqueVisitors
                }),
                recentEvents = recent.Select(x => new
                {
                    eventType = x.EventType,
                    path = x.Path,
                    userRole = x.UserRole,
                    username = x.Username,
                    countryCode = x.CountryCode,
                    countryName = x.CountryName,
                    createdAtUtc = x.CreatedAtUtc
                })
            };
        }

        private async Task<AdminTrackingHealthStatus> GetTrackingHealthAsync()
        {
            var statusUrl =
                _configuration["Tracking:StatusUrl"] ??
                Environment.GetEnvironmentVariable("TRACKING_STATUS_URL");
            var trackingSecret =
                _configuration["Tracking:SharedSecret"] ??
                Environment.GetEnvironmentVariable("TRACKING_SHARED_SECRET");

            if (string.IsNullOrWhiteSpace(statusUrl))
            {
                return new AdminTrackingHealthStatus
                {
                    IsHealthy = false,
                    State = "misconfigured",
                    MessageKey = "admin.tracking_status_missing_status_url"
                };
            }

            if (string.IsNullOrWhiteSpace(trackingSecret))
            {
                return new AdminTrackingHealthStatus
                {
                    IsHealthy = false,
                    State = "misconfigured",
                    MessageKey = "admin.tracking_status_missing_secret"
                };
            }

            try
            {
                var client = _httpClientFactory.CreateClient();
                using var request = new HttpRequestMessage(HttpMethod.Get, statusUrl);
                request.Headers.TryAddWithoutValidation("X-Tracking-Secret", trackingSecret);

                using var response = await client.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Tracking status probe failed with status {StatusCode}.", (int)response.StatusCode);
                    return new AdminTrackingHealthStatus
                    {
                        IsHealthy = false,
                        State = "unreachable",
                        MessageKey = "admin.tracking_status_unreachable"
                    };
                }

                var payload = await response.Content.ReadFromJsonAsync<TrackingStatusResponse>();
                if (payload == null)
                {
                    return new AdminTrackingHealthStatus
                    {
                        IsHealthy = false,
                        State = "unknown",
                        MessageKey = "admin.tracking_status_unknown"
                    };
                }

                if (!payload.ForwardUrlConfigured)
                {
                    return BuildHealth("warning", "admin.tracking_status_missing_forward_url", payload);
                }

                if (!payload.SharedSecretConfigured)
                {
                    return BuildHealth("warning", "admin.tracking_status_remote_secret_missing", payload);
                }

                if (string.Equals(payload.State, "healthy", StringComparison.OrdinalIgnoreCase))
                {
                    return BuildHealth("healthy", "admin.tracking_status_healthy", payload, true);
                }

                return BuildHealth(payload.State ?? "warning", MapFailureReasonToMessageKey(payload.LastFailureReason), payload);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Tracking status probe failed.");
                return new AdminTrackingHealthStatus
                {
                    IsHealthy = false,
                    State = "unreachable",
                    MessageKey = "admin.tracking_status_unreachable"
                };
            }
        }

        private static AdminTrackingHealthStatus BuildHealth(string state, string messageKey, TrackingStatusResponse payload, bool isHealthy = false)
        {
            return new AdminTrackingHealthStatus
            {
                IsHealthy = isHealthy,
                State = state,
                MessageKey = messageKey,
                LastAttemptUtc = payload.LastAttemptUtc,
                LastSuccessUtc = payload.LastSuccessUtc,
                ConsecutiveFailures = payload.ConsecutiveFailures
            };
        }

        private static string MapFailureReasonToMessageKey(string? lastFailureReason)
        {
            return lastFailureReason switch
            {
                "forward_url_not_configured" => "admin.tracking_status_missing_forward_url",
                "shared_secret_not_configured" => "admin.tracking_status_remote_secret_missing",
                _ => "admin.tracking_status_unreachable"
            };
        }

        private sealed class TrackingStatusResponse
        {
            public string? State { get; set; }
            public bool ForwardUrlConfigured { get; set; }
            public bool SharedSecretConfigured { get; set; }
            public DateTime? LastAttemptUtc { get; set; }
            public DateTime? LastSuccessUtc { get; set; }
            public int ConsecutiveFailures { get; set; }
            public string? LastFailureReason { get; set; }
        }

        private static string NormalizeNickname(string nickname)
        {
            var tokens = nickname.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", tokens).ToLowerInvariant();
        }

        private static long CalculateOverlapSeconds(StreamSession session, DateTime fromUtc, DateTime toUtc, DateTime nowUtc)
        {
            if (!session.StartDatetime.HasValue)
            {
                return 0;
            }

            var startUtc = session.StartDatetime.Value;
            var endUtc = session.EndDatetime ?? nowUtc;

            var effectiveStart = startUtc > fromUtc ? startUtc : fromUtc;
            var effectiveEnd = endUtc < toUtc ? endUtc : toUtc;

            if (effectiveEnd <= effectiveStart)
            {
                return 0;
            }

            var seconds = (long)Math.Floor((effectiveEnd - effectiveStart).TotalSeconds);
            return Math.Max(0, seconds);
        }

        private static DateTime GetOverlapStartUtc(StreamSession session, DateTime fromUtc)
        {
            var startUtc = session.StartDatetime ?? fromUtc;
            return startUtc > fromUtc ? startUtc : fromUtc;
        }

        private static DateTime GetOverlapEndUtc(StreamSession session, DateTime toUtc, DateTime nowUtc)
        {
            var endUtc = session.EndDatetime ?? nowUtc;
            return endUtc < toUtc ? endUtc : toUtc;
        }

        private static StreamerHourlyRate? GetCurrentRateAt(IReadOnlyList<StreamerHourlyRate> ratesDescByEffectiveFrom, DateTime atUtc)
        {
            if (ratesDescByEffectiveFrom == null || ratesDescByEffectiveFrom.Count == 0)
            {
                return null;
            }

            foreach (var r in ratesDescByEffectiveFrom)
            {
                if (r.EffectiveFromUtc <= atUtc)
                {
                    return r;
                }
            }

            return null;
        }

        private static (decimal pay, bool hasRate) CalculatePayForInterval(DateTime startUtc, DateTime endUtc, IReadOnlyList<StreamerHourlyRate> ratesAscByEffectiveFrom)
        {
            if (endUtc <= startUtc)
            {
                return (0m, false);
            }

            if (ratesAscByEffectiveFrom == null || ratesAscByEffectiveFrom.Count == 0)
            {
                return (0m, false);
            }

            var currentRate = FindCurrentRateAtAsc(ratesAscByEffectiveFrom, startUtc);
            var hasRate = currentRate != null;
            decimal pay = 0m;

            for (var i = 0; i < ratesAscByEffectiveFrom.Count; i++)
            {
                var change = ratesAscByEffectiveFrom[i];
                if (change.EffectiveFromUtc <= startUtc)
                {
                    continue;
                }

                if (change.EffectiveFromUtc >= endUtc)
                {
                    break;
                }

                if (currentRate != null)
                {
                    var segEnd = change.EffectiveFromUtc;
                    pay += CalculatePaySegment(startUtc, segEnd, currentRate.RatePerHour);
                }

                startUtc = change.EffectiveFromUtc;
                currentRate = change;
                hasRate = true;
            }

            if (currentRate != null)
            {
                pay += CalculatePaySegment(startUtc, endUtc, currentRate.RatePerHour);
            }

            return (pay, hasRate);
        }

        private static StreamerHourlyRate? FindCurrentRateAtAsc(IReadOnlyList<StreamerHourlyRate> ratesAscByEffectiveFrom, DateTime atUtc)
        {
            StreamerHourlyRate? current = null;
            for (var i = 0; i < ratesAscByEffectiveFrom.Count; i++)
            {
                var r = ratesAscByEffectiveFrom[i];
                if (r.EffectiveFromUtc <= atUtc)
                {
                    current = r;
                    continue;
                }
                break;
            }
            return current;
        }

        private static decimal CalculatePaySegment(DateTime startUtc, DateTime endUtc, decimal ratePerHour)
        {
            var seconds = (decimal)(endUtc - startUtc).TotalSeconds;
            if (seconds <= 0m)
            {
                return 0m;
            }

            return seconds / 3600m * ratePerHour;
        }
    }
}

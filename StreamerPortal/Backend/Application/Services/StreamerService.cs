using Application.Interfaces;
using Application.Models;
using Domain.Entities;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services
{
    public class StreamerService : IStreamerService
    {
        private readonly IStreamSessionRepository _streamSessionRepository;
        private readonly IUserRepository _userRepository;
        private readonly string _pushDomain;
        private readonly string _playDomain;
        private readonly HttpClient _httpClient;
        private readonly string _mainAppApiUrl;

        public StreamerService(IStreamSessionRepository streamSessionRepository, IUserRepository userRepository, IConfiguration configuration, HttpClient? httpClient = null)
        {
            _streamSessionRepository = streamSessionRepository;
            _userRepository = userRepository;
            _httpClient = httpClient ?? new HttpClient();
            
            var srsConfig = configuration.GetSection("Srs");
            _pushDomain = srsConfig["RtmpHost"] ?? "localhost";
            _playDomain = srsConfig["HttpHost"] ?? "localhost";
            var port = srsConfig["HttpPort"] ?? "8080";
            _playDomain = $"{_playDomain}:{port}";
            
            _mainAppApiUrl = configuration["MainAppApi:Url"] ?? "http://localhost:5000";
        }

        public async Task<object> GetMyProfileAsync(string userId)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                throw new InvalidOperationException("User not found.");
            }

            var hasAvatar = user.AvatarData != null && user.AvatarData.Length > 0 && !string.IsNullOrWhiteSpace(user.AvatarContentType) && user.AvatarUpdatedAt.HasValue;

            return new
            {
                id = user.Id,
                username = user.Username,
                role = user.Role,
                name = user.Name,
                nickname = user.Nickname,
                birthday = user.Birthday,
                email = user.Email,
                profileComplete = user.ProfileComplete,
                avatarUpdatedAt = user.AvatarUpdatedAt,
                avatarUrl = hasAvatar && user.Id != null ? $"/api/users/{user.Id}/avatar?v={user.AvatarUpdatedAt!.Value.Ticks}" : null
            };
        }

        public async Task<object> UpdateMyProfileAsync(string userId, string name, string nickname, DateTime birthdayUtc, string email)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                throw new InvalidOperationException("User not found.");
            }

            if (string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(nickname) ||
                string.IsNullOrWhiteSpace(email))
            {
                throw new InvalidOperationException("Profile fields are required.");
            }

            var normalizedNickname = NormalizeNickname(nickname);
            var existing = await _userRepository.GetByNicknameNormalizedAsync(normalizedNickname);
            if (existing != null && existing.Id != userId)
            {
                throw new InvalidOperationException("Nickname already exists.");
            }

            var birthday = DateTime.SpecifyKind(birthdayUtc.Date, DateTimeKind.Utc);

            await _userRepository.UpdateProfileAsync(
                userId,
                name.Trim(),
                nickname.Trim(),
                normalizedNickname,
                birthday,
                email.Trim());

            var updated = await _userRepository.GetByIdAsync(userId);
            if (updated == null)
            {
                throw new InvalidOperationException("User not found.");
            }

            var hasAvatar = updated.AvatarData != null && updated.AvatarData.Length > 0 && !string.IsNullOrWhiteSpace(updated.AvatarContentType) && updated.AvatarUpdatedAt.HasValue;

            return new
            {
                id = updated.Id,
                username = updated.Username,
                role = updated.Role,
                name = updated.Name,
                nickname = updated.Nickname,
                birthday = updated.Birthday,
                email = updated.Email,
                profileComplete = updated.ProfileComplete,
                avatarUpdatedAt = updated.AvatarUpdatedAt,
                avatarUrl = hasAvatar && updated.Id != null ? $"/api/users/{updated.Id}/avatar?v={updated.AvatarUpdatedAt!.Value.Ticks}" : null
            };
        }

        public async Task<CreateLiveStreamResult> CreateLiveStreamAsync(string userId, string title, int? fixtureId = null, string? thumbnailBase64 = null)
        {
            if (string.IsNullOrWhiteSpace(_pushDomain) || string.IsNullOrWhiteSpace(_playDomain))
            {
                throw new InvalidOperationException("SRS config is missing. Please set Srs:RtmpHost, Srs:HttpHost, and Srs:HttpPort.");
            }

            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                throw new InvalidOperationException("User not found.");
            }

            if (!user.ProfileComplete)
            {
                throw new InvalidOperationException("Please complete your profile before creating a live room.");
            }

            // Validate fixture if provided
            byte[]? thumbnailData = null;
            string? thumbnailContentType = null;
            
            if (fixtureId.HasValue && fixtureId > 0)
            {
                await ValidateFixtureAsync(fixtureId.Value);
            }

            // Process thumbnail if provided
            if (!string.IsNullOrWhiteSpace(thumbnailBase64))
            {
                try
                {
                    // Convert base64 to binary
                    var base64Data = thumbnailBase64.Contains(",") ? thumbnailBase64.Split(",")[1] : thumbnailBase64;
                    thumbnailData = Convert.FromBase64String(base64Data);
                    
                    // Validate file size (max 5MB)
                    if (thumbnailData.Length > 5 * 1024 * 1024)
                    {
                        throw new InvalidOperationException("Thumbnail size must not exceed 5MB.");
                    }

                    // Simple content type detection
                    if (thumbnailData.Length > 3)
                    {
                        if (thumbnailData[0] == 0xFF && thumbnailData[1] == 0xD8 && thumbnailData[2] == 0xFF)
                        {
                            thumbnailContentType = "image/jpeg";
                        }
                        else if (thumbnailData[0] == 0x89 && thumbnailData[1] == 0x50 && thumbnailData[2] == 0x4E && thumbnailData[3] == 0x47)
                        {
                            thumbnailContentType = "image/png";
                        }
                        else
                        {
                            throw new InvalidOperationException("Invalid image format. Only JPEG and PNG are supported.");
                        }
                    }
                }
                catch (FormatException)
                {
                    throw new InvalidOperationException("Invalid thumbnail base64 encoding.");
                }
            }

            var normalizedTitle = NormalizeTitle(title);
            var exists = await _streamSessionRepository.ExistsByTitleNormalizedAsync(userId, normalizedTitle);
            if (exists)
            {
                throw new InvalidOperationException("Room title already exists.");
            }

            var streamName = $"stream_{userId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";

            // SRS does not require MD5 auth — simple URL
            var pushUrl = $"rtmp://{_pushDomain}/live/{streamName}";
            var streamKey = streamName;
            var playUrl = $"http://{_playDomain}/live/{streamName}.flv";

            var session = new StreamSession
            {
                StreamerId = userId,
                StreamerNickname = user.Nickname!,
                StreamerNicknameNormalized = user.NicknameNormalized ?? NormalizeNickname(user.Nickname!),
                Title = title,
                TitleNormalized = normalizedTitle,
                StreamName = streamName,
                PushUrl = pushUrl,
                PlayUrl = playUrl,
                Status = "new",
                CreatedAt = DateTime.UtcNow,
                FixtureId = fixtureId,
                ThumbnailData = thumbnailData,
                ThumbnailContentType = thumbnailContentType,
                ThumbnailUpdatedAt = thumbnailData != null ? DateTime.UtcNow : null
            };

            await _streamSessionRepository.CreateAsync(session);

            var server = $"rtmp://{_pushDomain}/live";

            return new CreateLiveStreamResult
            {
                Id = session.Id ?? string.Empty,
                Title = title,
                PushUrl = server,
                StreamKey = streamKey,
                PlayUrl = playUrl,
                Status = session.Status,
                GuideLines = new[]
                {
                    "Open OBS Studio → Settings → Stream.",
                    "Service: Custom",
                    $"Server: {server}",
                    $"Stream Key: {streamName}",
                    "Click Apply → Start Streaming.",
                    $"Watch link (FLV): {playUrl}"
                }
            };
        }


        public async Task<object> GetMySessionsAsync(string userId)
        {
            var sessions = await _streamSessionRepository.GetByStreamerAsync(userId, 50);
            var result = new List<object>();
            foreach (var s in sessions)
            {
                result.Add(new
                {
                    id = s.Id,
                    title = s.Title,
                    playUrl = s.PlayUrl,
                    status = s.Status,
                    startDatetime = s.StartDatetime,
                    endDatetime = s.EndDatetime,
                    createdAt = s.CreatedAt
                });
            }

            return result;
        }

        public async Task<bool> UpdateSessionThumbnailAsync(string userId, string sessionId, byte[] thumbnailData, string contentType)
        {
            var session = await _streamSessionRepository.GetByIdAsync(sessionId);
            if (session == null)
            {
                throw new InvalidOperationException("Session not found.");
            }

            if (session.StreamerId != userId)
            {
                throw new InvalidOperationException("Unauthorized to update this session.");
            }

            session.ThumbnailData = thumbnailData;
            session.ThumbnailContentType = contentType;
            session.ThumbnailUpdatedAt = DateTime.UtcNow;

            await _streamSessionRepository.UpdateAsync(session);
            return true;
        }

        private async Task ValidateFixtureAsync(int fixtureId)
        {
            try
            {
                var url = $"{_mainAppApiUrl}/api/v1/fixtures/{fixtureId}";
                var response = await _httpClient.GetAsync(url);
                
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"Fixture not found (ID: {fixtureId}).");
                }

                var content = await response.Content.ReadAsStringAsync();
                using var doc = System.Text.Json.JsonDocument.Parse(content);
                var root = doc.RootElement;

                // Check if fixture has a status property and if it's a valid status
                if (root.TryGetProperty("status", out var statusElement))
                {
                    var status = statusElement.GetString();
                    
                    // Allow only upcoming (NS) or live statuses
                    var validStatuses = new[] { "NS", "TBD", "LIVE", "1H", "2H", "HT", "ET", "BT", "P", "SUSP", "INT" };
                    if (!validStatuses.Contains(status))
                    {
                        throw new InvalidOperationException($"Fixture status '{status}' is not valid. Only upcoming or live matches are allowed.");
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                throw new InvalidOperationException($"Could not validate fixture with MainApp API: {ex.Message}");
            }
        }

        public async Task<List<object>> GetUpcomingFixturesAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var next24h = now.AddHours(24);
                var startDate = now.ToString("yyyy-MM-ddTHH:mm:ssZ");
                var endDate = next24h.ToString("yyyy-MM-ddTHH:mm:ssZ");

                var url = $"{_mainAppApiUrl}/api/v1/fixtures?startDate={Uri.EscapeDataString(startDate)}&endDate={Uri.EscapeDataString(endDate)}";
                var response = await _httpClient.GetAsync(url);

                if (!response.IsSuccessStatusCode)
                {
                    return new List<object>();
                }

                var content = await response.Content.ReadAsStringAsync();
                using var doc = System.Text.Json.JsonDocument.Parse(content);
                var root = doc.RootElement;

                var result = new List<object>();
                if (root.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var fixture in root.EnumerateArray())
                    {
                        result.Add(new
                        {
                            id = fixture.TryGetProperty("id", out var idProp) ? idProp.GetInt32() : 0,
                            date = fixture.TryGetProperty("date", out var dateProp) ? dateProp.GetString() : null,
                            status = fixture.TryGetProperty("status", out var statusProp) ? statusProp.GetString() : null,
                            homeTeam = fixture.TryGetProperty("homeTeam", out var htProp) ? new
                            {
                                id = htProp.TryGetProperty("id", out var htid) ? htid.GetInt32() : 0,
                                name = htProp.TryGetProperty("name", out var htname) ? htname.GetString() : null,
                                logo = htProp.TryGetProperty("logo", out var htlogo) ? htlogo.GetString() : null
                            } : null,
                            awayTeam = fixture.TryGetProperty("awayTeam", out var atProp) ? new
                            {
                                id = atProp.TryGetProperty("id", out var atid) ? atid.GetInt32() : 0,
                                name = atProp.TryGetProperty("name", out var atname) ? atname.GetString() : null,
                                logo = atProp.TryGetProperty("logo", out var atlogo) ? atlogo.GetString() : null
                            } : null,
                            league = fixture.TryGetProperty("league", out var lgProp) ? new
                            {
                                id = lgProp.TryGetProperty("id", out var lgid) ? lgid.GetInt32() : 0,
                                name = lgProp.TryGetProperty("name", out var lgname) ? lgname.GetString() : null
                            } : null
                        });
                    }
                }

                return result;
            }
            catch (HttpRequestException)
            {
                return new List<object>();
            }
        }

        private static string NormalizeNickname(string nickname)
        {
            var tokens = nickname.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", tokens).ToLowerInvariant();
        }

        private static string NormalizeTitle(string title)
        {
            var tokens = title.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", tokens).ToLowerInvariant();
        }
    }
}

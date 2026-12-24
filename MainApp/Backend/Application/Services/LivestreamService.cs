using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using Microsoft.Extensions.Configuration;

namespace MainApp.Application.Services
{
    public class LivestreamService
    {
        private readonly ILiveRoomRepository _liveRoomRepository;
        private readonly IStreamerPortalSessionRepository _streamerPortalSessionRepository;
        private readonly string _pushDomain;
        private readonly string _playDomain;

        public LivestreamService(
            ILiveRoomRepository liveRoomRepository,
            IStreamerPortalSessionRepository streamerPortalSessionRepository,
            IConfiguration configuration)
        {
            _liveRoomRepository = liveRoomRepository;
            _streamerPortalSessionRepository = streamerPortalSessionRepository;
            
            var srsConfig = configuration.GetSection("Srs");
            _pushDomain = srsConfig["RtmpHost"] ?? "localhost";
            _playDomain = srsConfig["HttpHost"] ?? "localhost";
            var port = srsConfig["HttpPort"] ?? "8080";
            _playDomain = $"{_playDomain}:{port}";
        }

        public async Task<LiveRoom> CreateRoomAsync(string streamerId, string title)
        {
            var streamName = $"stream_{streamerId}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";

            // SRS does not require MD5 auth — simple URL
            var pushUrl = $"rtmp://{_pushDomain}/live/{streamName}";
            var playUrl = $"http://{_playDomain}/live/{streamName}.flv";

            var room = new LiveRoom
            {
                Id = Guid.NewGuid().ToString(),
                StreamerId = streamerId,
                Title = title,
                PushUrl = pushUrl,
                PlayUrl = playUrl,
                Status = "Active"
            };

            await _liveRoomRepository.UpsertAsync(room);
            return room;
        }

        public async Task<IEnumerable<LiveRoom>> GetActiveRoomsAsync()
        {
            var sessions = await _streamerPortalSessionRepository.GetActiveAsync(100);
            var fromStreamerPortal = new List<LiveRoom>(sessions.Count);
            foreach (var s in sessions)
            {
                fromStreamerPortal.Add(new LiveRoom
                {
                    Id = s.Id,
                    StreamerId = s.StreamerId,
                    StreamerNickname = s.StreamerNickname,
                    Title = s.Title,
                    PushUrl = s.PushUrl,
                    PlayUrl = s.PlayUrl,
                    Status = "Active",
                    StartDatetime = s.StartDatetime
                });
            }

            return fromStreamerPortal;
        }

        public async Task<LiveRoom> GetRoomByIdAsync(string id)
        {
            var session = await _streamerPortalSessionRepository.GetByIdAsync(id);
            if (session != null)
            {
                return new LiveRoom
                {
                    Id = session.Id,
                    StreamerId = session.StreamerId,
                    StreamerNickname = session.StreamerNickname,
                    Title = session.Title,
                    PushUrl = session.PushUrl,
                    PlayUrl = session.PlayUrl,
                    Status = "Active",
                    StartDatetime = session.StartDatetime
                };
            }

            return await _liveRoomRepository.GetByIdAsync(id);
        }
    }
}

using System;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class LiveRoomCommentService
    {
        private readonly ILiveRoomCommentRepository _comments;

        public LiveRoomCommentService(ILiveRoomCommentRepository comments)
        {
            _comments = comments;
        }

        public async Task<CommentDto> CreateAsync(string roomId, ViewerUser user, string content)
        {
            if (string.IsNullOrWhiteSpace(roomId)) throw new ArgumentException("RoomId is required.");

            var trimmed = (content ?? string.Empty).Trim();
            if (trimmed.Length == 0) throw new ArgumentException("Content is required.");
            if (trimmed.Length > 500) throw new ArgumentException("Content is too long.");

            var comment = new LiveRoomComment
            {
                RoomId = roomId,
                UserId = user.Id,
                Username = user.Username,
                Name = user.Name,
                Content = trimmed,
                CreatedAtUtc = DateTime.UtcNow
            };

            await _comments.InsertAsync(comment);

            return new CommentDto
            {
                Id = comment.Id,
                RoomId = comment.RoomId,
                UserId = comment.UserId,
                Username = comment.Username,
                Name = comment.Name,
                Content = comment.Content,
                CreatedAtUtc = comment.CreatedAtUtc
            };
        }
    }
}


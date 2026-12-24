using System;

namespace MainApp.Application.DTOs
{
    public sealed class CommentDto
    {
        public string Id { get; set; } = string.Empty;
        public string RoomId { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }

    public sealed class SendCommentRequest
    {
        public string RoomId { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
    }
}


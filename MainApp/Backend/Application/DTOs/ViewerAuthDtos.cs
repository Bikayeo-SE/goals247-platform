namespace MainApp.Application.DTOs
{
    public sealed class RegisterViewerRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
    }

    public sealed class LoginViewerRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public sealed class ViewerUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public System.DateTime CreatedAtUtc { get; set; }
        public bool IsActive { get; set; }
        public System.DateTime? ActivatedAtUtc { get; set; }
    }

    public sealed class AuthViewerResult
    {
        public string Token { get; set; } = string.Empty;
        public ViewerUserDto User { get; set; } = new ViewerUserDto();
    }
}

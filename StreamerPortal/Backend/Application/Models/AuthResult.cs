namespace Application.Models
{
    public class AuthResult
    {
        public string Token { get; set; } = null!;
        public string Role { get; set; } = null!;
        public string Username { get; set; } = null!;
        public bool ProfileComplete { get; set; }
        public string? Nickname { get; set; }
    }
}

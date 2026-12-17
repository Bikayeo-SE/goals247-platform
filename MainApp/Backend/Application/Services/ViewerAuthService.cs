using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MainApp.Application.Services
{
    public class ViewerAuthService
    {
        private static readonly Regex UsernameRegex = new("^\\p{IsHan}{2,20}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex NameRegex = new("^\\p{IsHan}{2,30}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex PhoneRegex = new("^\\+?[0-9]{8,15}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly IViewerUserRepository _users;
        private readonly IConfiguration _configuration;

        public ViewerAuthService(IViewerUserRepository users, IConfiguration configuration)
        {
            _users = users;
            _configuration = configuration;
        }

        public async Task<AuthViewerResult> RegisterAsync(RegisterViewerRequest request)
        {
            var normalizedUsername = NormalizeUsername(request.Username);
            if (string.IsNullOrWhiteSpace(normalizedUsername)) throw new ArgumentException("username_required");
            if (!UsernameRegex.IsMatch(normalizedUsername)) throw new ArgumentException("username_invalid");
            if (string.IsNullOrWhiteSpace(request.Name)) throw new ArgumentException("name_required");
            if (!NameRegex.IsMatch(request.Name.Trim())) throw new ArgumentException("name_invalid");
            if (string.IsNullOrWhiteSpace(request.Password)) throw new ArgumentException("password_required");
            if (request.Password.Length < 6) throw new ArgumentException("password_too_short");

            var phone = NormalizePhone(request.PhoneNumber);
            if (!string.IsNullOrWhiteSpace(phone) && !PhoneRegex.IsMatch(phone)) throw new ArgumentException("phone_invalid");

            var existing = await _users.GetByNormalizedUsernameAsync(normalizedUsername);
            if (existing != null) throw new InvalidOperationException("username_exists");

            var user = new ViewerUser
            {
                Username = request.Username.Trim(),
                NormalizedUsername = normalizedUsername,
                Name = request.Name.Trim(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                PhoneNumber = string.IsNullOrWhiteSpace(phone) ? null : phone,
                CreatedAtUtc = DateTime.UtcNow,
                IsActive = true,
                ActivatedAtUtc = DateTime.UtcNow
            };

            await _users.CreateAsync(user);

            return BuildAuthResult(user);
        }

        public async Task<AuthViewerResult> LoginAsync(LoginViewerRequest request)
        {
            var normalizedUsername = NormalizeUsername(request.Username);
            if (string.IsNullOrWhiteSpace(normalizedUsername)) throw new ArgumentException("username_required");
            if (!UsernameRegex.IsMatch(normalizedUsername)) throw new ArgumentException("username_invalid");
            if (string.IsNullOrWhiteSpace(request.Password)) throw new ArgumentException("password_required");

            var user = await _users.GetByNormalizedUsernameAsync(normalizedUsername);
            if (user == null) throw new UnauthorizedAccessException("invalid_credentials");

            var ok = BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash);
            if (!ok) throw new UnauthorizedAccessException("invalid_credentials");

            return BuildAuthResult(user);
        }

        public async Task<ViewerUserDto?> GetMeAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return null;
            var user = await _users.GetByIdAsync(userId);
            return user == null ? null : ToDto(user);
        }

        public static string NormalizeUsername(string username)
        {
            return string.IsNullOrWhiteSpace(username) ? string.Empty : username.Trim().ToLowerInvariant();
        }

        private static string NormalizePhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
            var trimmed = phone.Trim();
            var sb = new StringBuilder(trimmed.Length);
            for (var i = 0; i < trimmed.Length; i++)
            {
                var c = trimmed[i];
                if (char.IsDigit(c)) sb.Append(c);
                else if (c == '+' && sb.Length == 0) sb.Append(c);
            }
            return sb.ToString();
        }

        private AuthViewerResult BuildAuthResult(ViewerUser user)
        {
            var token = GenerateJwt(user);
            return new AuthViewerResult
            {
                Token = token,
                User = ToDto(user)
            };
        }

        private ViewerUserDto ToDto(ViewerUser user)
        {
            return new ViewerUserDto
            {
                Id = user.Id,
                Username = user.Username,
                Name = user.Name,
                PhoneNumber = user.PhoneNumber,
                CreatedAtUtc = user.CreatedAtUtc,
                IsActive = user.IsActive,
                ActivatedAtUtc = user.ActivatedAtUtc
            };
        }

        private string GenerateJwt(ViewerUser user)
        {
            var secret = _configuration["Auth:Jwt:Secret"];
            if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("Auth:Jwt:Secret missing");
            if (Encoding.UTF8.GetByteCount(secret) < 32) throw new InvalidOperationException("Auth:Jwt:Secret must be at least 32 bytes.");

            var issuer = _configuration["Auth:Jwt:Issuer"] ?? "MainApp";
            var audience = _configuration["Auth:Jwt:Audience"] ?? "MainApp";
            var expMinutesStr = _configuration["Auth:Jwt:ExpiresMinutes"];
            var expMinutes = int.TryParse(expMinutesStr, out var parsed) ? parsed : 60 * 24 * 7;

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim("displayName", user.Name)
            };

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(expMinutes),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}

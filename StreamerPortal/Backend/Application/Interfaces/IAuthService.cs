using System.Threading.Tasks;
using Application.Models;

namespace Application.Interfaces
{
    public interface IAuthService
    {
        Task<AuthResult?> LoginAsync(string username, string password);
    }
}

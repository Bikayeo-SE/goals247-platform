using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class VenueService
    {
        private readonly IVenueRepository _venueRepository;

        public VenueService(IVenueRepository venueRepository)
        {
            _venueRepository = venueRepository;
        }

        public async Task<Venue> GetByIdAsync(int id)
        {
            return await _venueRepository.GetByIdAsync(id);
        }
    }
}

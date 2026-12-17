using System.Threading.Tasks;
using MainApp.Domain.Entities;

namespace MainApp.Application.Interfaces
{
    public interface IWorkerErrorLogRepository
    {
        Task InsertAsync(WorkerErrorLog log);
    }
}

using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public interface IStorageValidationPipeline
    {
        Task<StorageValidationResult> ValidateAsync(StorageContext context);
    }
}

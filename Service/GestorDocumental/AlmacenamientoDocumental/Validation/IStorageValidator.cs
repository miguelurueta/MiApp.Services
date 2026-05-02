using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public interface IStorageValidator
    {
        int Order { get; }
        Task ValidateAsync(StorageContext context, List<StorageError> errors);
    }
}

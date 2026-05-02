using System.Collections.Generic;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public abstract class BaseStorageValidator : IStorageValidator
    {
        public abstract int Order { get; }

        public abstract System.Threading.Tasks.Task ValidateAsync(StorageContext context, List<StorageError> errors);

        protected static void AddError(List<StorageError> errors, string code, string message)
        {
            errors.Add(new StorageError
            {
                Code = code,
                Message = message,
                Phase = StoragePhase.Validation
            });
        }
    }
}

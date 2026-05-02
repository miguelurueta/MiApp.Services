using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class RequestStructureValidator : BaseStorageValidator
    {
        public override int Order => 10;

        public override Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context == null)
            {
                AddError(errors, "CTX_REQUIRED", "StorageContext requerido");
                return Task.CompletedTask;
            }

            if (context.Command == null)
            {
                AddError(errors, "COMMAND_REQUIRED", "Command requerido");
            }

            return Task.CompletedTask;
        }
    }
}

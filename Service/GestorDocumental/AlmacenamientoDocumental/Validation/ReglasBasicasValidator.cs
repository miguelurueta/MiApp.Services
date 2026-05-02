using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class ReglasBasicasValidator : BaseStorageValidator
    {
        public override int Order => 50;

        public override Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (string.IsNullOrWhiteSpace(context.NombreGabinete))
            {
                AddError(errors, "NOMBRE_GABINETE_REQUIRED", "NombreGabinete requerido");
            }

            if (string.IsNullOrWhiteSpace(context.RutaTemporalId))
            {
                AddError(errors, "RUTA_TEMP_REQUIRED", "RutaTemporalId requerido");
            }

            if (string.IsNullOrWhiteSpace(context.NombreDocumento))
            {
                AddError(errors, "NOMBRE_DOCUMENTO_REQUIRED", "NombreDocumento requerido");
            }

            return Task.CompletedTask;
        }
    }
}

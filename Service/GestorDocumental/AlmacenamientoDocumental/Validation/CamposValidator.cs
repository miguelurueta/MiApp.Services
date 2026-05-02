using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class CamposValidator : BaseStorageValidator
    {
        public override int Order => 30;

        public override Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            var campos = context.Command?.CamposIndexacion;
            if (campos == null)
            {
                return Task.CompletedTask;
            }

            if (campos.Any(c => string.IsNullOrWhiteSpace(c.NombreCampo)))
            {
                AddError(errors, "CAMPO_NOMBRE_REQUIRED", "Todos los campos deben tener nombre");
            }

            return Task.CompletedTask;
        }
    }
}

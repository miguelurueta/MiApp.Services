using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class DocumentoValidator : BaseStorageValidator
    {
        public override int Order => 20;

        public override Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            var documentos = context.Command?.Documentos;
            if (documentos == null || documentos.Count == 0)
            {
                AddError(errors, "DOC_REQUIRED", "Debe existir al menos un documento");
                return Task.CompletedTask;
            }

            if (documentos.Any(d => string.IsNullOrWhiteSpace(d.ArchivoTemporalId)))
            {
                AddError(errors, "DOC_TEMP_ID_REQUIRED", "Cada documento debe tener ArchivoTemporalId");
            }

            return Task.CompletedTask;
        }
    }
}

using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public interface IStorageRequiredFieldsValidator
    {
        void Validate(
            List<GabineteFieldMetadata> metadata,
            List<CampoIndexacionDto> camposEntrada,
            bool evaluarCamposObligatorios);
    }

    public sealed class StorageRequiredFieldsValidator : IStorageRequiredFieldsValidator
    {
        public void Validate(
            List<GabineteFieldMetadata> metadata,
            List<CampoIndexacionDto> camposEntrada,
            bool evaluarCamposObligatorios)
        {
            if (metadata == null)
            {
                throw new InvalidOperationException("Metadata nula");
            }

            if (metadata.Count == 0)
            {
                throw new InvalidOperationException("No existe metadata para gabinete");
            }

            if (camposEntrada == null)
            {
                throw new InvalidOperationException("Campos entrada nulos");
            }

            if (metadata.Count != camposEntrada.Count)
            {
                throw new InvalidOperationException("Cantidad de campos no coincide con metadata");
            }

            for (var i = 0; i < metadata.Count; i++)
            {
                var meta = metadata[i];
                var input = camposEntrada[i];

                if (!string.Equals(meta.FieldName, input.NombreCampo, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Desalineación campo: {meta.FieldName}");
                }

                if (evaluarCamposObligatorios && meta.IsRequired && string.IsNullOrWhiteSpace(input.Valor))
                {
                    throw new InvalidOperationException($"Campo obligatorio vacío: {meta.FieldName}");
                }
            }
        }
    }
}

using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta
{
    public interface IStorageAnexoRespuestaMutationReportBuilder
    {
        StorageAnexoRespuestaMutationReport Build(
            string? requestId,
            long idRespuestaRadicado,
            long idAlmacen,
            string? nombreGabinete,
            string? nombreArchivo,
            int rowsAffected,
            bool anexoRespuestaCreated,
            bool rollbackExecuted,
            bool duplicateDetected,
            string mutationStep,
            long durationMs);
    }

    public sealed class StorageAnexoRespuestaMutationReportBuilder : IStorageAnexoRespuestaMutationReportBuilder
    {
        public StorageAnexoRespuestaMutationReport Build(
            string? requestId,
            long idRespuestaRadicado,
            long idAlmacen,
            string? nombreGabinete,
            string? nombreArchivo,
            int rowsAffected,
            bool anexoRespuestaCreated,
            bool rollbackExecuted,
            bool duplicateDetected,
            string mutationStep,
            long durationMs)
        {
            return new StorageAnexoRespuestaMutationReport
            {
                RequestId = requestId?.Trim() ?? string.Empty,
                IdRespuestaRadicado = idRespuestaRadicado,
                IdAlmacen = idAlmacen,
                NombreGabinete = nombreGabinete?.Trim() ?? string.Empty,
                NombreArchivo = nombreArchivo?.Trim() ?? string.Empty,
                RowsAffected = rowsAffected,
                AnexoRespuestaCreated = anexoRespuestaCreated,
                RollbackExecuted = rollbackExecuted,
                DuplicateDetected = duplicateDetected,
                MutationStep = mutationStep.Trim(),
                DurationMs = durationMs < 0 ? 0 : durationMs
            };
        }
    }
}

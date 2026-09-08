using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta
{
    public interface IStorageAnexoRespuestaMutationReportBuilder
    {
        StorageAnexoRespuestaMutationReport Build(
            string? requestId,
            long? idAnexoRespuesta,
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
            long? idAnexoRespuesta,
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
                IdAnexoRespuesta = idAnexoRespuesta,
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

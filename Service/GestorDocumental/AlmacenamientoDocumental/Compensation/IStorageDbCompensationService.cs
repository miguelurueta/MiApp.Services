using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using System.Data;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Expediente;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Compensation
{
    public interface IStorageDbCompensationService
    {
        Task<StorageCompensationDbResult> ExecuteAsync(StorageCompensationDbPlan plan);
    }

    public sealed class StorageDbCompensationService : IStorageDbCompensationService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageDbCompensationRepository _repository;
        private readonly IExpedienteLegacyRepository _expedienteLegacyRepository;
        private readonly IUnidadConservacionLegacyRepository _unidadConservacionLegacyRepository;
        private readonly ILogger<StorageDbCompensationService> _logger;

        public StorageDbCompensationService(
            IDbConnectionFactory dbConnectionFactory,
            IStorageDbCompensationRepository repository,
            IExpedienteLegacyRepository expedienteLegacyRepository,
            IUnidadConservacionLegacyRepository unidadConservacionLegacyRepository,
            ILogger<StorageDbCompensationService> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _repository = repository;
            _expedienteLegacyRepository = expedienteLegacyRepository;
            _unidadConservacionLegacyRepository = unidadConservacionLegacyRepository;
            _logger = logger;
        }

        /// <summary>Ejecuta las reversiones del almacenamiento y registra los fallos con códigos controlados.</summary>
        /// <param name="plan">Acciones de reversión y solicitud que las originó.</param>
        /// <returns>Estado de la compensación, acciones aplicadas y diagnóstico controlado.</returns>
        public async Task<StorageCompensationDbResult> ExecuteAsync(StorageCompensationDbPlan plan)
        {
            ValidatePlan(plan);

            var stopwatch = Stopwatch.StartNew();
            var errors = new List<string>();

            var diskReverted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "DISK_USAGE_REVERT",
                () => RevertDiskUsageAsync(plan),
                errors);

            var expedienteReverted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "EXPEDIENTE_REVERT",
                () => RevertExpedienteFoliosAsync(plan),
                errors);

            var unidadReverted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "UNIDAD_REVERT",
                () => RevertUnidadFoliosAsync(plan),
                errors);

            var inventarioAnnulled = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "INVENTARIO_ANNUL",
                () => AnnulInventarioAsync(plan),
                errors);

            var indiceElectronicoDeleted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "INDICE_ELECTRONICO_DELETE",
                () => DeleteIndiceElectronicoAsync(plan),
                errors);

            var workflowLogDeleted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "WORKFLOW_LOG_DELETE",
                () => DeleteWorkflowLogAsync(plan),
                errors);

            var gabineteDeleted = await EjecutarPasoDeCompensacionAsync(
                plan.RequestId,
                "GABINETE_DELETE",
                () => DeleteGabineteAsync(plan),
                errors);

            var anyActionApplied = diskReverted
                                 || expedienteReverted
                                 || unidadReverted
                                 || inventarioAnnulled
                                 || indiceElectronicoDeleted
                                 || workflowLogDeleted
                                 || gabineteDeleted;

            var estado = errors.Count == 0
                ? StorageCompensationDbStatus.Ok
                : anyActionApplied
                    ? StorageCompensationDbStatus.Partial
                    : StorageCompensationDbStatus.Failed;

            stopwatch.Stop();

            var provisionalResult = new StorageCompensationDbResult
            {
                Estado = estado,
                DiskUsageReverted = diskReverted,
                GabineteDeleted = gabineteDeleted,
                InventarioAnnulled = inventarioAnnulled,
                IndiceElectronicoDeleted = indiceElectronicoDeleted,
                ExpedienteReverted = expedienteReverted,
                UnidadReverted = unidadReverted,
                WorkflowLogDeleted = workflowLogDeleted,
                AuditWritten = false,
                ErrorMessage = errors.Count == 0 ? string.Empty : string.Join(" | ", errors),
                DuracionMs = stopwatch.ElapsedMilliseconds
            };

            var auditWritten = await RegistrarAuditoriaDeCompensacionAsync(plan, provisionalResult);
            var finalResult = new StorageCompensationDbResult
            {
                Estado = provisionalResult.Estado,
                DiskUsageReverted = provisionalResult.DiskUsageReverted,
                GabineteDeleted = provisionalResult.GabineteDeleted,
                InventarioAnnulled = provisionalResult.InventarioAnnulled,
                IndiceElectronicoDeleted = provisionalResult.IndiceElectronicoDeleted,
                ExpedienteReverted = provisionalResult.ExpedienteReverted,
                UnidadReverted = provisionalResult.UnidadReverted,
                WorkflowLogDeleted = provisionalResult.WorkflowLogDeleted,
                AuditWritten = auditWritten,
                ErrorMessage = provisionalResult.ErrorMessage,
                DuracionMs = provisionalResult.DuracionMs
            };

            _logger.LogWarning(
                "compensacion db finalizada requestId={RequestId} idAlmacen={IdAlmacen} estado={Estado} auditWritten={AuditWritten} duracionMs={DuracionMs}",
                plan.RequestId,
                plan.IdAlmacen,
                finalResult.Estado.ToString().ToUpperInvariant(),
                finalResult.AuditWritten,
                finalResult.DuracionMs);

            return finalResult;
        }

        private async Task<bool> RevertDiskUsageAsync(StorageCompensationDbPlan plan)
        {
            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    return await _repository.RevertDiskUsageAsync(plan, connection, transaction);
                });
        }

        private async Task<bool> DeleteGabineteAsync(StorageCompensationDbPlan plan)
        {
            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    return await _repository.DeleteGabineteRecordAsync(
                        plan.NombreGabinete,
                        plan.IdAlmacen,
                        connection,
                        transaction);
                });
        }

        private async Task<bool> AnnulInventarioAsync(StorageCompensationDbPlan plan)
        {
            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    return await _repository.AnnulInventarioAsync(
                        plan.IdRegistroProduccionDocumental,
                        connection,
                        transaction);
                });
        }

        private async Task<bool> DeleteWorkflowLogAsync(StorageCompensationDbPlan plan)
        {
            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    return await _repository.DeleteWorkflowLogAsync(
                        plan.IdAlmacen,
                        plan.WorkflowLogInserted,
                        connection,
                        transaction);
                });
        }

        private async Task<bool> DeleteIndiceElectronicoAsync(StorageCompensationDbPlan plan)
        {
            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    return await _repository.DeleteIndiceElectronicoAsync(
                        plan.IdRegistroProduccionDocumental,
                        connection,
                        transaction);
                });
        }

        private async Task<bool> RevertExpedienteFoliosAsync(StorageCompensationDbPlan plan)
        {
            if (plan.ExpedienteUnidadResult == null || !plan.ExpedienteUnidadResult.Ejecutado)
            {
                return false;
            }

            if (!plan.ExpedienteUnidadResult.TieneExpediente || !plan.IdExpediente.HasValue || plan.IdExpediente.Value <= 0)
            {
                return false;
            }

            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    var current = await _expedienteLegacyRepository.LockByIdAsync(
                        plan.IdExpediente.Value,
                        connection,
                        transaction);

                    if (current == null)
                    {
                        return false;
                    }

                    var folios = ResolveFolios(plan);
                    var nuevoTotal = Math.Max(0, current.NumeroElectronicoContenido - folios);

                    var rows = await _expedienteLegacyRepository.UpdateFoliosElectronicosAsync(
                        current.IdExpediente,
                        current.NumeroElectronicoContenido,
                        nuevoTotal,
                        connection,
                        transaction);

                    return rows == 1;
                });
        }

        private async Task<bool> RevertUnidadFoliosAsync(StorageCompensationDbPlan plan)
        {
            if (plan.ExpedienteUnidadResult == null || !plan.ExpedienteUnidadResult.Ejecutado)
            {
                return false;
            }

            if (!plan.ExpedienteUnidadResult.TieneUnidadConservacion || !plan.IdUnidadConservacion.HasValue || plan.IdUnidadConservacion.Value <= 0)
            {
                return false;
            }

            return await ExecuteInTransactionAsync(
                plan.DefaultDbAlias,
                async (connection, transaction) =>
                {
                    var current = await _unidadConservacionLegacyRepository.LockByIdAsync(
                        plan.IdUnidadConservacion.Value,
                        connection,
                        transaction);

                    if (current == null)
                    {
                        return false;
                    }

                    var folios = ResolveFolios(plan);
                    var tipo = plan.ExpedienteUnidadResult.UnidadConservaTipo;

                    if (tipo == UnidadConservaTipoEnum.Digitalizado)
                    {
                        var nuevoTotalDigitalizado = Math.Max(0, current.NumeroDigitalizadoContenido - folios);
                        var rowsDigital = await _unidadConservacionLegacyRepository.UpdateFoliosDigitalizadosAsync(
                            current.IdUnidadConservacion,
                            current.NumeroDigitalizadoContenido,
                            nuevoTotalDigitalizado,
                            connection,
                            transaction);
                        return rowsDigital == 1;
                    }

                    if (tipo == UnidadConservaTipoEnum.Electronico)
                    {
                        var nuevoTotalElectronico = Math.Max(0, current.NumeroElectronicoContenido - folios);
                        var rowsElectronico = await _unidadConservacionLegacyRepository.UpdateFoliosElectronicosAsync(
                            current.IdUnidadConservacion,
                            current.NumeroElectronicoContenido,
                            nuevoTotalElectronico,
                            connection,
                            transaction);
                        return rowsElectronico == 1;
                    }

                    return false;
                });
        }

        /// <summary>Intenta guardar el resultado de compensación y correlaciona cualquier fallo de auditoría.</summary>
        /// <param name="plan">Identificadores de la reversión y solicitud.</param>
        /// <param name="result">Resultado controlado de los pasos de compensación.</param>
        /// <returns>True cuando se registró la auditoría.</returns>
        private async Task<bool> RegistrarAuditoriaDeCompensacionAsync(StorageCompensationDbPlan plan, StorageCompensationDbResult result)
        {
            var reloj = Stopwatch.StartNew();
            try
            {
                return await ExecuteInTransactionAsync(
                    plan.DefaultDbAlias,
                    async (connection, transaction) =>
                    {
                        return await _repository.WriteAuditAsync(plan, result, connection, transaction);
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Compensacion DB requestId={RequestId} stage={Stage} operation=CompensateStorage errorCode={ErrorCode} metaStatus=error durationMs={DurationMs}",
                    plan.RequestId,
                    "audit",
                    StorageErrorResponseFactory.KnownCause(ex).Code ?? "AUDIT_FAILED",
                    reloj.ElapsedMilliseconds);
                return false;
            }
        }

        /// <summary>Ejecuta un paso de reversión y conserva únicamente su diagnóstico controlado en auditoría y logs.</summary>
        /// <param name="requestId">Identificador de la solicitud original.</param>
        /// <param name="stepName">Código estable del paso de reversión.</param>
        /// <param name="action">Acción que devuelve si aplicó una reversión.</param>
        /// <param name="errors">Colección de fallos controlados del plan.</param>
        /// <returns>True si el paso aplicó una reversión.</returns>
        private async Task<bool> EjecutarPasoDeCompensacionAsync(
            string requestId,
            string stepName,
            Func<Task<bool>> action,
            List<string> errors)
        {
            var reloj = Stopwatch.StartNew();
            try
            {
                var ok = await action();
                _logger.LogInformation(
                    "compensacion db step step={Step} applied={Applied}",
                    stepName,
                    ok);
                return ok;
            }
            catch (Exception ex)
            {
                var codigo = StorageErrorResponseFactory.KnownCause(ex).Code ?? "COMPENSATION_STEP_FAILED";
                errors.Add($"{stepName}:{codigo}");
                _logger.LogWarning(
                    "Compensacion DB requestId={RequestId} stage={Stage} operation=CompensateStorage errorCode={ErrorCode} metaStatus=error durationMs={DurationMs}",
                    requestId,
                    stepName,
                    codigo,
                    reloj.ElapsedMilliseconds);
                return false;
            }
        }

        private async Task<bool> ExecuteInTransactionAsync(
            string alias,
            Func<IDbConnection, IDbTransaction, Task<bool>> action)
        {
            using var connection = await _dbConnectionFactory.GetOpenConnectionAsync(alias);
            if (connection.State != ConnectionState.Open)
            {
                throw new StorageTransactionException("No se pudo abrir conexión para compensación DB");
            }

            using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                var ok = await action(connection, transaction);
                transaction.Commit();
                return ok;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        private static void ValidatePlan(StorageCompensationDbPlan plan)
        {
            if (plan == null)
            {
                throw new StorageTransactionException("StorageCompensationDbPlan requerido");
            }

            if (string.IsNullOrWhiteSpace(plan.RequestId))
            {
                throw new StorageTransactionException("RequestId requerido para compensación DB");
            }

            if (string.IsNullOrWhiteSpace(plan.DefaultDbAlias))
            {
                throw new StorageTransactionException("DefaultDbAlias requerido para compensación DB");
            }

            if (string.IsNullOrWhiteSpace(plan.NombreGabinete))
            {
                throw new StorageTransactionException("NombreGabinete requerido para compensación DB");
            }

            if (plan.IdAlmacen <= 0)
            {
                throw new StorageTransactionException("IdAlmacen inválido para compensación DB");
            }

            if (plan.Disco <= 0)
            {
                throw new StorageTransactionException("Disco inválido para compensación DB");
            }

            if (plan.NumeroPaginasDocumento <= 0)
            {
                throw new StorageTransactionException("NumeroPaginasDocumento inválido para compensación DB");
            }
        }

        private static int ResolveFolios(StorageCompensationDbPlan plan)
        {
            if (plan.ExpedienteUnidadResult != null && plan.ExpedienteUnidadResult.NumeroFolios > 0)
            {
                return plan.ExpedienteUnidadResult.NumeroFolios;
            }

            return plan.NumeroPaginasDocumento;
        }
    }
}

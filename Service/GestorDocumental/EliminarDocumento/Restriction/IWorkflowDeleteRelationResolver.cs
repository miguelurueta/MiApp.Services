using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction
{
    public interface IWorkflowDeleteRelationResolver
    {
        Task<WorkflowDeleteRelationState> ResolveAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteLookupModel? latestLog,
            CancellationToken cancellationToken = default);
    }

    public sealed class WorkflowDeleteRelationResolver : IWorkflowDeleteRelationResolver
    {
        private readonly IWorkflowDeleteRelationRepository _repository;
        private readonly ILogger<WorkflowDeleteRelationResolver> _logger;

        public WorkflowDeleteRelationResolver(
            IWorkflowDeleteRelationRepository repository,
            ILogger<WorkflowDeleteRelationResolver> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<WorkflowDeleteRelationState> ResolveAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteLookupModel? latestLog,
            CancellationToken cancellationToken = default)
        {
            if (context == null)
            {
                return WorkflowDeleteRelationState.RuntimeInvalid(0, 0, "Context workflow requerido");
            }

            var idTareaWorkflow = latestLog?.IdTareaWorkflow ?? 0;
            var idRutaWorkflow = latestLog?.IdRutaWorkflow ?? 0;

            try
            {
                if (idTareaWorkflow > 0 && string.IsNullOrWhiteSpace(context.WorkflowDbAlias))
                {
                    return WorkflowDeleteRelationState.RuntimeInvalid(
                        idTareaWorkflow,
                        idRutaWorkflow,
                        "Claim defaulaliaswf requerido para resolver relación workflow de eliminación");
                }

                var state = idTareaWorkflow > 0
                    ? await _repository.ResolveRelationAsync(
                        context.IdAlmacen,
                        context.NombreGabinete,
                        idTareaWorkflow,
                        idRutaWorkflow,
                        context.WorkflowDbAlias,
                        context.DefaultDbAlias)
                    : WorkflowDeleteRelationState.NoTask();

                DeleteSourceModuleCatalog.TryNormalize(context.SourceModule, out var sourceModule);
                if (!state.IsPrincipalDocument ||
                    !state.HasReplacementCandidate ||
                    !string.Equals(sourceModule, DeleteSourceModuleCatalog.Workflow, StringComparison.OrdinalIgnoreCase))
                {
                    return state;
                }

                if (string.IsNullOrWhiteSpace(state.NombreRuta) || state.ReplacementDocumentId <= 0)
                {
                    return WorkflowDeleteRelationState.RuntimeInvalid(
                        idTareaWorkflow,
                        idRutaWorkflow,
                        "Relacion workflow inconsistente para actualizar documento sustituto");
                }

                var update = new WorkflowDeleteReplacementUpdate
                {
                    NombreRuta = state.NombreRuta.Trim(),
                    WorkflowDbAlias = context.WorkflowDbAlias.Trim(),
                    IdTareaWorkflow = state.IdTareaWorkflow,
                    CurrentDocumentId = context.IdAlmacen,
                    ReplacementDocumentId = state.ReplacementDocumentId
                };

                return new WorkflowDeleteRelationState
                {
                    HasWorkflowTaskHint = state.HasWorkflowTaskHint,
                    HasRelationRow = state.HasRelationRow,
                    IdTareaWorkflow = state.IdTareaWorkflow,
                    IdRutaWorkflow = state.IdRutaWorkflow,
                    NombreRuta = state.NombreRuta,
                    Radicado = state.Radicado,
                    IdImagen = state.IdImagen,
                    IdGabinete = state.IdGabinete,
                    IsPrincipalDocument = state.IsPrincipalDocument,
                    HasReplacementCandidate = state.HasReplacementCandidate,
                    ReplacementDocumentId = state.ReplacementDocumentId,
                    RequiresReplacementUpdate = true,
                    ReplacementUpdate = update
                };
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Workflow delete relation runtime invalid requestId={RequestId} idAlmacen={IdAlmacen} idTareaWorkflow={IdTareaWorkflow} idRutaWorkflow={IdRutaWorkflow}",
                    context.RequestId,
                    context.IdAlmacen,
                    idTareaWorkflow,
                    idRutaWorkflow);

                return WorkflowDeleteRelationState.RuntimeInvalid(
                    idTareaWorkflow,
                    idRutaWorkflow,
                    ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Workflow delete relation resolve failed requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idTareaWorkflow={IdTareaWorkflow} idRutaWorkflow={IdRutaWorkflow}",
                    context.RequestId,
                    context.IdAlmacen,
                    context.NombreGabinete,
                    idTareaWorkflow,
                    idRutaWorkflow);

                return WorkflowDeleteRelationState.RuntimeInvalid(
                    idTareaWorkflow,
                    idRutaWorkflow,
                    "No fue posible resolver la relación workflow funcional para eliminación");
            }
        }
    }
}

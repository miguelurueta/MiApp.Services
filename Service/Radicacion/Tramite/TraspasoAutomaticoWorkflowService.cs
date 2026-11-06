using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Models.Models.Radicacion.TipoTramite;
using MiApp.Models.Models.Workflow.Flujo;
using MiApp.Models.Models.Workflow.Grupo;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Services.Service.Radicacion.Tramite.Errors;

namespace MiApp.Services.Service.Radicacion.Tramite;

public sealed partial class RegistrarRadicacionEntranteService
{
    /// <summary>Confirma automáticamente la continuidad de modalidad1 después del alta DA, sin crear un estado del módulo Radicación.</summary>
    /// <param name="alta">Alta ya confirmada con las identidades necesarias para recuperar un fallo parcial.</param>
    /// <param name="requestCanonico">Datos validados de la radicación.</param>
    /// <param name="tipoDocumento">Modalidad y políticas obtenidas del trámite backend.</param>
    /// <param name="plantilla">Tabla backend que contiene el radicado persistido.</param>
    /// <param name="preparacion">Ruta y mapeos Workflow validados antes del alta.</param>
    /// <param name="inicioFlujo">Nodo inicial registrado cuando aplica flujo.</param>
    /// <param name="propietario">Identidad Workflow validada del actor original.</param>
    /// <param name="grupo">Grupo y actividad inicial validados.</param>
    /// <param name="idRadicador">Radicador de la fila DA, diferente del propietario Workflow.</param>
    /// <param name="aliasDa">Alias DA del contexto autenticado.</param>
    /// <param name="fechaOperativa">Instante capturado para la operación de alta.</param>
    /// <returns>Alta con tarea confirmada o fallo explícito que conserva las identidades del documento ya registrado.</returns>
    private async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> ConfirmarContinuidadModalidadWorkflowAsync(
        AppResponses<RegistrarRadicacionEntranteResponseDto> alta, RegistrarRadicacionEntranteRequestDto requestCanonico,
        TipoDocEntrante tipoDocumento, SystemPlantillaRadicado plantilla, ValidaPreRegistroWorkflowResultDto preparacion,
        SolicitaDatosActividadInicioFlujo? inicioFlujo, UsuarioWorkflow propietario, GruposWorkflow grupo,
        int idRadicador, string aliasDa, DateTime fechaOperativa)
    {
        var diagnostico = new DatabaseOperationDiagnostics();
        var diagnosticoWorkflow = new DatabaseOperationDiagnostics();
        try
        {
            var repositorio = (ITraspasoAutomaticoWorkflowRadicacion)_raRadEstadosModuloRadicacionRepository!;
            var identidad = alta.data.ReturnRegistraRadicacion;
            var resultado = await repositorio.ConfirmarTraspasoAutomaticoWorkflowAsync(
                aliasDa, requestCanonico.IdPlantilla, identidad.IdRadicado, tipoDocumento.id_Tipo_Doc_Entrante,
                plantilla.Nombre_Plantilla_Radicado, identidad.ConsecutivoRadicado, idRadicador,
                preparacion.RutaWorkflow!.id_Ruta,
                async tareaEsperada =>
                {
                    var tarea = await RegistrarTareaWorkflowInternaAsync(requestCanonico, tipoDocumento, preparacion,
                        inicioFlujo, propietario, grupo, identidad.ConsecutivoRadicado, fechaOperativa, tareaEsperada, diagnosticoWorkflow);
                    diagnosticoWorkflow.ThrowIfFailed();
                    return tarea;
                }, diagnostico);
            diagnostico.ThrowIfFailed();
            if (!resultado.success || resultado.data?.idTareaWorkflow is not > 0)
            {
                diagnostico.Capture("confirmar-traspaso-modalidad-workflow", null);
                return CrearFalloTraspasoAutomaticoWorkflow(alta, diagnostico, diagnosticoWorkflow);
            }
            alta.data.MetadataOperativa["idTareaWorkflow"] = resultado.data.idTareaWorkflow;
            alta.data.MetadataOperativa["idRutaWorkflow"] = preparacion.RutaWorkflow.id_Ruta;
            alta.data.MetadataOperativa["traspasoWorkflowConfirmado"] = true;
            return alta;
        }
        catch (Exception causa)
        {
            diagnostico.Capture("confirmar-traspaso-modalidad-workflow", causa);
            return CrearFalloTraspasoAutomaticoWorkflow(alta, diagnostico, diagnosticoWorkflow);
        }
    }

    /// <summary>Publica un fallo parcial seguro conservando el alta confirmada y separando el error de logging de la causa principal.</summary>
    /// <param name="alta">Documento confirmado antes de intentar el traspaso; no debe volver a radicarse para recuperar el vínculo.</param>
    /// <param name="diagnostico">Causa y confirmación de la fase DA del traspaso.</param>
    /// <param name="diagnosticoWorkflow">Causa y confirmación de la transacción Workflow separada.</param>
    /// <returns>Fallo HTTP compatible con diagnóstico sanitizado e identidad del alta en data, sin excepciones crudas.</returns>
    private AppResponses<RegistrarRadicacionEntranteResponseDto> CrearFalloTraspasoAutomaticoWorkflow(
        AppResponses<RegistrarRadicacionEntranteResponseDto> alta, DatabaseOperationDiagnostics diagnostico, DatabaseOperationDiagnostics diagnosticoWorkflow)
    {
        var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
        var respuesta = ErroresAltaRadicacion.CrearFalloWorkflowRadicacion<RegistrarRadicacionEntranteResponseDto>(
            "confirmar-vinculo-radicacion", requestId, diagnostico);
        const string codigo = "RADICACION_TRASPASO_WORKFLOW_FALLIDO";
        const string mensaje = "El radicado quedó registrado, pero no fue posible confirmar su traspaso a Workflow. No vuelva a radicar para recuperar este vínculo.";
        respuesta.message = mensaje;
        respuesta.data = alta.data;
        respuesta.errors = [new AppError { Code = codigo, UserMessage = mensaje, Message = mensaje, Type = "Technical", Field = "traspasoWorkflow" }];
        var metadata = respuesta.meta!.Metadata!;
        metadata["Operation"] = "confirmar-traspaso-modalidad-workflow";
        if (diagnostico.CommitAttempted && !diagnostico.CommitConfirmed || diagnosticoWorkflow.CommitAttempted && !diagnosticoWorkflow.CommitConfirmed)
        {
            metadata["TechnicalCode"] = "RADICACION_TRASPASO_COMMIT_OUTCOME_UNKNOWN";
            metadata["TechnicalDetail"] = "No fue posible confirmar el resultado de una transacción del traspaso; compruebe el vínculo del radicado ya registrado antes de repetir esa fase.";
        }
        metadata["WorkflowCommitConfirmed"] = diagnosticoWorkflow.CommitConfirmed;
        try
        {
            _logger?.LogWarning("Radicacion traspaso RequestId={RequestId} Stage={Stage} Operation={Operation} ErrorCode={ErrorCode} MetaStatus={MetaStatus} DurationMs={DurationMs} UsuarioId={UsuarioId}",
                requestId, metadata["Stage"], metadata["Operation"], codigo, respuesta.meta.Status,
                _relojPreparacion.ElapsedMilliseconds, _currentUserService.UsuarioIdInt);
        }
        catch (Exception secundaria)
        {
            diagnostico.CaptureSecondary("log-traspaso-workflow", secundaria);
            if (_httpContextAccessor?.HttpContext is { } contexto) contexto.Items["TraspasoWorkflowLoggingFailure"] = secundaria;
        }
        return respuesta;
    }
}

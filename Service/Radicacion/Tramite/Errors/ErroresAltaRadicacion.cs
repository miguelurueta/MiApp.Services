using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Tramite.Errors;

/// <summary>Proyecta los fallos transaccionales del alta usando el diagnóstico controlado existente.</summary>
public static class ErroresAltaRadicacion
{
    /// <summary>Proyecta un fallo inesperado del registro con el clasificador existente y textos permitidos, sin serializar la excepción.</summary>
    /// <param name="mensaje">Mensaje funcional fijo de la frontera existente cuyo significado se conserva.</param>
    /// <param name="requestId">Correlación de la solicitud HTTP y el evento seguro.</param>
    /// <param name="causa">Excepción disponible para clasificación interna; su texto no se publica.</param>
    /// <returns>Fallo con código estable, mensaje funcional y diagnóstico controlado disponible en Production.</returns>
    public static AppResponses<T> CrearFalloInesperadoRegistro<T>(string mensaje, string requestId, Exception causa)
    {
        const string codigo = "RADICACION_REGISTRO_UNEXPECTED";
        var metadata = WorkflowTerminationDiagnostics.ToMetadata(WorkflowTerminationDiagnostics.FromException(causa));
        metadata["Stage"] = "execution";
        metadata["Operation"] = "registrar-entrante";
        return new AppResponses<T>
        {
            success = false, message = mensaje, data = default!,
            errors = [new AppError { Code = codigo, Message = mensaje, UserMessage = "No fue posible completar la operación de registro.", Type = "Exception", Field = "RegistrarRadicacionEntranteAsync" }],
            meta = new AppMeta { Status = "ERROR", RequestId = requestId, ResponseVersion = "1.0", Metadata = metadata }
        };
    }

    /// <summary>Proyecta un fallo de creación o confirmación Workflow conservando la causa interna disponible.</summary>
    /// <param name="operacion">Operación permitida de registro de tarea o confirmación del vínculo DA.</param>
    /// <param name="requestId">Identificador de la solicitud HTTP usado por el evento seguro.</param>
    /// <param name="diagnostico">Causa principal y limpieza capturadas dentro del límite transaccional correspondiente.</param>
    /// <returns>Respuesta fallida de Workflow con código funcional y detalle técnico sanitizado.</returns>
    public static AppResponses<T> CrearFalloWorkflowRadicacion<T>(string operacion,string requestId,DatabaseOperationDiagnostics diagnostico)
    {
        var vinculo=operacion=="confirmar-vinculo-radicacion";
        operacion=vinculo?operacion:"registrar-tarea-workflow";
        var codigo=vinculo?"RADICACION_VINCULO_WORKFLOW_FALLIDO":"RADICACION_REGISTRO_WORKFLOW_FALLIDO";
        var mensaje=vinculo?"No fue posible confirmar el vinculo de Radicacion con Workflow.":"No fue posible registrar la tarea Workflow de Radicacion.";
        var metadata=WorkflowTerminationDiagnostics.ToMetadata(WorkflowTerminationDiagnostics.FromException(
            new DatabaseOperationDiagnosticException(diagnostico),vinculo?WorkflowFailureOperation.BindResponse:WorkflowFailureOperation.CreateState));
        metadata["Stage"]="transaction";metadata["Operation"]=operacion;
        metadata["AltaRadicacionConfirmada"]=true;
        if(diagnostico.CommitAttempted)metadata["CommitConfirmed"]=diagnostico.CommitConfirmed;
        if(diagnostico.CommitAttempted&&!diagnostico.CommitConfirmed)
        {
            metadata["TechnicalCode"]="RADICACION_WORKFLOW_COMMIT_OUTCOME_UNKNOWN";
            metadata["TechnicalDetail"]="No fue posible confirmar el resultado de la transaccion Workflow; compruebe el estado antes de repetir la operacion.";
        }
        if(diagnostico.Secondary.Count>0)metadata["SecondaryErrors"]=diagnostico.Secondary.Select(c=>new Dictionary<string,object?>
        { ["Operation"]=c.Operation.StartsWith("rollback-",StringComparison.Ordinal)?"rollback-workflow-radicacion":"cleanup-workflow-radicacion",
          ["TechnicalCode"]="RADICACION_WORKFLOW_CLEANUP_FAILED",["TechnicalDetail"]="No fue posible confirmar la limpieza posterior al fallo principal." }).ToArray();
        return new AppResponses<T>{success=false,message=mensaje,data=default!,
            errors=[new AppError{Code=codigo,UserMessage=mensaje,Message=mensaje,Type="Technical",Field=operacion}],
            meta=new AppMeta{Status="ERROR",RequestId=requestId,ResponseVersion="1.0",Metadata=metadata}};
    }

    /// <summary>Informa la indisponibilidad del instante operativo sin exponer el texto devuelto por el proveedor de fecha.</summary>
    /// <param name="requestId">Correlación HTTP que debe conservar el evento seguro.</param>
    /// <param name="causa">Excepción disponible, si el proveedor la lanzó, para clasificarla por tipo.</param>
    /// <returns>Error de preparación con código funcional, detalle controlado y datos nulos.</returns>
    public static AppResponses<T> CrearFalloFechaOperativa<T>(string requestId, Exception? causa = null)
    {
        const string codigo = "RADICACION_FECHA_OPERATIVA_NO_DISPONIBLE";
        const string mensaje = "No fue posible obtener la fecha operativa de radicacion.";
        var metadata = causa == null ? new Dictionary<string,object?>
        {
            ["TechnicalCode"] = codigo,
            ["TechnicalDetail"] = "El proveedor no devolvio una fecha operativa valida; no se dispone de una causa mas precisa."
        } : WorkflowTerminationDiagnostics.ToMetadata(WorkflowTerminationDiagnostics.FromException(causa));
        metadata["Stage"] = "preparation";
        metadata["Operation"] = "obtener-fecha-operativa-radicacion";
        return new AppResponses<T>
        {
            success=false,message=mensaje,data=default!,
            errors=[new AppError{Code=codigo,UserMessage=mensaje,Message=mensaje,Type="Technical",Field="FechaOperativa"}],
            meta=new AppMeta{Status="ERROR",RequestId=requestId,ResponseVersion="1.0",Metadata=metadata}
        };
    }

    /// <summary>Conserva etapa y causa disponibles sin publicar mensajes del proveedor ni contenido documental.</summary>
    /// <param name="diagnostico">Causa principal y causas secundarias preservadas por la persistencia.</param>
    /// <param name="requestId">Identificador HTTP que también identifica el evento seguro del servicio.</param>
    /// <returns>Error de alta con código estable por etapa y detalle técnico permitido en Production.</returns>
    public static AppResponses<T> CrearFalloTransaccionRadicacion<T>(DatabaseOperationDiagnostics diagnostico, string requestId)
    {
        var paso = diagnostico.Operation;
        if (paso is not ("Q00" or "Q01" or "Q02" or "Q03" or "Q04" or "Q05" or "Q06" or "Q07" or "Q08" or "Q09" or "ACTIVO"))
            paso = "Q00";
        var codigo = "RAD_TXN_" + paso;
        const string mensaje = "No fue posible completar el registro de radicacion.";
        var error = new DatabaseOperationDiagnosticException(diagnostico);
        var metadata = WorkflowTerminationDiagnostics.ToMetadata(
            WorkflowTerminationDiagnostics.FromException(error, WorkflowFailureOperation.UpdateRadicacion));
        metadata["Stage"] = "transaction";
        metadata["Operation"] = "registrar-radicacion-" + paso;
        if (diagnostico.CommitAttempted)
        {
            metadata["CommitConfirmed"] = diagnostico.CommitConfirmed;
            if (!diagnostico.CommitConfirmed)
            {
                metadata["TechnicalCode"] = "RADICACION_COMMIT_OUTCOME_UNKNOWN";
                metadata["TechnicalDetail"] = "No fue posible confirmar el resultado de la transaccion; compruebe el estado antes de repetir el registro.";
            }
        }
        if (diagnostico.Secondary.Count > 0)
            metadata["SecondaryErrors"] = diagnostico.Secondary.Select(c => new Dictionary<string, object?>
            {
                ["Operation"] = c.Operation == "rollback-radicacion" ? c.Operation : "cleanup-radicacion",
                ["TechnicalCode"] = "RADICACION_CLEANUP_FAILED",
                ["TechnicalDetail"] = "No fue posible confirmar la limpieza posterior al fallo principal."
            }).ToArray();
        return new AppResponses<T>
        {
            success = false, message = mensaje, data = default!,
            errors = [new AppError { Code = codigo, Field = codigo, UserMessage = mensaje, Message = mensaje, Type = "Technical" }],
            meta = new AppMeta { Status = "ERROR", RequestId = requestId, ResponseVersion = "1.0", Metadata = metadata }
        };
    }
}

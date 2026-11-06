using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar.Errors;

/// <summary>Allowlisted projection: provider messages never reach responses or logs.</summary>
public static class WorkflowTerminationDiagnostics
{
    public static WorkflowTerminationDiagnostic FromException(Exception exception,
        WorkflowFailureOperation fallback = WorkflowFailureOperation.Prepare)
    {
        var operation = fallback;
        var cause = WorkflowFailureCause.Unknown;
        var rollback = false;
        var cleanup = false;
        var operationKnown = false;
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            rollback |= current.Data[WorkflowFailureEvidence.RollbackFailedKey] is true;
            cleanup |= current.Data[WorkflowFailureEvidence.CleanupFailedKey] is true;
            if (current is WorkflowPersistenceFailureException failure)
            {
                if (!operationKnown) { operation = failure.Operation; operationKnown = true; }
                if (cause == WorkflowFailureCause.Unknown) cause = failure.FailureCause;
            }
            if (cause != WorkflowFailureCause.Unknown) continue;
            if (current is TimeoutException) { cause = WorkflowFailureCause.Timeout; continue; }
            // Provider codes are meaningful only on the matching provider exception type.
            var type = current.GetType().FullName;
            if (type is not ("MySql.Data.MySqlClient.MySqlException" or "Microsoft.Data.SqlClient.SqlException")) continue;
            var number = current.GetType().GetProperty("Number")?.GetValue(current) as int?;
            cause = type == "MySql.Data.MySqlClient.MySqlException" ? number switch
            {
                1054 or 1146 => WorkflowFailureCause.MissingSchemaObject,
                1044 or 1045 or 1142 => WorkflowFailureCause.AccessDenied,
                1042 or 2002 or 2003 or 2006 or 2013 => WorkflowFailureCause.ConnectionUnavailable,
                1451 or 1452 => WorkflowFailureCause.ForeignKey,
                1062 => WorkflowFailureCause.DuplicateKey,
                1205 or 1213 => WorkflowFailureCause.Concurrency,
                _ => WorkflowFailureCause.Unknown
            } : number switch
            {
                207 or 208 => WorkflowFailureCause.MissingSchemaObject,
                229 or 18456 => WorkflowFailureCause.AccessDenied,
                53 or 233 => WorkflowFailureCause.ConnectionUnavailable,
                547 => WorkflowFailureCause.ForeignKey,
                2601 or 2627 => WorkflowFailureCause.DuplicateKey,
                1205 or 1222 => WorkflowFailureCause.Concurrency,
                -2 => WorkflowFailureCause.Timeout,
                _ => WorkflowFailureCause.Unknown
            };
        }
        return new(operation, cause, rollback, cleanup);
    }

    /// <summary>Proyecta únicamente descriptores permitidos; conserva la causa principal y separa fallos secundarios.</summary>
    /// <param name="diagnostic">Operación y causa tipadas que no contienen mensajes del proveedor.</param>
    /// <returns>Metadata pública sanitizada disponible también en Production.</returns>
    public static Dictionary<string, object?> ToMetadata(WorkflowTerminationDiagnostic diagnostic)
    {
        var (stage, operation, code, detail) = Describe(diagnostic.Operation);
        if (diagnostic.Operation is WorkflowFailureOperation.ReadRadicacion or WorkflowFailureOperation.UpdateRadicacion
            && diagnostic.Cause is >= WorkflowFailureCause.RadicacionLinkMissing and <= WorkflowFailureCause.RadicacionContextChanged)
        {
            (code, detail) = DescribirFalloContextoRadicacion(diagnostic.Cause);
        }
        else if (diagnostic.Operation == WorkflowFailureOperation.EvaluateDocumentRequirements)
        {
            (code, detail) = diagnostic.Cause switch
            {
                WorkflowFailureCause.Unsatisfied => ("WORKFLOW_DOCUMENT_REQUIREMENT_UNSATISFIED", "No se satisface un requisito documental obligatorio."),
                WorkflowFailureCause.ReaderMissing => ("WORKFLOW_DOCUMENT_READER_MISSING", "No está disponible el validador de un requisito obligatorio."),
                WorkflowFailureCause.ReaderAmbiguous => ("WORKFLOW_DOCUMENT_READER_AMBIGUOUS", "Hay más de un validador para el requisito."),
                WorkflowFailureCause.Indeterminate => ("WORKFLOW_DOCUMENT_REQUIREMENT_INDETERMINATE", "No se pudo determinar el cumplimiento del requisito."),
                _ => ("WORKFLOW_DOCUMENT_EVALUATION_INVALID", "La evaluación no entregó un resultado utilizable.")
            };
        }
        else
        {
            if (diagnostic.Cause == WorkflowFailureCause.Timeout && code == "WORKFLOW_UNEXPECTED_FAILURE")
                code = "WORKFLOW_DEPENDENCY_TIMEOUT";
            if (diagnostic.Operation == WorkflowFailureOperation.RequestNotification)
            {
                (code, detail) = diagnostic.Cause switch
                {
                    WorkflowFailureCause.NotificationContextUnavailable => ("EMAIL_NOTIFICATION_CONTEXT_UNAVAILABLE", "La transición fue confirmada, pero no están disponibles los datos necesarios para notificar."),
                    WorkflowFailureCause.NotificationNoRecipient => ("EMAIL_NOTIFICATION_NO_RECIPIENT", "La transición fue confirmada, pero no se encontró un destinatario de notificación."),
                    WorkflowFailureCause.NotificationDispatchRejected => ("EMAIL_DISPATCH_REJECTED", "La transición fue confirmada, pero no se pudo confirmar la solicitud de notificación."),
                    WorkflowFailureCause.NotificationNotConfigured => ("EMAIL_NOTIFICATION_NOT_CONFIGURED", "La transición fue confirmada, pero la notificación no está configurada para esta operación."),
                    WorkflowFailureCause.NotificationPartialSuccess => ("EMAIL_PARTIAL_SUCCESS", "La transición fue confirmada y la solicitud de notificación tuvo un resultado parcial."),
                    WorkflowFailureCause.NotificationPersistedWarning => ("EMAIL_DISPATCH_PERSISTED_WARNING", "La transición fue confirmada y la solicitud de notificación se conservó con una alarma que requiere revisión."),
                    _ => (code, detail)
                };
            }
            var causeDetail = diagnostic.Cause switch
            {
                WorkflowFailureCause.MissingSchemaObject => "El esquema disponible no contiene un objeto requerido por esta operación.",
                WorkflowFailureCause.AccessDenied => "La base de datos rechazó el acceso requerido por esta operación.",
                WorkflowFailureCause.ConnectionUnavailable => "No fue posible establecer o mantener la conexión necesaria.",
                WorkflowFailureCause.ForeignKey => "La base de datos rechazó la operación por una relación requerida.",
                WorkflowFailureCause.DuplicateKey => "La operación encontró una restricción de unicidad incompatible.",
                WorkflowFailureCause.Timeout => "Se agotó el tiempo de espera de la operación.",
                WorkflowFailureCause.Concurrency => "La operación encontró un conflicto de bloqueo o concurrencia.",
                WorkflowFailureCause.PersistenceContract => "La operación no produjo la cantidad de registros esperada.",
                _ => "No se dispone de una causa más precisa."
            };
            detail += " " + causeDetail;
        }
        var metadata = new Dictionary<string, object?>
        {
            ["Stage"] = stage, ["Operation"] = operation, ["TechnicalCode"] = code,
            ["TechnicalDetail"] = detail.Length > 300 ? detail[..300] : detail
        };
        if (diagnostic.RollbackFailed)
        {
            metadata["RollbackFailed"] = true;
            metadata["SecondaryTechnicalCode"] = "WORKFLOW_ROLLBACK_FAILED";
            metadata["SecondaryTechnicalDetail"] = "No fue posible confirmar la reversión de la transacción fallida.";
        }
        if (diagnostic.CleanupFailed)
        {
            metadata["CleanupFailed"] = true;
            metadata["CleanupTechnicalCode"] = "WORKFLOW_RESOURCE_CLEANUP_FAILED";
            metadata["CleanupTechnicalDetail"] = "Falló la liberación de recursos después del error principal.";
        }
        return metadata;
    }

    /// <summary>Traduce motivos del envío inicial a códigos y explicaciones públicas controladas.</summary>
    /// <param name="causa">Motivo comprobado de vínculo, autorización, configuración o concurrencia.</param>
    /// <returns>Código técnico específico y detalle seguro sin datos documentales.</returns>
    private static (string Code, string Detail) DescribirFalloContextoRadicacion(WorkflowFailureCause causa) => causa switch
    {
        WorkflowFailureCause.RadicacionLinkMissing => ("WORKFLOW_RADICACION_LINK_MISSING", "No existe un vínculo de Radicación verificable para el envío inicial."),
        WorkflowFailureCause.RadicacionLinkAmbiguous => ("WORKFLOW_RADICACION_LINK_AMBIGUOUS", "El vínculo o su contexto de Radicación no es único."),
        WorkflowFailureCause.RadicacionOwnerMismatch => ("WORKFLOW_RADICACION_OWNER_MISMATCH", "El actor no acredita el radicador y el permiso de plantilla requeridos."),
        WorkflowFailureCause.RadicacionPending => ("WORKFLOW_RADICACION_PENDING", "El radicado está pendiente; debe tomarse antes de realizar el envío inicial."),
        WorkflowFailureCause.RadicacionInitialContextInvalid => ("WORKFLOW_RADICACION_INITIAL_CONTEXT_INVALID", "El estado actual no acredita un envío inicial coherente de Radicación."),
        WorkflowFailureCause.RadicacionConfigurationInvalid => ("WORKFLOW_RADICACION_CONFIGURATION_INVALID", "La configuración no autoriza el envío inicial manual de Radicación."),
        WorkflowFailureCause.RadicacionContextChanged => ("WORKFLOW_RADICACION_CONTEXT_CHANGED", "El contexto autorizado de Radicación cambió antes de confirmar la terminación."),
        _ => ("WORKFLOW_RADICACION_PREPARATION_QUERY_FAILED", "No fue posible consultar el contexto requerido de Radicación.")
    };

    private static (string Stage, string Operation, string Code, string Detail) Describe(WorkflowFailureOperation operation) => operation switch
    {
        WorkflowFailureOperation.BindRequest => ("request", "bind-request", "WORKFLOW_REQUEST_INVALID", "La solicitud de terminación no pudo validarse."),
        WorkflowFailureOperation.EvaluateDocumentRequirements => ("preparation", "evaluate-document-requirements", "WORKFLOW_DOCUMENT_EVALUATION_INVALID", "La evaluación no entregó un resultado utilizable."),
        WorkflowFailureOperation.ReadTask => ("preparation", "read-active-task", "WORKFLOW_TASK_QUERY_FAILED", "No fue posible consultar la tarea y su estado activo."),
        WorkflowFailureOperation.ReadIdentity => ("preparation", "read-identity-permissions", "WORKFLOW_IDENTITY_QUERY_FAILED", "No fue posible comprobar la identidad o los permisos efectivos."),
        WorkflowFailureOperation.ReadConnectors => ("preparation", "read-transition-connectors", "WORKFLOW_CONNECTOR_QUERY_FAILED", "No fue posible consultar los conectores de transición."),
        WorkflowFailureOperation.ReadActivity => ("preparation", "read-activity-metadata", "WORKFLOW_ACTIVITY_QUERY_FAILED", "No fue posible consultar la configuración de la actividad."),
        WorkflowFailureOperation.ReadFinalActivity => ("preparation", "read-final-activity", "WORKFLOW_FINAL_ACTIVITY_QUERY_FAILED", "No fue posible consultar la actividad final de la ruta."),
        WorkflowFailureOperation.ReadDestination => ("preparation", "read-destination", "WORKFLOW_DESTINATION_QUERY_FAILED", "No fue posible consultar los datos del destino de la terminación."),
        WorkflowFailureOperation.ReadRadicacion => ("preparation", "read-radicacion-state", "WORKFLOW_RADICACION_PREPARATION_QUERY_FAILED", "No fue posible consultar el estado de Radicación necesario."),
        WorkflowFailureOperation.ReadIdempotency => ("preparation", "read-idempotency", "WORKFLOW_IDEMPOTENCY_READ_FAILED", "No fue posible consultar el resultado de la intención de terminación."),
        WorkflowFailureOperation.CloseSource => ("transaction", "close-source", "WORKFLOW_TASK_CLOSE_FAILED", "No fue posible registrar el cierre del estado de origen."),
        WorkflowFailureOperation.CreateState => ("transaction", "create-state", "WORKFLOW_STATE_INSERT_FAILED", "No fue posible registrar el nuevo estado de la transición."),
        WorkflowFailureOperation.UpdateRadicacion => ("transaction", "update-radicacion", "WORKFLOW_RADICACION_UPDATE_FAILED", "No fue posible actualizar el estado de Radicación."),
        WorkflowFailureOperation.BindResponse => ("transaction", "bind-response", "WORKFLOW_RESPONSE_BIND_FAILED", "No fue posible registrar el enlace de la respuesta aplicable."),
        WorkflowFailureOperation.WriteAudit => ("transaction", "write-audit", "WORKFLOW_AUDIT_INSERT_FAILED", "No fue posible registrar la auditoría de la terminación."),
        WorkflowFailureOperation.ReserveIdempotency => ("transaction", "reserve-idempotency", "WORKFLOW_IDEMPOTENCY_RESERVE_FAILED", "No fue posible reservar la intención de terminación."),
        WorkflowFailureOperation.CompleteIdempotency => ("transaction", "complete-idempotency", "WORKFLOW_IDEMPOTENCY_COMPLETE_FAILED", "No fue posible registrar el resultado de la intención."),
        WorkflowFailureOperation.ReadNotification => ("notification", "read-notification-context", "WORKFLOW_NOTIFICATION_QUERY_FAILED", "No fue posible consultar los datos necesarios para la notificación."),
        WorkflowFailureOperation.ResolveTopology => ("topology", "resolve-topology", "WORKFLOW_ATOMICITY_UNAVAILABLE", "No fue posible comprobar la topología de la transacción."),
        WorkflowFailureOperation.LockTask => ("transaction", "lock-task", "WORKFLOW_TASK_QUERY_FAILED", "No fue posible consultar y bloquear el estado de la tarea."),
        WorkflowFailureOperation.Commit => ("transaction", "commit", "WORKFLOW_PERSISTENCE_FAILED", "No fue posible confirmar la transacción; verifique su resultado antes de repetir."),
        WorkflowFailureOperation.RequestNotification => ("notification", "request-notification", "EMAIL_NOTIFICATION_WARNING", "No fue posible confirmar la solicitud de notificación."),
        WorkflowFailureOperation.ResolveEvents => ("validation", "resolve-events", "WORKFLOW_EVENT_CONFIGURATION_INVALID", "No fue posible resolver los eventos de la transición."),
        WorkflowFailureOperation.PersistOutbox => ("transaction", "persist-outbox", "WORKFLOW_PERSISTENCE_FAILED", "No fue posible registrar los eventos de la transición."),
        _ => ("preparation", "prepare-termination", "WORKFLOW_UNEXPECTED_FAILURE", "No fue posible preparar la terminación.")
    };
}

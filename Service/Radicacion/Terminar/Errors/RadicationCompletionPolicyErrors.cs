using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Workflow.Terminar.Errors;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.Radicacion.Terminar.Errors;

public sealed record RadicationCompletionPolicyErrorDescriptor(
    string Code,
    string Type,
    string TechnicalMessage,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

public static class RadicationCompletionPolicyErrorCatalog
{
    public const string Disabled = "RADICACION_COMPLETION_POLICY_DISABLED";
    public const string NotConfigured = "RADICACION_COMPLETION_POLICY_NOT_CONFIGURED";
    public const string Conflict = "RADICACION_COMPLETION_POLICY_CONFLICT";
    public const string RecordUnavailable = "RADICACION_RECORD_NOT_FOUND_OR_NOT_AVAILABLE";
    public const string AccessDenied = "RADICACION_COMPLETION_ACCESS_DENIED";
    public const string WorkflowTaskNotActive = "WORKFLOW_TASK_NOT_ACTIVE";
    public const string ManagedDestinationUnavailable = "WORKFLOW_MANAGED_DESTINATION_UNAVAILABLE";
    public const string PreviewTokenInvalid = "WORKFLOW_COMPLETION_PREVIEW_TOKEN_INVALID";
    public const string Unexpected = "RADICACION_COMPLETION_POLICY_UNEXPECTED";

    private static readonly IReadOnlyDictionary<string, RadicationCompletionPolicyErrorDescriptor> Descriptors =
        new Dictionary<string, RadicationCompletionPolicyErrorDescriptor>(StringComparer.Ordinal)
        {
            [Disabled] = Create(Disabled, "FeatureFlag", "La política de terminación está deshabilitada.", "La funcionalidad no está disponible actualmente.", 503, "feature_disabled"),
            [NotConfigured] = Create(NotConfigured, "Business", "No existe configuración de terminación válida.", "La terminación no está configurada para este radicado.", 400, "not_configured"),
            [Conflict] = Create(Conflict, "Business", "La configuración de terminación es contradictoria.", "La terminación no puede resolverse con la configuración actual.", 409, "conflict"),
            [RecordUnavailable] = Create(RecordUnavailable, "Business", "El estado de radicación no está disponible.", "No fue posible consultar la política de terminación.", 404, "not_available"),
            [AccessDenied] = Create(AccessDenied, "Security", "Acceso no autorizado a la política de terminación.", "No tiene permisos para consultar esta política.", 403, "access_denied"),
            [WorkflowTaskNotActive] = Create(WorkflowTaskNotActive, "Business", "La tarea Workflow no está activa o disponible.", "La tarea asociada no está disponible para continuar.", 409, "workflow_task_not_active"),
            [ManagedDestinationUnavailable] = Create(ManagedDestinationUnavailable, "Business", "No fue posible resolver un destino gestionado.", "No fue posible preparar el destino de la terminación.", 503, "managed_destination_unavailable"),
            [PreviewTokenInvalid] = Create(PreviewTokenInvalid, "Validation", "El token de preview no es válido.", "La información de la terminación venció o no es válida. Intente nuevamente.", 409, "preview_token_invalid"),
            [Unexpected] = Create(Unexpected, "Technical", "Error inesperado de la política de terminación.", "No fue posible consultar la política de terminación.", 500, "unexpected")
        };

    public static RadicationCompletionPolicyErrorDescriptor Get(string code)
    {
        return Descriptors.TryGetValue(code, out var descriptor)
            ? descriptor
            : Descriptors[Unexpected];
    }

    private static RadicationCompletionPolicyErrorDescriptor Create(
        string code,
        string type,
        string technicalMessage,
        string userMessage,
        int httpStatus,
        string metaStatus)
    {
        return new RadicationCompletionPolicyErrorDescriptor(
            code,
            type,
            technicalMessage,
            userMessage,
            httpStatus,
            metaStatus);
    }
}

public static partial class RadicationCompletionPolicyErrorResponseFactory
{
    /// <summary>Obtiene el patrón de identificadores seguros emitidos por el host, incluidos sus dos puntos.</summary>
    /// <returns>Expresión que excluye controles, espacios y texto arbitrario.</returns>
    [GeneratedRegex("^[A-Za-z0-9._:-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex ObtenerPatronIdentificadorSeguro();

    /// <summary>Conserva la entrada compatible de la fábrica y agrega diagnóstico público permitido.</summary>
    /// <typeparam name="T">Contrato de datos del endpoint que falló.</typeparam>
    /// <param name="code">Código público estable del catálogo.</param>
    /// <param name="requestId">Identificador resuelto en la frontera HTTP.</param>
    /// <param name="field">Campo público asociado al rechazo, cuando aplica.</param>
    /// <returns>El contrato de error vigente con metadata diagnóstica aditiva.</returns>
    public static AppResponses<T> Create<T>(string code, string requestId, string? field = null) =>
        CrearRespuestaError<T>(code, requestId, field);

    /// <summary>Conserva el código y envelope del error y explica al usuario la condición tipada observada.</summary>
    /// <typeparam name="T">Tipo de datos que se conserva nulo en el rechazo.</typeparam>
    /// <param name="code">Código público, independiente del motivo técnico.</param>
    /// <param name="requestId">Identificador seguro compartido con servicio y logs.</param>
    /// <param name="field">Campo del contrato público que produjo el rechazo.</param>
    /// <param name="diagnostico">Condición comprobada y causa técnica tipada; no contiene mensajes crudos.</param>
    /// <returns>Error con mensaje funcional orientativo y metadata segura; conserva el catálogo si no hay diagnóstico.</returns>
    public static AppResponses<T> CrearRespuestaError<T>(
        string code, string requestId, string? field = null,
        RadicationCompletionPolicyDiagnostic? diagnostico = null)
    {
        var descriptor = RadicationCompletionPolicyErrorCatalog.Get(code);
        var safeRequestId = NormalizarIdentificadorSolicitud(requestId);
        return new AppResponses<T>
        {
            success = false,
            message = $"{descriptor.TechnicalMessage} Code={descriptor.Code}; requestId={safeRequestId}",
            data = default!,
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type, Code = descriptor.Code,
                    Message = descriptor.TechnicalMessage,
                    UserMessage = DescribirMensajeUsuarioPolitica(diagnostico, descriptor.UserMessage), Field = field
                }
            ],
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus, RequestId = safeRequestId, ResponseVersion = "1.0",
                Metadata = ProyectarDiagnostico(diagnostico ?? new(ResolverMotivoPublico(code)))
            }
        };
    }

    /// <summary>Explica una condición comprobada y orienta al usuario sin divulgar causas crudas ni datos de terceros.</summary>
    /// <param name="diagnostico">Condición y causa tipadas observadas; nula cuando solo está disponible el catálogo histórico.</param>
    /// <param name="mensajePredeterminado">Mensaje compatible del catálogo usado si no se conoce una condición concreta.</param>
    /// <returns>Texto funcional controlado; no incorpora SQL, excepciones, identificadores ni valores de configuración.</returns>
    private static string DescribirMensajeUsuarioPolitica(
        RadicationCompletionPolicyDiagnostic? diagnostico, string mensajePredeterminado)
    {
        if (diagnostico is null) return mensajePredeterminado;
        var mensajeDependencia = diagnostico.Dependency?.Cause switch
        {
            WorkflowFailureCause.Timeout => "La consulta tardó más de lo esperado. Vuelva a consultar y, si el problema persiste, contacte a soporte.",
            WorkflowFailureCause.ConnectionUnavailable => "No fue posible completar la consulta en este momento. Intente nuevamente y, si el problema persiste, contacte a soporte.",
            WorkflowFailureCause.AccessDenied => "El sistema no pudo acceder a la información necesaria para esta consulta. Solicite una revisión a soporte.",
            WorkflowFailureCause.MissingSchemaObject => "No fue posible consultar la información necesaria para continuar. Solicite a soporte revisar la configuración del sistema.",
            _ => null
        };
        if (mensajeDependencia is not null) return mensajeDependencia;
        return diagnostico.Reason switch
        {
            RadicationCompletionPolicyFailure.FeatureDisabled => "La consulta de acciones del radicado está deshabilitada. Consulte con el administrador si necesita continuar.",
            RadicationCompletionPolicyFailure.RequiredClaimInvalid => "No fue posible validar la información de su sesión para esta consulta. Inicie sesión nuevamente.",
            RadicationCompletionPolicyFailure.RecordIdentifierInvalid => "No se identificó un radicado válido para consultar sus acciones. Seleccione nuevamente el documento.",
            RadicationCompletionPolicyFailure.ManagementUserUnavailable => "No fue posible validar su usuario para consultar este radicado. Solicite revisar la configuración de acceso.",
            RadicationCompletionPolicyFailure.ManagementUserRelationInvalid => "Su usuario no tiene una relación válida con Radicación. Solicite revisar la configuración de acceso.",
            RadicationCompletionPolicyFailure.ManagementUserReadFailed => "No fue posible consultar la configuración de su usuario. Intente nuevamente y, si el problema persiste, contacte a soporte.",
            RadicationCompletionPolicyFailure.RecordNotFound => "El radicado solicitado no está disponible para esta consulta. Actualice la lista y seleccione nuevamente el radicado.",
            RadicationCompletionPolicyFailure.RecordNotActive => "Este radicado no está en un estado que permita continuar. Actualice la lista y revise su estado actual.",
            RadicationCompletionPolicyFailure.RecordAmbiguous => "No fue posible identificar un único registro para este radicado. Solicite revisar el registro antes de continuar.",
            RadicationCompletionPolicyFailure.RecordReadFailed => "No fue posible leer los datos del radicado. Intente nuevamente y, si el problema persiste, contacte a soporte.",
            RadicationCompletionPolicyFailure.RecordOwnerDenied => "Este radicado no está disponible para su usuario. Actualice la lista o solicite una revisión de acceso.",
            RadicationCompletionPolicyFailure.ConfigurationMissing or RadicationCompletionPolicyFailure.ConfigurationTemplateMissing
                or RadicationCompletionPolicyFailure.ConfigurationDocumentTypeMissing or RadicationCompletionPolicyFailure.ConfigurationDocumentTemplateMissing =>
                "Falta la configuración necesaria para continuar con este radicado. Solicite revisar su tipo documental y plantilla.",
            RadicationCompletionPolicyFailure.ConfigurationConflict => "La configuración del radicado y su tipo documental no coincide. Solicite revisarla antes de continuar.",
            RadicationCompletionPolicyFailure.ConfigurationModuleUnsupported => "El tipo documental no tiene una modalidad de terminación compatible con esta consulta. Solicite revisar su configuración.",
            RadicationCompletionPolicyFailure.TaskLinkMissing => "El radicado no tiene una tarea Workflow vinculada. Solicite revisar el vínculo antes de continuar.",
            RadicationCompletionPolicyFailure.IdentityUnavailable => "No fue posible validar su vínculo de usuario con Workflow. Solicite revisar la configuración de acceso.",
            RadicationCompletionPolicyFailure.IdentityConfigurationInvalid => "La configuración de su usuario no permite autorizar esta tarea. Solicite revisar su relación con Workflow.",
            RadicationCompletionPolicyFailure.IdentityReadFailed => "No fue posible consultar su configuración en Workflow. Intente nuevamente y, si el problema persiste, contacte a soporte.",
            RadicationCompletionPolicyFailure.IdentityMismatch or RadicationCompletionPolicyFailure.WorkflowContextInvalid =>
                "No fue posible validar el contexto de esta tarea con su sesión. Actualice la lista y vuelva a consultar.",
            RadicationCompletionPolicyFailure.TaskLookupEmpty => "No se encontró un estado de la tarea disponible para continuar. Actualice la lista y vuelva a consultar.",
            RadicationCompletionPolicyFailure.TaskLookupAmbiguous => "Se encontraron varios estados disponibles para la misma tarea. Solicite revisar la asignación antes de continuar.",
            RadicationCompletionPolicyFailure.TaskOwnerDenied => "La tarea no está asignada a su usuario. Actualice la lista o consulte al responsable de la asignación.",
            RadicationCompletionPolicyFailure.TaskOwnerInconsistent => "La tarea tiene una asignación de usuario inconsistente. Solicite revisar la asignación antes de continuar.",
            RadicationCompletionPolicyFailure.TaskStructureInvalid => "Los datos de la tarea no permiten preparar una acción válida. Solicite revisar su configuración antes de continuar.",
            RadicationCompletionPolicyFailure.RadicationWorkflowLinkInvalid => "No fue posible validar la relación entre este radicado y la tarea Workflow. Solicite revisar el vínculo antes de continuar.",
            RadicationCompletionPolicyFailure.ManagedResponseRequired => "No se encontró la respuesta requerida para continuar con este radicado. Complete la respuesta y vuelva a consultar.",
            RadicationCompletionPolicyFailure.ManagedResponseAmbiguous => "Se encontró más de una respuesta asociada al radicado. Solicite revisar cuál corresponde antes de continuar.",
            RadicationCompletionPolicyFailure.ManagedResponseMismatch => "La respuesta no corresponde al contexto de esta tarea. Solicite revisar sus vínculos antes de continuar.",
            RadicationCompletionPolicyFailure.ManagedResponseIncomplete => "La respuesta está incompleta. Revise que esté confirmada y tenga completos los datos requeridos antes de continuar.",
            RadicationCompletionPolicyFailure.ManagedApprovalPending => "La respuesta tiene una aprobación pendiente. Una vez aprobada, vuelva a consultar para continuar.",
            RadicationCompletionPolicyFailure.ManagedDestinationMissing => "No se encontró un destino disponible para enviar la respuesta a gestión. Solicite revisar la asignación del responsable.",
            RadicationCompletionPolicyFailure.ManagedDestinationAmbiguous => "Se encontró más de un destino de gestión posible. Solicite revisar la configuración antes de continuar.",
            RadicationCompletionPolicyFailure.ManagedDestinationInvalid => "La configuración del destino de gestión no es válida para esta tarea. Solicite revisar el responsable y la actividad de destino.",
            RadicationCompletionPolicyFailure.PolicyResultIncomplete => "No fue posible preparar una acción completa para el radicado. Vuelva a consultar y, si el problema persiste, contacte a soporte.",
            RadicationCompletionPolicyFailure.DependencyFailed => "No fue posible completar la consulta necesaria para continuar. Intente nuevamente y, si el problema persiste, contacte a soporte.",
            RadicationCompletionPolicyFailure.GatewayUnavailable => "La consulta de acciones no está disponible en este momento. Contacte a soporte si necesita continuar.",
            RadicationCompletionPolicyFailure.Unexpected => "No fue posible consultar las acciones del radicado por un problema del sistema. Intente nuevamente.",
            _ => mensajePredeterminado
        };
    }

    /// <summary>Conserva el ID seguro del host y resuelve un único reemplazo cuando falta o no es admisible.</summary>
    /// <param name="requestId">Identificador de la frontera, no texto de una excepción ni un alias de datos.</param>
    /// <returns>El mismo ID seguro, incluidos dos puntos, o un identificador nuevo que se propagará sin cambios.</returns>
    public static string NormalizarIdentificadorSolicitud(string? requestId)
    {
        var candidate = requestId?.Trim();
        return candidate is not null && ObtenerPatronIdentificadorSeguro().IsMatch(candidate)
            ? candidate : Guid.NewGuid().ToString("N");
    }

    /// <summary>Proyecta exclusivamente descriptores permitidos y conserva la operación y causa técnica originales.</summary>
    /// <param name="diagnostico">Diagnóstico interno sin texto libre ni identidades ajenas.</param>
    /// <returns>Metadata que puede exponerse en HTTP y logs sin excepciones, SQL ni secretos.</returns>
    public static Dictionary<string, object?> ProyectarDiagnostico(RadicationCompletionPolicyDiagnostic diagnostico)
    {
        var (stage, operation, code, description, reason) = DescribirMotivoPolitica(diagnostico.Reason);
        var metadata = new Dictionary<string, object?>();
        if (diagnostico.Dependency is { } dependency)
        {
            metadata = WorkflowTerminationDiagnostics.ToMetadata(dependency);
            stage = (string)metadata["Stage"]!;
            operation = (string)metadata["Operation"]!;
            reason = (string)metadata["TechnicalDetail"]!;
            // La proyección existente conserva su código de operación y la causa en el detalle.
            // Mantener el código específico existente cuando la causa es conocida.
            if (dependency.Cause != WorkflowFailureCause.Unknown)
                code = dependency.Cause == WorkflowFailureCause.Timeout ? "WORKFLOW_DEPENDENCY_TIMEOUT" : (string)metadata["TechnicalCode"]!;
        }
        if (diagnostico.Origin is { } origin)
            (stage, operation) = DescribirOperacionPolitica(origin);
        if (diagnostico.MissingField is { } missing)
            reason = "El resultado no contiene un valor válido para " + DescribirCampoRequerido(missing);
        // La entrada es íntegramente controlada; no se truncan textos crudos del proveedor.
        var detail = $"{description} (motivo: {reason.TrimEnd('.')}).";
        if (detail.Length > 512)
            detail = detail[..509].TrimEnd(' ', '.', ')') + ").";
        metadata["Stage"] = stage;
        metadata["Operation"] = operation;
        metadata["TechnicalCode"] = code;
        metadata["TechnicalDetail"] = detail;
        return metadata;
    }

    /// <summary>Selecciona un motivo conservador cuando solo se dispone del código público histórico.</summary>
    /// <param name="code">Código del catálogo público.</param>
    /// <returns>Motivo comprobable sin inferir la causa de un rechazo dependiente genérico.</returns>
    private static RadicationCompletionPolicyFailure ResolverMotivoPublico(string code) => code switch
    {
        RadicationCompletionPolicyErrorCatalog.Disabled => RadicationCompletionPolicyFailure.FeatureDisabled,
        RadicationCompletionPolicyErrorCatalog.NotConfigured => RadicationCompletionPolicyFailure.ConfigurationMissing,
        RadicationCompletionPolicyErrorCatalog.Conflict => RadicationCompletionPolicyFailure.ConfigurationConflict,
        RadicationCompletionPolicyErrorCatalog.AccessDenied => RadicationCompletionPolicyFailure.RequiredClaimInvalid,
        RadicationCompletionPolicyErrorCatalog.Unexpected => RadicationCompletionPolicyFailure.Unexpected,
        _ => RadicationCompletionPolicyFailure.DependencyFailed
    };

    /// <summary>Describe únicamente los nombres de campos admitidos en una guarda de completitud.</summary>
    /// <param name="field">Campo requerido, nunca el valor recibido.</param>
    /// <returns>Nombre fijo o descripción genérica si el enum no es reconocido.</returns>
    private static string DescribirCampoRequerido(RadicationCompletionPolicyField field) => field switch
    {
        RadicationCompletionPolicyField.TaskId => "TaskId",
        RadicationCompletionPolicyField.TokenVersion => "TokenVersion",
        RadicationCompletionPolicyField.PolicyVersion => "PolicyVersion",
        RadicationCompletionPolicyField.TransitionsPreviewUri => "TransitionsPreviewUri",
        RadicationCompletionPolicyField.DestinationLabel => "DestinationLabel",
        RadicationCompletionPolicyField.PreviewToken => "PreviewToken",
        RadicationCompletionPolicyField.CommandUri => "CommandUri",
        _ => "un campo obligatorio del modo"
    };

    /// <summary>Conserva el contexto concreto observado en lectores o adaptadores sin publicar etiquetas arbitrarias.</summary>
    /// <param name="operation">Operación tipada de la política.</param>
    /// <returns>Etapa y operación de catálogo para correlacionar HTTP con logs.</returns>
    private static (string Stage, string Operation) DescribirOperacionPolitica(RadicationCompletionPolicyOperation operation) => operation switch
    {
        RadicationCompletionPolicyOperation.FeatureFlag => ("feature_flag", "evaluate-policy-feature"),
        RadicationCompletionPolicyOperation.Claims => ("claims", "validate-policy-claims"),
        RadicationCompletionPolicyOperation.ManagementIdentity => ("identity", "read-management-identity"),
        RadicationCompletionPolicyOperation.PolicyRecord => ("record", "read-radication-policy"),
        RadicationCompletionPolicyOperation.Configuration => ("configuration", "classify-completion-mode"),
        RadicationCompletionPolicyOperation.WorkflowAuthorization => ("authorization", "authorize-workflow-policy"),
        RadicationCompletionPolicyOperation.WorkflowTask => ("task", "read-eligible-workflow-task"),
        RadicationCompletionPolicyOperation.RadicationLink => ("radicacion", "read-radication-workflow-link"),
        RadicationCompletionPolicyOperation.ManagedResponse => ("managed_response", "read-managed-response"),
        RadicationCompletionPolicyOperation.ManagedApproval => ("managed_approval", "read-managed-approval"),
        RadicationCompletionPolicyOperation.ManagedDestination => ("managed_destination", "resolve-managed-destination"),
        RadicationCompletionPolicyOperation.PreviewToken => ("managed_destination", "issue-managed-preview-token"),
        RadicationCompletionPolicyOperation.PolicyResult => ("result", "validate-policy-result"),
        _ => ("policy", "query-completion-policy")
    };

    /// <summary>Asocia cada condición observada con un código técnico y explicación sin datos de negocio.</summary>
    /// <param name="reason">Condición tipada disponible antes de su remapeo público.</param>
    /// <returns>Etapa, operación, código técnico, descripción y motivo permitidos.</returns>
    private static (string Stage, string Operation, string Code, string Description, string Reason)
        DescribirMotivoPolitica(RadicationCompletionPolicyFailure reason) => reason switch
    {
        RadicationCompletionPolicyFailure.FeatureDisabled =>
            ("feature_flag", "evaluate-policy-feature", "RADICATION_POLICY_FEATURE_DISABLED", "La política de terminación no está disponible", "La bandera de esta capacidad está deshabilitada"),
        RadicationCompletionPolicyFailure.RequiredClaimInvalid =>
            ("claims", "validate-policy-claims", "RADICATION_POLICY_CLAIM_INVALID", "No fue posible validar el acceso a la política", "Falta un claim requerido o su valor no es válido"),
        RadicationCompletionPolicyFailure.RecordIdentifierInvalid =>
            ("request", "validate-radication-state", "RADICATION_STATE_ID_INVALID", "No fue posible consultar la política", "El identificador de estado debe ser positivo"),
        RadicationCompletionPolicyFailure.ManagementUserUnavailable =>
            ("identity", "read-management-identity", "RADICATION_IDENTITY_UNAVAILABLE", "No fue posible resolver la identidad de Radicación", "La lectura no entregó una identidad utilizable"),
        RadicationCompletionPolicyFailure.ManagementUserRelationInvalid =>
            ("identity", "validate-management-relation", "RADICATION_IDENTITY_RELATION_INVALID", "No fue posible validar la relación de identidad", "La relación Gestión a Radicación no es válida para esta consulta"),
        RadicationCompletionPolicyFailure.ManagementUserReadFailed =>
            ("identity", "read-management-identity", "RADICATION_IDENTITY_READ_FAILED", "Falló la consulta de identidad de Radicación", "La operación de lectura no fue satisfactoria"),
        RadicationCompletionPolicyFailure.RecordNotFound =>
            ("record", "read-radication-policy", "RADICATION_RECORD_NOT_FOUND", "No se encontró el estado de Radicación", "La lectura satisfactoria no devolvió registros"),
        RadicationCompletionPolicyFailure.RecordOwnerDenied =>
            ("record", "validate-radication-owner", "RADICATION_RECORD_OWNER_DENIED", "No fue posible autorizar el estado de Radicación", "La relación de propietario no corresponde al actor autorizado"),
        RadicationCompletionPolicyFailure.ConfigurationTemplateMissing =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "El registro no tiene una plantilla válida"),
        RadicationCompletionPolicyFailure.ConfigurationDocumentTypeMissing =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "El tipo documental requerido no está disponible"),
        RadicationCompletionPolicyFailure.ConfigurationDocumentTemplateMissing =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "El tipo documental no tiene una plantilla válida"),
        RadicationCompletionPolicyFailure.ConfigurationModuleUnsupported =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "El módulo configurado no corresponde a una modalidad soportada"),
        RadicationCompletionPolicyFailure.RecordNotActive =>
            ("record", "validate-radication-state", "RADICATION_RECORD_NOT_ACTIVE", "El estado no está disponible para la política", "El registro no se encuentra en el estado requerido"),
        RadicationCompletionPolicyFailure.RecordAmbiguous =>
            ("record", "read-radication-policy", "RADICATION_RECORD_AMBIGUOUS", "No fue posible resolver un registro único", "La lectura observó más de una coincidencia"),
        RadicationCompletionPolicyFailure.RecordReadFailed =>
            ("record", "read-radication-policy", "RADICATION_RECORD_READ_FAILED", "Falló la lectura del estado de Radicación", "La consulta no fue satisfactoria"),
        RadicationCompletionPolicyFailure.ConfigurationMissing =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "La configuración requerida está incompleta o el módulo no está soportado"),
        RadicationCompletionPolicyFailure.ConfigurationConflict =>
            ("configuration", "classify-completion-mode", "RADICATION_POLICY_CONFIGURATION_INVALID", "No fue posible clasificar la terminación", "La plantilla del estado no coincide con la plantilla del tipo documental"),
        RadicationCompletionPolicyFailure.TaskLinkMissing =>
            ("task", "validate-workflow-task-link", "RADICATION_TASK_LINK_MISSING", "No fue posible consultar la tarea vinculada", "El identificador Workflow del registro es nulo, cero o inválido"),
        RadicationCompletionPolicyFailure.WorkflowContextInvalid =>
            ("request", "validate-workflow-context", "WORKFLOW_CONTEXT_INVALID", "No fue posible preparar el contexto Workflow", "Los datos requeridos del contexto no son válidos"),
        RadicationCompletionPolicyFailure.IdentityUnavailable =>
            ("authorization", "authorize-workflow-policy", "WORKFLOW_IDENTITY_UNAVAILABLE", "No fue posible autorizar la identidad Workflow", "No está disponible una identidad autorizada para la operación"),
        RadicationCompletionPolicyFailure.IdentityConfigurationInvalid =>
            ("authorization", "authorize-workflow-policy", "WORKFLOW_IDENTITY_CONFIGURATION_INVALID", "No fue posible resolver la identidad Workflow", "La resolución observó una configuración ambigua o incompleta"),
        RadicationCompletionPolicyFailure.IdentityReadFailed =>
            ("authorization", "authorize-workflow-policy", "WORKFLOW_IDENTITY_READ_FAILED", "Falló la lectura de identidad Workflow", "No fue posible completar la consulta de identidad"),
        RadicationCompletionPolicyFailure.IdentityMismatch =>
            ("authorization", "validate-workflow-identity", "WORKFLOW_CONTEXT_INVALID", "El contexto de identidad no es compatible", "La identidad resuelta no corresponde al contexto autorizado de la solicitud"),
        RadicationCompletionPolicyFailure.TaskLookupEmpty =>
            ("task", "read-eligible-workflow-task", "WORKFLOW_TASK_LOOKUP_EMPTY", "No fue posible resolver un estado Workflow elegible", "La consulta filtrada no devolvió coincidencias"),
        RadicationCompletionPolicyFailure.TaskLookupAmbiguous =>
            ("task", "read-eligible-workflow-task", "WORKFLOW_TASK_LOOKUP_AMBIGUOUS", "No fue posible resolver un estado Workflow único", "La consulta observó más de un estado elegible"),
        RadicationCompletionPolicyFailure.TaskOwnerDenied =>
            ("task", "validate-task-owner", "WORKFLOW_TASK_OWNER_DENIED", "No fue posible autorizar la tarea", "El propietario efectivo no corresponde al actor"),
        RadicationCompletionPolicyFailure.TaskOwnerInconsistent =>
            ("task", "validate-task-owner", "WORKFLOW_TASK_OWNER_INCONSISTENT", "No fue posible resolver el propietario de la tarea", "No hay una asignación efectiva única y válida"),
        RadicationCompletionPolicyFailure.TaskStructureInvalid =>
            ("task", "validate-task-structure", "WORKFLOW_TASK_STRUCTURE_INVALID", "No fue posible validar la tarea", "Las relaciones estructurales requeridas no son válidas"),
        RadicationCompletionPolicyFailure.RadicationWorkflowLinkInvalid =>
            ("radicacion", "read-radication-workflow-link", "RADICATION_WORKFLOW_LINK_INVALID", "No fue posible validar el vínculo Radicación a Workflow", "La relación observada es ausente, ambigua o incompatible"),
        RadicationCompletionPolicyFailure.ManagedResponseRequired =>
            ("managed_response", "read-managed-response", "WORKFLOW_MANAGED_RESPONSE_REQUIRED", "No fue posible preparar la respuesta gestionada", "La consulta no entregó la respuesta requerida"),
        RadicationCompletionPolicyFailure.ManagedResponseAmbiguous =>
            ("managed_response", "read-managed-response", "WORKFLOW_MANAGED_RESPONSE_AMBIGUOUS", "No fue posible resolver una respuesta única", "Se observaron múltiples respuestas candidatas"),
        RadicationCompletionPolicyFailure.ManagedResponseMismatch =>
            ("managed_response", "validate-managed-response", "WORKFLOW_MANAGED_RESPONSE_MISMATCH", "No fue posible validar la respuesta", "Sus relaciones no son compatibles con el contexto autorizado"),
        RadicationCompletionPolicyFailure.ManagedResponseIncomplete =>
            ("managed_response", "evaluate-managed-response", "WORKFLOW_MANAGED_RESPONSE_INCOMPLETE", "No fue posible preparar la respuesta", "No cumple la completitud exigida por el evaluador vigente"),
        RadicationCompletionPolicyFailure.ManagedApprovalPending =>
            ("managed_approval", "read-managed-approval", "WORKFLOW_MANAGED_APPROVAL_PENDING", "No fue posible preparar el destino", "Se comprobó una aprobación requerida pendiente"),
        RadicationCompletionPolicyFailure.ManagedDestinationInvalid =>
            ("managed_destination", "resolve-managed-destination", "WORKFLOW_MANAGED_DESTINATION_INVALID", "No fue posible resolver el destino gestionado", "Sus relaciones o datos requeridos no están disponibles o no son compatibles"),
        RadicationCompletionPolicyFailure.ManagedDestinationMissing =>
            ("managed_destination", "resolve-managed-destination", "WORKFLOW_MANAGED_DESTINATION_INVALID", "No fue posible resolver el destino gestionado", "La lectura satisfactoria no entregó un destino disponible"),
        RadicationCompletionPolicyFailure.ManagedDestinationAmbiguous =>
            ("managed_destination", "resolve-managed-destination", "WORKFLOW_MANAGED_DESTINATION_INVALID", "No fue posible resolver un destino único", "La lectura observó más de un destino candidato"),
        RadicationCompletionPolicyFailure.PolicyResultIncomplete =>
            ("result", "validate-policy-result", "WORKFLOW_POLICY_RESULT_INCOMPLETE", "La resolución no entregó una política completa", "Falta un campo obligatorio del modo"),
        RadicationCompletionPolicyFailure.GatewayUnavailable =>
            ("configuration", "resolve-policy-gateway", "WORKFLOW_POLICY_GATEWAY_UNAVAILABLE", "No fue posible resolver la política Workflow", "La capacidad dependiente no está configurada"),
        RadicationCompletionPolicyFailure.DependencyFailed =>
            ("policy", "query-completion-policy", "WORKFLOW_DEPENDENCY_FAILED", "No fue posible completar una operación dependiente", "No se dispone de una causa más precisa"),
        _ => ("policy", "query-completion-policy", "RADICATION_POLICY_UNEXPECTED", "Ocurrió un fallo inesperado al consultar la política", "La operación no pudo completarse y no hay una causa más precisa disponible")
    };
}

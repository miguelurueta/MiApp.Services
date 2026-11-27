using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Workflow.Terminar.Errors;
using MiApp.DTOs.DTOs.Radicacion.Terminar;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Repository.Repositorio.Radicacion.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Terminar;

public interface IRadicationCompletionPolicyService
{
    Task<AppResponses<RadicationCompletionPolicyDto>> GetAsync(
        long idEstadoRadicado,
        int idUsuarioGestion,
        string defaultDbAlias,
        string? defaultWorkflowAlias,
        string requestId,
        CancellationToken cancellationToken);
}

public sealed class RadicationCompletionPolicyService : IRadicationCompletionPolicyService
{
    private const int EstadoSeleccionable = 0;

    private readonly IRemitDestInternoR _remitDestInternoRepository;
    private readonly IRadicationCompletionPolicyRepository _policyRepository;
    private readonly IWorkflowTerminationPolicyGateway _workflowGateway;

    public RadicationCompletionPolicyService(
        IRemitDestInternoR remitDestInternoRepository,
        IRadicationCompletionPolicyRepository policyRepository,
        IWorkflowTerminationPolicyGateway workflowGateway)
    {
        _remitDestInternoRepository = remitDestInternoRepository;
        _policyRepository = policyRepository;
        _workflowGateway = workflowGateway;
    }

    /// <summary>Consulta la política autorizada sin escrituras y conserva el motivo de cada rechazo entre capas.</summary>
    /// <param name="idEstadoRadicado">Estado de Radicación cuya política se consulta.</param>
    /// <param name="idUsuarioGestion">Actor de Gestión resuelto por la frontera autenticada.</param>
    /// <param name="defaultDbAlias">Alias autorizado de Radicación.</param>
    /// <param name="defaultWorkflowAlias">Alias Workflow del contexto autenticado, cuando aplica.</param>
    /// <param name="requestId">Identificador compartido con HTTP y logs.</param>
    /// <param name="cancellationToken">Cancelación que se propaga sin recatalogarla.</param>
    /// <returns>Política declarativa vigente o error público compatible con diagnóstico técnico seguro.</returns>
    public async Task<AppResponses<RadicationCompletionPolicyDto>> GetAsync(
        long idEstadoRadicado, int idUsuarioGestion, string defaultDbAlias,
        string? defaultWorkflowAlias, string requestId, CancellationToken cancellationToken)
    {
        requestId = RadicationCompletionPolicyErrorResponseFactory.NormalizarIdentificadorSolicitud(requestId);
        if (idEstadoRadicado <= 0)
            return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.NotConfigured, requestId, "idEstadoRadicado",
                new(RadicationCompletionPolicyFailure.RecordIdentifierInvalid));
        if (idUsuarioGestion <= 0 || string.IsNullOrWhiteSpace(defaultDbAlias))
            return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId,
                diagnostico: new(RadicationCompletionPolicyFailure.RequiredClaimInvalid));

        var origin = RadicationCompletionPolicyOperation.ManagementIdentity;
        var operation = WorkflowFailureOperation.ReadIdentity;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identityDiagnostic = new DatabaseOperationDiagnostics();
            var usuarioGestion = await _remitDestInternoRepository.SolicitaEstructuraIdUsuarioGestion(
                idUsuarioGestion, defaultDbAlias.Trim(), identityDiagnostic);
            if (identityDiagnostic.Failed)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId,
                    diagnostico: CrearDiagnosticoLectura(identityDiagnostic,
                        RadicationCompletionPolicyFailure.ManagementUserReadFailed, operation, origin));
            if (usuarioGestion is null || !usuarioGestion.success || usuarioGestion.data is null)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId,
                    diagnostico: new(RadicationCompletionPolicyFailure.ManagementUserUnavailable));
            if (usuarioGestion.data.Relacion_Id_Usuario_Radicacion <= 0)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId,
                    diagnostico: new(RadicationCompletionPolicyFailure.ManagementUserRelationInvalid));
            cancellationToken.ThrowIfCancellationRequested();

            origin = RadicationCompletionPolicyOperation.PolicyRecord;
            operation = WorkflowFailureOperation.ReadRadicacion;
            var readDiagnostic = new DatabaseOperationDiagnostics();
            var recordResult = await _policyRepository.ConsultarPoliticaTerminacionRadicacionAsync(
                idEstadoRadicado, defaultDbAlias, readDiagnostic, cancellationToken);
            if (recordResult is null)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.Unexpected, requestId,
                    diagnostico: new(RadicationCompletionPolicyFailure.RecordReadFailed, Origin: origin));
            if (!recordResult.success || recordResult.data is null)
            {
                var reason = readDiagnostic.Failed ? RadicationCompletionPolicyFailure.RecordReadFailed
                    : recordResult.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code
                        == "RADICACION_COMPLETION_POLICY_AMBIGUOUS"
                        ? RadicationCompletionPolicyFailure.RecordAmbiguous
                        : RadicationCompletionPolicyFailure.RecordNotFound;
                var diagnostic = readDiagnostic.Failed
                    ? CrearDiagnosticoLectura(readDiagnostic, reason, operation, origin)
                    : new RadicationCompletionPolicyDiagnostic(reason);
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.RecordUnavailable,
                    requestId, "idEstadoRadicado", diagnostic);
            }

            var record = recordResult.data;
            if (record.IdUsuarioRadicador != usuarioGestion.data.Relacion_Id_Usuario_Radicacion)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId,
                    "idEstadoRadicado", new(RadicationCompletionPolicyFailure.RecordOwnerDenied));
            if (record.Estado != EstadoSeleccionable)
                return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.RecordUnavailable, requestId,
                    "idEstadoRadicado", new(RadicationCompletionPolicyFailure.RecordNotActive));

            origin = RadicationCompletionPolicyOperation.Configuration;
            operation = WorkflowFailureOperation.Prepare;
            var modeResult = ResolveMode(record);
            if (!modeResult.Success)
                return CrearFalloPolitica(modeResult.ErrorCode!, requestId, "idEstadoRadicado",
                    new(DeterminarMotivoConfiguracion(record)));
            if (modeResult.Mode == RadicationCompletionMode.CloseRadication)
                return Success(BuildClosePolicy(record.IdEstadoRadicado), requestId);
            origin = RadicationCompletionPolicyOperation.WorkflowAuthorization;
            return await PrepararPoliticaWorkflowAsync(record, modeResult.Mode, idUsuarioGestion,
                    defaultDbAlias, defaultWorkflowAlias, requestId, cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.Unexpected, requestId,
                diagnostico: new(RadicationCompletionPolicyFailure.Unexpected,
                    WorkflowTerminationDiagnostics.FromException(exception, operation), Origin: origin));
        }
    }

    /// <summary>Prepara la modalidad Workflow vigente, preservando causa, remapeo público y guardas de completitud.</summary>
    /// <param name="record">Registro autorizado de Radicación.</param>
    /// <param name="mode">Modalidad resuelta por la matriz existente.</param>
    /// <param name="idUsuarioGestion">Actor autenticado de Gestión.</param>
    /// <param name="defaultRadicacionAlias">Alias autorizado de Radicación.</param>
    /// <param name="defaultWorkflowAlias">Alias autorizado de Workflow.</param>
    /// <param name="requestId">Correlación única de la solicitud.</param>
    /// <param name="cancellationToken">Cancelación de las consultas.</param>
    /// <returns>Política completa o rechazo compatible con condición y causa conservadas.</returns>
    private async Task<AppResponses<RadicationCompletionPolicyDto>> PrepararPoliticaWorkflowAsync(
        RadicationCompletionPolicyRecord record, RadicationCompletionMode mode, int idUsuarioGestion,
        string? defaultRadicacionAlias, string? defaultWorkflowAlias, string requestId,
        CancellationToken cancellationToken)
    {
        if (record.IdTareaWorkflow <= 0)
            return CrearFalloPolitica(RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, requestId,
                "idEstadoRadicado", new(RadicationCompletionPolicyFailure.TaskLinkMissing));

        var resolution = await _workflowGateway.ResolveAsync(new WorkflowTerminationPolicyRequest
        {
            IdEstadoRadicado = record.IdEstadoRadicado, EstadoRadicacion = record.Estado,
            IdTareaWorkflow = record.IdTareaWorkflow, IdPlantilla = record.IdPlantilla,
            IdTipoDocEntrante = record.IdTipoDocEntrante, IdUsuarioGestion = idUsuarioGestion,
            DefaultRadicacionAlias = defaultRadicacionAlias, DefaultWorkflowAlias = defaultWorkflowAlias,
            RequestId = requestId, Mode = mode
        }, cancellationToken);
        if (!resolution.Success)
            return CrearFalloPolitica(ResolveWorkflowErrorCode(resolution.ErrorCode, mode), requestId,
                "idEstadoRadicado", resolution.Diagnostic ?? new(RadicationCompletionPolicyFailure.DependencyFailed));

        var missing = DetectarCampoPoliticaIncompleto(resolution, mode);
        if (missing is not null)
            return CrearFalloPolitica(mode == RadicationCompletionMode.WorkflowManagedDestination
                ? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable
                : RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive,
                requestId, "idEstadoRadicado",
                new(RadicationCompletionPolicyFailure.PolicyResultIncomplete, MissingField: missing));

        return mode == RadicationCompletionMode.WorkflowManagedDestination
            ? Success(BuildManagedDestinationPolicy(resolution), requestId)
            : Success(BuildConnectorSelectionPolicy(resolution), requestId);
    }

    /// <summary>Identifica el campo requerido sin valor utilizable conforme al modo, sin agregar reglas nuevas.</summary>
    /// <param name="resolution">Resolución declarada exitosa por la dependencia.</param>
    /// <param name="mode">Modo que determina los campos obligatorios vigentes.</param>
    /// <returns>Primer campo obligatorio incompleto o nulo si la resolución satisface su contrato.</returns>
    private static RadicationCompletionPolicyField? DetectarCampoPoliticaIncompleto(
        WorkflowTerminationPolicyResolution resolution, RadicationCompletionMode mode)
    {
        if (string.IsNullOrWhiteSpace(resolution.TaskId)) return RadicationCompletionPolicyField.TaskId;
        if (resolution.TokenVersion <= 0) return RadicationCompletionPolicyField.TokenVersion;
        if (mode == RadicationCompletionMode.WorkflowConnectorSelection)
            return string.IsNullOrWhiteSpace(resolution.TransitionsPreviewUri)
                ? RadicationCompletionPolicyField.TransitionsPreviewUri : null;
        if (string.IsNullOrWhiteSpace(resolution.PolicyVersion)) return RadicationCompletionPolicyField.PolicyVersion;
        if (string.IsNullOrWhiteSpace(resolution.DestinationLabel)) return RadicationCompletionPolicyField.DestinationLabel;
        if (string.IsNullOrWhiteSpace(resolution.PreviewToken)) return RadicationCompletionPolicyField.PreviewToken;
        return string.IsNullOrWhiteSpace(resolution.CommandUri) ? RadicationCompletionPolicyField.CommandUri : null;
    }

    /// <summary>Describe la condición de configuración ya rechazada por la matriz, sin modificar su decisión.</summary>
    /// <param name="record">Configuración leída del estado y tipo documental.</param>
    /// <returns>Motivo concreto permitido de la configuración observada.</returns>
    private static RadicationCompletionPolicyFailure DeterminarMotivoConfiguracion(RadicationCompletionPolicyRecord record)
    {
        if (record.IdPlantilla <= 0) return RadicationCompletionPolicyFailure.ConfigurationTemplateMissing;
        if (record.IdTipoDocEntrante <= 0) return RadicationCompletionPolicyFailure.ConfigurationDocumentTypeMissing;
        if (record.IdPlantillaTipoDocEntrante <= 0) return RadicationCompletionPolicyFailure.ConfigurationDocumentTemplateMissing;
        return record.IdPlantilla != record.IdPlantillaTipoDocEntrante
            ? RadicationCompletionPolicyFailure.ConfigurationConflict
            : RadicationCompletionPolicyFailure.ConfigurationModuleUnsupported;
    }

    /// <summary>Extrae causa tipada de la captura de datos sin copiar mensajes del proveedor a la respuesta.</summary>
    /// <param name="capture">Captura exclusiva de la lectura fallida, incluso sin excepción.</param>
    /// <param name="reason">Condición de lectura conocida por el consumidor.</param>
    /// <param name="operation">Operación técnica original de la consulta.</param>
    /// <param name="origin">Contexto concreto de la lectura dentro del GET.</param>
    /// <returns>Diagnóstico interno que conserva la causa disponible sin serializar excepciones.</returns>
    private static RadicationCompletionPolicyDiagnostic CrearDiagnosticoLectura(
        DatabaseOperationDiagnostics capture, RadicationCompletionPolicyFailure reason,
        WorkflowFailureOperation operation, RadicationCompletionPolicyOperation origin) =>
        new(reason, WorkflowTerminationDiagnostics.FromException(
            new DatabaseOperationDiagnosticException(capture), operation), Origin: origin);


    private static RadicationCompletionModeResult ResolveMode(RadicationCompletionPolicyRecord record)
    {
        var decision = RadicationCompletionPolicyRules.Evaluate(record);
        return decision.Mode.HasValue
            ? RadicationCompletionModeResult.Ok(decision.Mode.Value)
            : RadicationCompletionModeResult.Error(decision.Failure == RadicationPolicyConfigurationFailure.Conflict
                ? RadicationCompletionPolicyErrorCatalog.Conflict : RadicationCompletionPolicyErrorCatalog.NotConfigured);
    }
    private static RadicationCompletionPolicyDto BuildClosePolicy(long idEstadoRadicado)
    {
        return new RadicationCompletionPolicyDto
        {
            Mode = nameof(RadicationCompletionMode.CloseRadication),
            Action = new RadicationCompletionActionDto
            {
                Key = "close-radication",
                Label = "Terminar radicado",
                RequiresConfirmation = true,
                ConfirmationMessage = "¿Confirma la terminación del radicado?"
            },
            NextAction = new RadicationCompletionNextActionDto
            {
                Operation = "CloseRadication",
                CommandUri = $"/api/radicacion/estados/{idEstadoRadicado}/cierre"
            }
        };
    }

    private static RadicationCompletionPolicyDto BuildConnectorSelectionPolicy(
        WorkflowTerminationPolicyResolution resolution)
    {
        return new RadicationCompletionPolicyDto
        {
            Mode = nameof(RadicationCompletionMode.WorkflowConnectorSelection),
            Action = new RadicationCompletionActionDto
            {
                Key = "select-workflow-transition",
                Label = "Enviar a flujo",
                RequiresConfirmation = false
            },
            Workflow = new RadicationCompletionWorkflowDto
            {
                TaskId = resolution.TaskId!,
                TokenVersion = resolution.TokenVersion,
                TransitionsPreviewUri = resolution.TransitionsPreviewUri
            }
        };
    }

    private static RadicationCompletionPolicyDto BuildManagedDestinationPolicy(
        WorkflowTerminationPolicyResolution resolution)
    {
        return new RadicationCompletionPolicyDto
        {
            PolicyVersion = resolution.PolicyVersion!,
            Mode = nameof(RadicationCompletionMode.WorkflowManagedDestination),
            Action = new RadicationCompletionActionDto
            {
                Key = "send-to-management",
                Label = "Enviar a gestión",
                RequiresConfirmation = true,
                ConfirmationMessage = "¿Confirma el envío a gestión?"
            },
            Workflow = new RadicationCompletionWorkflowDto
            {
                TaskId = resolution.TaskId!,
                TokenVersion = resolution.TokenVersion,
                ManagedDestinationPreview = new RadicationManagedDestinationPreviewDto
                {
                    DestinationLabel = resolution.DestinationLabel,
                    PreviewToken = resolution.PreviewToken!
                }
            },
            NextAction = new RadicationCompletionNextActionDto
            {
                Operation = "CompleteWorkflowTask",
                CommandUri = resolution.CommandUri
            }
        };
    }

    private static string ResolveWorkflowErrorCode(string? errorCode, RadicationCompletionMode mode)
    {
        return errorCode switch
        {
            RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive => errorCode,
            RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable => errorCode,
            RadicationCompletionPolicyErrorCatalog.PreviewTokenInvalid => errorCode,
            _ when mode == RadicationCompletionMode.WorkflowManagedDestination =>
                RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable,
            _ => RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive
        };
    }

    private static AppResponses<RadicationCompletionPolicyDto> Success(
        RadicationCompletionPolicyDto policy,
        string requestId)
    {
        return new AppResponses<RadicationCompletionPolicyDto>
        {
            success = true,
            message = "OK",
            data = policy,
            errors = [],
            meta = new AppMeta
            {
                Status = "ok",
                ResponseVersion = policy.PolicyVersion,
                RequestId = requestId
            }
        };
    }

    /// <summary>Conserva el error público y entrega el diagnóstico interno a su única proyección segura.</summary>
    /// <param name="code">Código público compatible, distinto del motivo técnico.</param>
    /// <param name="requestId">Correlación resuelta en la frontera.</param>
    /// <param name="field">Campo público asociado al rechazo.</param>
    /// <param name="diagnostico">Condición observada y causa técnica tipada, cuando están disponibles.</param>
    /// <returns>Respuesta de error compatible con metadata sanitizada.</returns>
    private static AppResponses<RadicationCompletionPolicyDto> CrearFalloPolitica(
        string code, string requestId, string? field = null,
        RadicationCompletionPolicyDiagnostic? diagnostico = null) =>
        RadicationCompletionPolicyErrorResponseFactory.CrearRespuestaError<RadicationCompletionPolicyDto>(
            code, requestId, field, diagnostico);


    private sealed class RadicationCompletionModeResult
    {
        public bool Success { get; private init; }

        public RadicationCompletionMode Mode { get; private init; }

        public string? ErrorCode { get; private init; }

        public static RadicationCompletionModeResult Ok(RadicationCompletionMode mode) => new()
        {
            Success = true,
            Mode = mode
        };

        public static RadicationCompletionModeResult Error(string code) => new()
        {
            Success = false,
            ErrorCode = code
        };
    }
}

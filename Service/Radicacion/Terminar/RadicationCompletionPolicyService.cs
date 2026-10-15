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

    public async Task<AppResponses<RadicationCompletionPolicyDto>> GetAsync(
        long idEstadoRadicado,
        int idUsuarioGestion,
        string defaultDbAlias,
        string? defaultWorkflowAlias,
        string requestId,
        CancellationToken cancellationToken)
    {
        requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;

        if (idEstadoRadicado <= 0)
        {
            return Failure(RadicationCompletionPolicyErrorCatalog.NotConfigured, requestId, "idEstadoRadicado");
        }

        if (idUsuarioGestion <= 0 || string.IsNullOrWhiteSpace(defaultDbAlias))
        {
            return Failure(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var usuarioGestion = await _remitDestInternoRepository.SolicitaEstructuraIdUsuarioGestion(
                idUsuarioGestion,
                defaultDbAlias.Trim());

            if (!usuarioGestion.success || usuarioGestion.data == null ||
                usuarioGestion.data.Relacion_Id_Usuario_Radicacion <= 0)
            {
                return Failure(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var recordResult = await _policyRepository.GetAsync(
                idEstadoRadicado,
                defaultDbAlias,
                cancellationToken);

            if (!recordResult.success || recordResult.data == null)
            {
                return Failure(RadicationCompletionPolicyErrorCatalog.RecordUnavailable, requestId, "idEstadoRadicado");
            }

            var record = recordResult.data;
            if (record.IdUsuarioRadicador != usuarioGestion.data.Relacion_Id_Usuario_Radicacion)
            {
                return Failure(RadicationCompletionPolicyErrorCatalog.AccessDenied, requestId, "idEstadoRadicado");
            }

            if (record.Estado != EstadoSeleccionable)
            {
                return Failure(RadicationCompletionPolicyErrorCatalog.RecordUnavailable, requestId, "idEstadoRadicado");
            }

            var modeResult = ResolveMode(record);
            if (!modeResult.Success)
            {
                return Failure(modeResult.ErrorCode!, requestId, "idEstadoRadicado");
            }

            return modeResult.Mode switch
            {
                RadicationCompletionMode.CloseRadication => Success(BuildClosePolicy(), requestId),
                RadicationCompletionMode.WorkflowConnectorSelection => await BuildWorkflowPolicyAsync(
                    record,
                    modeResult.Mode,
                    idUsuarioGestion,
                    defaultDbAlias,
                    defaultWorkflowAlias,
                    requestId,
                    cancellationToken),
                RadicationCompletionMode.WorkflowManagedDestination => await BuildWorkflowPolicyAsync(
                    record,
                    modeResult.Mode,
                    idUsuarioGestion,
                    defaultDbAlias,
                    defaultWorkflowAlias,
                    requestId,
                    cancellationToken),
                _ => Failure(RadicationCompletionPolicyErrorCatalog.NotConfigured, requestId, "idEstadoRadicado")
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return Failure(RadicationCompletionPolicyErrorCatalog.Unexpected, requestId);
        }
    }

    private async Task<AppResponses<RadicationCompletionPolicyDto>> BuildWorkflowPolicyAsync(
        RadicationCompletionPolicyRecord record,
        RadicationCompletionMode mode,
        int idUsuarioGestion,
        string? defaultRadicacionAlias,
        string? defaultWorkflowAlias,
        string requestId,
        CancellationToken cancellationToken)
    {
        if (record.IdTareaWorkflow <= 0)
        {
            return Failure(RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, requestId, "idEstadoRadicado");
        }

        var resolution = await _workflowGateway.ResolveAsync(
            new WorkflowTerminationPolicyRequest
            {
                IdEstadoRadicado = record.IdEstadoRadicado,
                EstadoRadicacion = record.Estado,
                IdTareaWorkflow = record.IdTareaWorkflow,
                IdPlantilla = record.IdPlantilla,
                IdTipoDocEntrante = record.IdTipoDocEntrante,
                IdUsuarioGestion = idUsuarioGestion,
                DefaultRadicacionAlias = defaultRadicacionAlias,
                DefaultWorkflowAlias = defaultWorkflowAlias,
                RequestId = requestId,
                Mode = mode
            },
            cancellationToken);

        if (!resolution.Success)
        {
            return Failure(ResolveWorkflowErrorCode(resolution.ErrorCode, mode), requestId, "idEstadoRadicado");
        }

        return mode switch
        {
            RadicationCompletionMode.WorkflowConnectorSelection when
                !string.IsNullOrWhiteSpace(resolution.TaskId) &&
                resolution.TokenVersion > 0 &&
                !string.IsNullOrWhiteSpace(resolution.TransitionsPreviewUri) =>
                Success(BuildConnectorSelectionPolicy(resolution), requestId),
            RadicationCompletionMode.WorkflowManagedDestination when
                !string.IsNullOrWhiteSpace(resolution.TaskId) &&
                resolution.TokenVersion > 0 &&
                !string.IsNullOrWhiteSpace(resolution.PolicyVersion) &&
                !string.IsNullOrWhiteSpace(resolution.DestinationLabel) &&
                !string.IsNullOrWhiteSpace(resolution.PreviewToken) &&
                !string.IsNullOrWhiteSpace(resolution.CommandUri) =>
                Success(BuildManagedDestinationPolicy(resolution), requestId),
            RadicationCompletionMode.WorkflowManagedDestination =>
                Failure(RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable, requestId, "idEstadoRadicado"),
            _ => Failure(RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, requestId, "idEstadoRadicado")
        };
    }

    private static RadicationCompletionModeResult ResolveMode(RadicationCompletionPolicyRecord record)
    {
        if (record.IdPlantilla <= 0 || record.IdTipoDocEntrante <= 0 || record.IdPlantillaTipoDocEntrante <= 0)
        {
            return RadicationCompletionModeResult.Error(RadicationCompletionPolicyErrorCatalog.NotConfigured);
        }

        if (record.IdPlantilla != record.IdPlantillaTipoDocEntrante)
        {
            return RadicationCompletionModeResult.Error(RadicationCompletionPolicyErrorCatalog.Conflict);
        }

        return record.UtilTipoModuloEnvio switch
        {
            2 when record.RequiereRespuesta == 1 => RadicationCompletionModeResult.Ok(RadicationCompletionMode.WorkflowManagedDestination),
            2 => RadicationCompletionModeResult.Ok(RadicationCompletionMode.WorkflowConnectorSelection),
            3 => RadicationCompletionModeResult.Ok(RadicationCompletionMode.CloseRadication),
            _ => RadicationCompletionModeResult.Error(RadicationCompletionPolicyErrorCatalog.NotConfigured)
        };
    }

    private static RadicationCompletionPolicyDto BuildClosePolicy()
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
                Operation = "CloseRadication"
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

    private static AppResponses<RadicationCompletionPolicyDto> Failure(
        string code,
        string requestId,
        string? field = null)
    {
        return RadicationCompletionPolicyErrorResponseFactory.Create<RadicationCompletionPolicyDto>(
            code,
            requestId,
            field);
    }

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

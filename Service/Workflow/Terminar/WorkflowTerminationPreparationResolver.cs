using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.Workflow.Terminar;

/// <summary>
/// Prepara terminaciones Normal/Final desde identidad y datos persistidos; incorpora DA únicamente para un envío inicial autorizado.
/// </summary>
/// <param name="currentUser">Claims autenticados que aportan alias autorizados.</param>
/// <param name="taskRepository">Lectura de la tarea activa y seleccionada.</param>
/// <param name="connectorResolver">Conectores canónicos y permisos efectivos.</param>
/// <param name="activityMetadataRepository">Metadatos y actividad final de la ruta.</param>
/// <param name="activityPolicyResolver">Política del destino seleccionado.</param>
/// <param name="destinationResolver">Resolución del propietario o grupo siguiente.</param>
/// <param name="virtualDestinationRepository">Destinos virtuales existentes de Workflow.</param>
/// <param name="requirementEvaluator">Validaciones documentales del conector.</param>
/// <param name="authorizationService">Identidad y autorización Workflow del actor.</param>
/// <param name="managedDestinationResolver">Preparación gestionada compatible, cuando está registrada.</param>
/// <param name="managedDestinationTokenService">Validación del token de destino gestionado.</param>
/// <param name="radicacionPreparationRepository">Preparación DA del modo gestionado existente.</param>
/// <param name="radicacionManualContextRepository">Lectura del vínculo y procedencia inicial para envío manual.</param>
public sealed class WorkflowTerminationPreparationResolver(
    ICurrentUserService currentUser,
    IWorkflowTerminationPreparationTaskRepository taskRepository,
    ITransitionConnectorResolver connectorResolver,
    IWorkflowActivityMetadataRepository activityMetadataRepository,
    IWorkflowActivityDestinationPolicyResolver activityPolicyResolver,
    IWorkflowSuccessorDestinationResolver destinationResolver,
    IWorkflowVirtualDestinationRepository virtualDestinationRepository,
    IWorkflowDocumentRequirementEvaluator requirementEvaluator,
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowManagedDestinationResolver? managedDestinationResolver = null,
    IManagedDestinationPreviewTokenService? managedDestinationTokenService = null,
    IWorkflowRadicacionPreparationRepository? radicacionPreparationRepository = null,
    IWorkflowRadicacionManualContextRepository? radicacionManualContextRepository = null)
    : IWorkflowTerminationPreparationResolver
{
    /// <summary>Valida selección, actor y conector y compone el plan manual o gestionado sin realizar escrituras.</summary>
    /// <param name="command">Intención enlazada por el servidor con identidad, versión y selección.</param>
    /// <param name="cancellationToken">Cancelación de la preparación.</param>
    /// <returns>Plan confiable o rechazo tipado con diagnóstico seguro disponible.</returns>
    public async Task<TrustedWorkflowTerminationPreparation> ResolveAsync(
        CompleteWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        var workflowAlias = currentUser.GetClaimValue("defaulaliaswf")?.Trim();
        if (string.IsNullOrWhiteSpace(workflowAlias)) return Unavailable();

        WorkflowPreviewIdentity? identity = null;
        if (!command.HasManagedDestinationSelection)
        {
            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized || authorization.Identity is null)
                return Failure(authorization.Status switch
                {
                    WorkflowPreviewAuthorizationStatus.Denied => WorkflowTerminationPreparationStatus.AccessDenied,
                    WorkflowPreviewAuthorizationStatus.UnexpectedFailure => WorkflowTerminationPreparationStatus.UnexpectedFailure,
                    _ => WorkflowTerminationPreparationStatus.ConfigurationIncomplete
                }) with { Diagnostic = authorization.Diagnostic };
            identity = authorization.Identity;
            if (identity.WorkflowUserId != command.WorkflowUserId)
                return Failure(WorkflowTerminationPreparationStatus.AccessDenied);
            workflowAlias = identity.WorkflowAlias;
        }
        var tasks = command.HasManagedDestinationSelection
            ? await taskRepository.FindActiveAsync(command.TaskId, workflowAlias, cancellationToken)
                .ConfigureAwait(false)
            : await taskRepository.FindSelectedActiveAsync(command.TaskId, workflowAlias, cancellationToken)
                .ConfigureAwait(false);
        if (tasks.Count == 0) return Failure(WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive, workflowAlias);
        if (tasks.Count != 1) return command.HasManagedDestinationSelection
            ? Unavailable() : Failure(WorkflowTerminationPreparationStatus.ConfigurationIncomplete);
        var task = tasks[0];
        var effectiveWorkflowUserId = ResolveEffectiveWorkflowUserId(task);
        if (effectiveWorkflowUserId is null || effectiveWorkflowUserId.Value != command.WorkflowUserId)
            return Failure(WorkflowTerminationPreparationStatus.AccessDenied);
        if (task.StateId != command.TokenVersion) return Failure(command.HasManagedDestinationSelection
            ? WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive
            : WorkflowTerminationPreparationStatus.ConcurrencyConflict, workflowAlias);
        if (command.HasManagedDestinationSelection)
        {
            return await ResolveManagedAsync(
                command, task, effectiveWorkflowUserId.Value, workflowAlias, cancellationToken)
                .ConfigureAwait(false);
        }
        if (!command.HasManualSelection || command.ConnectorId is not > 0) return Unavailable();

        var context = new TransitionResolutionContext(
            task.TaskId, effectiveWorkflowUserId.Value, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowActivityId : null,
            task.FlowId > 0 ? task.FlowId : null,
            identity!.WorkflowGroupId, workflowAlias) { StateId = task.StateId, RouteName = task.RouteName };
        var selection = await connectorResolver.ResolveSelectionAsync(context, cancellationToken).ConfigureAwait(false);
        if (selection.Status != TransitionConnectorSelectionStatus.Success)
            return Failure(selection.Status switch
            {
                TransitionConnectorSelectionStatus.AccessDenied => WorkflowTerminationPreparationStatus.AccessDenied,
                TransitionConnectorSelectionStatus.TaskNotFoundOrInactive => WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive,
                TransitionConnectorSelectionStatus.ConcurrencyConflict => WorkflowTerminationPreparationStatus.ConcurrencyConflict,
                TransitionConnectorSelectionStatus.ConfigurationIncomplete => WorkflowTerminationPreparationStatus.ConfigurationIncomplete,
                _ => WorkflowTerminationPreparationStatus.UnexpectedFailure
            }, workflowAlias) with { Diagnostic = selection.Diagnostic };
        var connectors = selection.Connectors;
        var matches = connectors.Where(value => value.Id == command.ConnectorId.Value).Take(2).ToArray();
        if (matches.Length != 1 || !matches[0].PermissionEffective)
            return Failure(WorkflowTerminationPreparationStatus.ConnectorUnavailable, workflowAlias);
        var connector = matches[0];

        var finalActivity = await activityMetadataRepository.ResolveFinalByRouteAsync(
            task.RouteId, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (finalActivity.Status == WorkflowFinalActivityResolutionStatus.Missing)
            return Failure(WorkflowTerminationPreparationStatus.FinalActivityMissing, workflowAlias);
        if (finalActivity.Status == WorkflowFinalActivityResolutionStatus.Ambiguous)
            return Failure(WorkflowTerminationPreparationStatus.FinalActivityAmbiguous, workflowAlias);

        var operation = connector.DestinationActivityId == finalActivity.Activity!.ActivityId
            ? WorkflowTransitionOperation.Final
            : WorkflowTransitionOperation.Normal;

        var radicacionManual = await PrepararEnvioInicialRadicacionAsync(
            task, identity!, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (radicacionManual.Fallo is not null) return radicacionManual.Fallo;

        if (operation == WorkflowTransitionOperation.Final)
        {
            var finalRequirementResult = await requirementEvaluator.EvaluateAsync(
                connector,
                new WorkflowDocumentRequirementContext(
                    task.TaskId, command.WorkflowUserId, connector.Id,
                    connector.DestinationActivityId, connector.Source),
                cancellationToken).ConfigureAwait(false);
            if (!finalRequirementResult.Allowed) return RequirementFailure(finalRequirementResult, workflowAlias);

            var finalState = new TrustedWorkflowStateInstruction(
                task.RouteId,
                finalActivity.Activity.ActivityId,
                WorkflowUserId: null,
                FlowId: 0,
                FlowActivityId: 0,
                FlowWorkflowUserId: 0,
                RecoveryState: 0,
                RadicacionActivityState: 0,
                StatePriority: 0,
                DataExtensionId: task.DataExtensionId)
            {
                Operation = WorkflowTransitionOperation.Final
            };

            return new TrustedWorkflowTerminationPreparation(
                WorkflowTerminationPreparationStatus.Ready,
                workflowAlias,
                radicacionManual.Alias,
                radicacionManual.Transicion is not null,
                context,
                false,
                null,
                radicacionManual.Transicion,
                finalRequirementResult.SatisfiedRequirements)
            {
                Operation = WorkflowTransitionOperation.Final,
                StateInstruction = finalState,
                EmailNotificationEnabled = connector.Rules.EmailNotificationEnabled
            };
        }

        var policy = await activityPolicyResolver.ResolveAsync(
            connector.DestinationActivityId, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (policy is null) return Unavailable();
        WorkflowSuccessorDestinationResult destination;
        var actividadEfectivaDestino = connector.DestinationActivityId;
        var usesVirtualDestination = policy.DestinationPolicy != WorkflowNormalDestinationPolicy.Ordinary;
        if (usesVirtualDestination)
        {
            var radicacionAlias = currentUser.GetClaimValue("defaulalias")?.Trim();
            if (string.IsNullOrWhiteSpace(radicacionAlias)) return Unavailable();
            var kind = policy.DestinationPolicy == WorkflowNormalDestinationPolicy.ResponsibleUser
                ? WorkflowVirtualDestinationKind.ResponsibleUser
                : WorkflowVirtualDestinationKind.FilingResponsibleUser;
            var resolved = await virtualDestinationRepository.ResolveAsync(
                kind, task.TaskId, task.RouteId, workflowAlias, radicacionAlias, cancellationToken)
                .ConfigureAwait(false);
            if (!resolved.IsReady)
                return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable);
            destination = new WorkflowSuccessorDestinationResult(
                WorkflowSuccessorDestinationStatus.Ready,
                resolved.WorkflowUserId,
                null);
            actividadEfectivaDestino = resolved.ActivityId;
            if (task.FlowId <= 0)
            {
                connector = connector with { DestinationActivityId = resolved.ActivityId };
            }
        }
        else
        {
            destination = await destinationResolver.ResolveOrdinaryAsync(
                connector, task.RouteId, workflowAlias, cancellationToken).ConfigureAwait(false);
            if (!destination.IsReady) return DestinationFailure(destination.Status);
        }

        var requirementResult = await requirementEvaluator.EvaluateAsync(
            connector,
            new WorkflowDocumentRequirementContext(
                task.TaskId, command.WorkflowUserId, connector.Id,
                connector.DestinationActivityId, connector.Source),
            cancellationToken).ConfigureAwait(false);
        if (!requirementResult.Allowed) return RequirementFailure(requirementResult, workflowAlias);

        var successor = new TrustedWorkflowSuccessorInstruction(
            task.RouteId,
            actividadEfectivaDestino,
            destination.WorkflowUserId,
            task.FlowId,
            connector.DestinationFlowActivityId ?? 0,
            destination.WorkflowUserId ?? 0,
            task.RecoveryState,
            0,
            task.StatePriority,
            task.DataExtensionId)
        {
            WorkflowGroupId = destination.WorkflowGroupId
        };

        return new TrustedWorkflowTerminationPreparation(
            WorkflowTerminationPreparationStatus.Ready,
            workflowAlias,
            radicacionManual.Alias,
            radicacionManual.Transicion is not null,
            context,
            false,
            successor,
            radicacionManual.Transicion,
            requirementResult.SatisfiedRequirements)
        {
            UsesVirtualDestinationPolicy = usesVirtualDestination,
            EmailNotificationEnabled = connector.Rules.EmailNotificationEnabled
        };
    }

    /// <summary>Acredita el primer estado y su vínculo DA antes de construir un plan manual; no modifica registros.</summary>
    /// <param name="task">Estado seleccionado cuya identidad y propietario ya fueron validados.</param>
    /// <param name="identity">Actor Workflow autorizado y su identidad Gestión.</param>
    /// <param name="workflowAlias">Alias Workflow confiable de la identidad.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas de contexto.</param>
    /// <returns>Alias y transición DA aplicables, ausencia explícita de actualización o rechazo diagnosticado.</returns>
    private async Task<(string? Alias, TrustedRadicacionStateTransition? Transicion,
        TrustedWorkflowTerminationPreparation? Fallo)> PrepararEnvioInicialRadicacionAsync(
        WorkflowTerminationPreparationTask task, WorkflowPreviewIdentity identity, string workflowAlias,
        CancellationToken cancellationToken)
    {
        if (radicacionManualContextRepository is null)
            return task.RadicacionActivityState == 0 ? (null, null, null)
                : (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionConfigurationInvalid, workflowAlias));
        var aliasDa = currentUser.GetClaimValue("defaulalias")?.Trim();
        if (string.IsNullOrWhiteSpace(aliasDa))
            return task.RadicacionActivityState == 0 ? (null, null, null)
                : (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionLinkMissing, workflowAlias));

        var vinculos = await radicacionManualContextRepository.ConsultarVinculosBasicosRadicacionAsync(
            task.TaskId, aliasDa, cancellationToken).ConfigureAwait(false);
        if (vinculos.Count == 0)
            return task.RadicacionActivityState == 0 ? (null, null, null)
                : (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionLinkMissing, workflowAlias));
        if (vinculos.Count != 1)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionLinkAmbiguous, workflowAlias));
        var vinculo = vinculos[0];
        var estados = await radicacionManualContextRepository.ConsultarPrimerosEstadosWorkflowAsync(
            task.TaskId, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (vinculo.Estado == 2 && task.RadicacionActivityState == 0 && estados.Count == 2
            && estados[0] < task.StateId && estados[1] <= task.StateId)
            return (null, null, null);
        if (estados.Count != 1 || estados[0] != task.StateId || task.RadicacionActivityState is not (0 or 1)
            || vinculo.IdTareaWorkflow != task.TaskId || vinculo.IdEstadoRadicado <= 0)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionInitialContextInvalid, workflowAlias));
        if (vinculo.Estado == 1)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionPending, workflowAlias));
        if (vinculo.Estado != 0)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionInitialContextInvalid, workflowAlias));
        var contextos = await radicacionManualContextRepository.ConsultarVinculosRadicacionAsync(
            task.TaskId, identity.ManagementUserId, aliasDa, cancellationToken).ConfigureAwait(false);
        if (contextos.Count == 0)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionLinkMissing, workflowAlias));
        if (contextos.Count != 1)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionLinkAmbiguous, workflowAlias));
        var contextoAutorizacion = contextos[0];
        if (contextoAutorizacion.IdEstadoRadicado != vinculo.IdEstadoRadicado
            || contextoAutorizacion.IdTareaWorkflow != vinculo.IdTareaWorkflow || contextoAutorizacion.Estado != vinculo.Estado)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionContextChanged, workflowAlias));
        vinculo = contextoAutorizacion;
        if (vinculo.IdRadicador <= 0 || vinculo.IdRadicadorDelActor != vinculo.IdRadicador
            || vinculo.IdGestionDelRadicador != identity.ManagementUserId || vinculo.PermisoRadicar != 1)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionOwnerMismatch, workflowAlias));

        var modalidad = RadicationCompletionPolicyRules.Evaluate(new RadicationCompletionPolicyRecord
        {
            IdPlantilla = vinculo.IdPlantilla, IdTipoDocEntrante = vinculo.IdTipoDocumento,
            IdPlantillaTipoDocEntrante = vinculo.IdPlantillaDelTipo,
            UtilTipoModuloEnvio = vinculo.ModuloEnvio, RequiereRespuesta = vinculo.RequiereRespuesta
        });
        if (modalidad.Mode != RadicationCompletionMode.WorkflowConnectorSelection
            || vinculo.IdPlantillaExistente != vinculo.IdPlantilla || vinculo.TipoDocumentoHabilitado != 1
            || vinculo.TipoTramite <= 0 || vinculo.RutaConfigurada != task.RouteId
            || identity.WorkflowRouteId != task.RouteId)
            return (null, null, CrearFalloContextoRadicacion(WorkflowFailureCause.RadicacionConfigurationInvalid, workflowAlias));

        return (aliasDa, new TrustedRadicacionStateTransition(vinculo.IdEstadoRadicado, task.TaskId, 0, 2)
        {
            ContextoInicialManual = new ContextoConfiableEnvioInicialRadicacion
            {
                Vinculo = vinculo with { }, IdEstadoWorkflowInicial = task.StateId,
                IdUsuarioGestion = identity.ManagementUserId
            }
        }, null);
    }

    /// <summary>Clasifica una condición DA conocida sin publicar identificadores ni textos del proveedor.</summary>
    /// <param name="causa">Motivo tipado comprobado al consultar el contexto.</param>
    /// <param name="aliasWorkflow">Alias autorizado que conserva el resultado de preparación.</param>
    /// <returns>Rechazo de acceso o configuración con diagnóstico técnico controlado.</returns>
    private static TrustedWorkflowTerminationPreparation CrearFalloContextoRadicacion(
        WorkflowFailureCause causa, string aliasWorkflow) =>
        Failure(causa == WorkflowFailureCause.RadicacionOwnerMismatch
            ? WorkflowTerminationPreparationStatus.AccessDenied
            : causa == WorkflowFailureCause.RadicacionContextChanged ? WorkflowTerminationPreparationStatus.ConcurrencyConflict
            : WorkflowTerminationPreparationStatus.ConfigurationIncomplete,
            aliasWorkflow) with { Diagnostic = new(WorkflowFailureOperation.ReadRadicacion, causa) };

    private async Task<TrustedWorkflowTerminationPreparation> ResolveManagedAsync(
        CompleteWorkflowTaskCommand command,
        WorkflowTerminationPreparationTask task,
        int effectiveWorkflowUserId,
        string workflowAlias,
        CancellationToken cancellationToken)
    {
        if (managedDestinationResolver is null
            || managedDestinationTokenService is null
            || radicacionPreparationRepository is null)
            return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable, workflowAlias);

        var managementUserValue = currentUser.GetClaimValue("usuarioid")?.Trim();
        var radicacionAlias = currentUser.GetClaimValue("defaulalias")?.Trim();
        if (!int.TryParse(managementUserValue, out var managementUserId)
            || managementUserId <= 0
            || string.IsNullOrWhiteSpace(radicacionAlias))
            return Failure(WorkflowTerminationPreparationStatus.AccessDenied, workflowAlias);

        var token = managedDestinationTokenService.Validate(command.ManagedDestinationPreviewToken!);
        var payload = token.Payload;
        if (!token.IsValid || payload is null
            || payload.TaskId != command.TaskId
            || payload.TokenVersion != command.TokenVersion
            || payload.ManagementActorId != managementUserId
            || payload.WorkflowActorId != effectiveWorkflowUserId
            || payload.RouteId != task.RouteId
            || payload.SourceActivityId != task.ActivityId
            || !string.Equals(payload.PolicyVersion, command.PolicyVersion, StringComparison.Ordinal))
            return Failure(WorkflowTerminationPreparationStatus.PreviewTokenInvalid, workflowAlias);

        var resolution = await managedDestinationResolver.ResolveAsync(
            new WorkflowManagedDestinationRequest(
                payload.RadicacionStateId,
                task.TaskId,
                task.StateId,
                managementUserId,
                effectiveWorkflowUserId,
                task.RouteId,
                task.ActivityId,
                task.FlowId > 0 ? task.FlowId : null,
                task.FlowId > 0 ? task.FlowActivityId : null,
                payload.TemplateId,
                radicacionAlias,
                workflowAlias,
                payload.PolicyVersion),
            cancellationToken).ConfigureAwait(false);
        if (!resolution.IsReady)
            return Failure(MapManagedFailure(resolution.Status), workflowAlias);
        if (resolution.Fingerprint != payload.Fingerprint
            || resolution.ResponseId != payload.ResponseId
            || resolution.DestinationWorkflowUserId != payload.DestinationWorkflowUserId
            || resolution.DestinationWorkflowGroupId != payload.DestinationWorkflowGroupId
            || resolution.DestinationActivityId != payload.DestinationActivityId)
            return Failure(WorkflowTerminationPreparationStatus.PreviewTokenInvalid, workflowAlias);

        var radicacion = await radicacionPreparationRepository.ResolveAsync(
            required: true,
            workflowTaskId: task.TaskId,
            expectedState: 0,
            targetState: 2,
            radicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (radicacion.Status != WorkflowRadicacionPreparationStatus.Ready
            || radicacion.Transition is null
            || radicacion.Transition.RadicacionStateId != payload.RadicacionStateId)
            return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable, workflowAlias);

        var plan = resolution.SuccessorPlan!;
        var successor = new TrustedWorkflowSuccessorInstruction(
            plan.RouteId,
            plan.ActivityId,
            plan.WorkflowUserId,
            plan.FlowId,
            plan.FlowActivityId,
            plan.FlowWorkflowUserId,
            task.RecoveryState,
            plan.RadicacionActivityState,
            task.StatePriority,
            task.DataExtensionId);
        var context = new TransitionResolutionContext(
            task.TaskId, effectiveWorkflowUserId, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowActivityId : null,
            task.FlowId > 0 ? task.FlowId : null,
            null, workflowAlias);

        var transition = radicacion.Transition with
        {
            ResponseId = resolution.ResponseId,
            WorkflowRouteId = resolution.RouteId,
            BindLegacyResponse = resolution.ResponseRequiresBinding
        };

        return new TrustedWorkflowTerminationPreparation(
            WorkflowTerminationPreparationStatus.Ready,
            workflowAlias,
            radicacionAlias,
            true,
            context,
            true,
            successor,
            transition,
            new HashSet<string>(StringComparer.Ordinal))
        {
            Kind = WorkflowTerminationPreparationKind.ManagedDestination,
            ManagedDestinationPlan = plan,
            EmailNotificationEnabled = false
        };
    }

    private static TrustedWorkflowTerminationPreparation DestinationFailure(
        WorkflowSuccessorDestinationStatus status) =>
        status == WorkflowSuccessorDestinationStatus.BalancingDeferred
            ? Failure(WorkflowTerminationPreparationStatus.DeferredOperation)
            : Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable);

    private static WorkflowTerminationPreparationStatus MapManagedFailure(
        WorkflowManagedDestinationStatus status) => status switch
        {
            WorkflowManagedDestinationStatus.ResponseRequired or
            WorkflowManagedDestinationStatus.ResponseAmbiguous or
            WorkflowManagedDestinationStatus.ResponseOwnershipMismatch =>
                WorkflowTerminationPreparationStatus.ResponseRequired,
            WorkflowManagedDestinationStatus.ResponseIncomplete =>
                WorkflowTerminationPreparationStatus.ResponseIncomplete,
            WorkflowManagedDestinationStatus.ApprovalPending =>
                WorkflowTerminationPreparationStatus.ResponseApprovalPending,
            _ => WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable
        };

    private static TrustedWorkflowTerminationPreparation RequirementFailure(
        WorkflowDocumentRequirementEvaluationResult result, string alias)
    {
        var configuration = result.Violations.Any(v => v.Code == "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE");
        var unsatisfied = result.Violations.Any(v => v.Code == "WORKFLOW_RULE_VALIDATION_FAILED");
        var relevant = result.Violations.OrderBy(v => v.Rule, StringComparer.Ordinal)
            .FirstOrDefault(v => v.Code == (configuration ? "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE" : "WORKFLOW_RULE_VALIDATION_FAILED"));
        var cause = relevant is not null && result.FailureCauses.TryGetValue(relevant.Rule, out var reason)
            ? reason : !configuration && unsatisfied ? WorkflowFailureCause.Unsatisfied : WorkflowFailureCause.InvalidEvaluation;
        return Failure(configuration || !unsatisfied
            ? WorkflowTerminationPreparationStatus.ConfigurationIncomplete
            : WorkflowTerminationPreparationStatus.RuleValidationFailed, alias) with
        {
            RuleViolations = result.Violations.ToArray(),
            Diagnostic = new(WorkflowFailureOperation.EvaluateDocumentRequirements, cause)
        };
    }

    private static TrustedWorkflowTerminationPreparation Unavailable() =>
        Failure(WorkflowTerminationPreparationStatus.PreparationUnavailable);

    private static TrustedWorkflowTerminationPreparation Failure(
        WorkflowTerminationPreparationStatus status,
        string workflowAlias = "") => new(
        status,
        workflowAlias,
        null,
        false,
        new TransitionResolutionContext(0, 0, 0, 0, null, null, null, null),
        false,
        null,
        null,
        new HashSet<string>(StringComparer.Ordinal));

    private static int? ResolveEffectiveWorkflowUserId(WorkflowTerminationPreparationTask task)
    {
        if (task.FlowId > 0 && task.FlowWorkflowUserId > 0)
        {
            if (task.WorkflowUserId is > 0 && task.WorkflowUserId.Value != task.FlowWorkflowUserId)
            {
                return null;
            }

            return task.FlowWorkflowUserId;
        }

        return task.WorkflowUserId is > 0 ? task.WorkflowUserId.Value : null;
    }
}

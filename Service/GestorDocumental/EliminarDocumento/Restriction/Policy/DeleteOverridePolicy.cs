using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy
{
    public sealed class DeleteOverridePolicy : IDeleteOverridePolicy
    {
        private static readonly ISet<string> KnownRules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            DeleteRestrictionCode.DeleteNotFound,
            DeleteRestrictionCode.DeleteAlreadyRemoved,
            DeleteRestrictionCode.SharedActive,
            DeleteRestrictionCode.ProductionRadicadoActive,
            DeleteRestrictionCode.ForbiddenOwner,
            DeleteRestrictionCode.WorkflowBlocked,
            DeleteRestrictionCode.RadicadoInventoryBlocked,
            DeleteRestrictionCode.ExpedienteBlocked,
            DeleteRestrictionCode.SignedDocumentBlocked,
            DeleteRestrictionCode.SignedVersionsBlocked,
            DeleteRestrictionCode.SnapshotInconsistent,
            DeleteRestrictionCode.DbInconsistentState
        };

        private static readonly ISet<string> NeverOverride = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            DeleteRestrictionCode.DeleteNotFound,
            DeleteRestrictionCode.DeleteAlreadyRemoved,
            DeleteRestrictionCode.SharedActive,
            DeleteRestrictionCode.ProductionRadicadoActive,
            DeleteRestrictionCode.WorkflowBlocked,
            DeleteRestrictionCode.ExpedienteBlocked,
            DeleteRestrictionCode.SnapshotInconsistent,
            DeleteRestrictionCode.DbInconsistentState
        };

        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;
        private readonly ILogger<DeleteOverridePolicy> _logger;

        public DeleteOverridePolicy(
            IStorageDeleteRestrictionDataProvider dataProvider,
            ILogger<DeleteOverridePolicy> logger)
        {
            _dataProvider = dataProvider;
            _logger = logger;
        }

        public async Task<DeleteOverrideDecision> CanOverrideAsync(
            string ruleCode,
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            var started = Stopwatch.StartNew();
            var normalizedRuleCode = ruleCode?.Trim() ?? string.Empty;
            var sourceModule = string.Empty;

            try
            {
                var runtimeDecision = ValidateRuntimeInput(normalizedRuleCode, context, out sourceModule);
                if (runtimeDecision != null)
                {
                    LogDecision(runtimeDecision, context, started.ElapsedMilliseconds, LogLevel.Warning);
                    return runtimeDecision;
                }

                _logger.LogInformation(
                    "Delete override requested requestId={RequestId} sourceModule={SourceModule} ruleCode={RuleCode} usuarioId={UsuarioId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    sourceModule,
                    normalizedRuleCode,
                    context.UsuarioId,
                    context.IdAlmacen,
                    context.NombreGabinete);

                if (NeverOverride.Contains(normalizedRuleCode))
                {
                    var neverDecision = DeleteOverrideDecision.Deny(
                        normalizedRuleCode,
                        sourceModule,
                        "never_override");
                    LogDecision(neverDecision, context, started.ElapsedMilliseconds, LogLevel.Information);
                    return neverDecision;
                }

                var decision = await EvaluateOverrideAsync(
                    normalizedRuleCode,
                    context,
                    sourceModule,
                    cancellationToken);
                LogDecision(decision, context, started.ElapsedMilliseconds, LogLevel.Information);
                return decision;
            }
            catch (Exception ex)
            {
                var fallback = DeleteOverrideDecision.Deny(
                    normalizedRuleCode,
                    sourceModule,
                    "policy_exception");
                _logger.LogError(
                    ex,
                    "Delete override policy exception requestId={RequestId} sourceModule={SourceModule} ruleCode={RuleCode} usuarioId={UsuarioId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} durationMs={DurationMs}",
                    context?.RequestId,
                    sourceModule,
                    normalizedRuleCode,
                    context?.UsuarioId,
                    context?.IdAlmacen,
                    context?.NombreGabinete,
                    started.ElapsedMilliseconds);
                return fallback;
            }
        }

        private static DeleteOverrideDecision? ValidateRuntimeInput(
            string ruleCode,
            StorageDeleteRestrictionContext? context,
            out string sourceModule)
        {
            sourceModule = string.Empty;

            if (string.IsNullOrWhiteSpace(ruleCode))
            {
                return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "rule_code_required");
            }

            if (!KnownRules.Contains(ruleCode))
            {
                return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "rule_code_unknown");
            }

            if (context == null)
            {
                return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "context_required");
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "request_id_required");
            }

            if (!DeleteSourceModuleCatalog.TryNormalize(context.SourceModule, out sourceModule))
            {
                sourceModule = context.SourceModule?.Trim() ?? string.Empty;
                return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "source_module_invalid");
            }

            return null;
        }

        private async Task<DeleteOverrideDecision> EvaluateOverrideAsync(
            string ruleCode,
            StorageDeleteRestrictionContext context,
            string sourceModule,
            CancellationToken cancellationToken)
        {
            if (ruleCode.Equals(DeleteRestrictionCode.RadicadoInventoryBlocked, StringComparison.OrdinalIgnoreCase))
            {
                if (!sourceModule.Equals(DeleteSourceModuleCatalog.GdProduccion, StringComparison.OrdinalIgnoreCase))
                {
                    return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "radicado_inventory_requires_produccion");
                }

                var nombreGabinete = context.Snapshot?.NombreGabinete;
                if (string.IsNullOrWhiteSpace(nombreGabinete))
                {
                    nombreGabinete = context.NombreGabinete;
                }

                if (string.IsNullOrWhiteSpace(nombreGabinete))
                {
                    return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "nombre_gabinete_required");
                }

                if (!_dataProvider.TryGetIdUsuarioDa(out var idUsuarioDa))
                {
                    return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "id_usuario_da_required");
                }

                var hasMasterDelete = await _dataProvider.HasMasterDeleteByGabineteAsync(
                    idUsuarioDa,
                    nombreGabinete,
                    context.DefaultDbAlias,
                    cancellationToken);

                return hasMasterDelete
                    ? DeleteOverrideDecision.Allow(ruleCode, sourceModule, DeletePermissionCode.MasterEliminarRegistro, "permission_granted")
                    : DeleteOverrideDecision.Deny(ruleCode, sourceModule, "permission_missing");
            }

            if (ruleCode.Equals(DeleteRestrictionCode.SignedDocumentBlocked, StringComparison.OrdinalIgnoreCase)
                || ruleCode.Equals(DeleteRestrictionCode.SignedVersionsBlocked, StringComparison.OrdinalIgnoreCase))
            {
                return _dataProvider.HasPermission(DeletePermissionCode.FirmaMasterEliminaDocumento)
                    ? DeleteOverrideDecision.Allow(ruleCode, sourceModule, DeletePermissionCode.FirmaMasterEliminaDocumento, "permission_granted")
                    : DeleteOverrideDecision.Deny(ruleCode, sourceModule, "permission_missing");
            }

            return DeleteOverrideDecision.Deny(ruleCode, sourceModule, "default_deny");
        }

        private void LogDecision(
            DeleteOverrideDecision decision,
            StorageDeleteRestrictionContext? context,
            long durationMs,
            LogLevel level)
        {
            _logger.Log(
                level,
                "Delete override decision requestId={RequestId} sourceModule={SourceModule} ruleCode={RuleCode} permissionCode={PermissionCode} overrideRequested={OverrideRequested} overrideGranted={OverrideGranted} overrideDenied={OverrideDenied} decisionReason={DecisionReason} usuarioId={UsuarioId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} durationMs={DurationMs}",
                context?.RequestId,
                decision.SourceModule,
                decision.RuleCode,
                decision.PermissionCode,
                true,
                decision.Allowed,
                !decision.Allowed,
                decision.Reason,
                context?.UsuarioId,
                context?.IdAlmacen,
                context?.NombreGabinete,
                durationMs);
        }
    }
}

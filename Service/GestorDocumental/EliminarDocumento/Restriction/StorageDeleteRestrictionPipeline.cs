using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction
{
    public sealed class StorageDeleteRestrictionPipeline : IStorageDeleteRestrictionPipeline
    {
        private const string RuntimeInvalidCode = "DELETE_RUNTIME_INVALID";
        private const string RuleFailedCode = "DELETE_RULE_EXECUTION_FAILED";

        private readonly IReadOnlyList<IStorageDeleteRestriction> _rules;
        private readonly ILogger<StorageDeleteRestrictionPipeline> _logger;

        public StorageDeleteRestrictionPipeline(
            IEnumerable<IStorageDeleteRestriction> rules,
            ILogger<StorageDeleteRestrictionPipeline> logger)
        {
            _rules = rules.OrderBy(r => r.Order).ToList();
            _logger = logger;
        }

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            var startedAt = Stopwatch.StartNew();
            var errors = ValidateRuntime(context);
            if (errors.Count > 0)
            {
                _logger.LogWarning(
                    "Delete restriction runtime invalid requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId} errorCount={ErrorCount}",
                    context?.RequestId,
                    context?.IdAlmacen,
                    context?.UsuarioId,
                    errors.Count);

                return StorageDeleteRestrictionResult.Block(errors);
            }

            _logger.LogInformation(
                "Delete restriction pipeline start requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId} rules={RuleCount}",
                context!.RequestId,
                context.IdAlmacen,
                context.UsuarioId,
                _rules.Count);

            var aggregatedErrors = new List<StorageDeleteRestrictionError>();
            foreach (var rule in _rules)
            {
                var swRule = Stopwatch.StartNew();
                try
                {
                    var ruleResult = await rule.EvaluateAsync(context, cancellationToken);
                    if (ruleResult?.CanDelete == false && ruleResult.Errors.Count > 0)
                    {
                        aggregatedErrors.AddRange(ruleResult.Errors);
                    }

                    _logger.LogInformation(
                        "Delete restriction rule evaluated requestId={RequestId} idAlmacen={IdAlmacen} ruleCode={RuleCode} ruleOrder={RuleOrder} canDelete={CanDelete} errorCount={ErrorCount} durationMs={DurationMs}",
                        context.RequestId,
                        context.IdAlmacen,
                        rule.Code,
                        rule.Order,
                        ruleResult?.CanDelete ?? false,
                        ruleResult?.Errors.Count ?? 0,
                        swRule.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Delete restriction rule failed requestId={RequestId} idAlmacen={IdAlmacen} ruleCode={RuleCode} ruleOrder={RuleOrder}",
                        context.RequestId,
                        context.IdAlmacen,
                        rule.Code,
                        rule.Order);

                    aggregatedErrors.Add(new StorageDeleteRestrictionError
                    {
                        Code = RuleFailedCode,
                        Message = $"Regla '{rule.Code}' falló durante la evaluación",
                        Type = "Exception",
                        Field = "delete",
                        Order = rule.Order,
                        RuleName = rule.GetType().Name
                    });
                }
            }

            startedAt.Stop();
            var canDelete = aggregatedErrors.Count == 0;
            _logger.LogInformation(
                "Delete restriction pipeline completed requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId} canDelete={CanDelete} errorCount={ErrorCount} durationMs={DurationMs}",
                context.RequestId,
                context.IdAlmacen,
                context.UsuarioId,
                canDelete,
                aggregatedErrors.Count,
                startedAt.ElapsedMilliseconds);

            return canDelete
                ? StorageDeleteRestrictionResult.Allow()
                : StorageDeleteRestrictionResult.Block(aggregatedErrors);
        }

        private static List<StorageDeleteRestrictionError> ValidateRuntime(StorageDeleteRestrictionContext context)
        {
            var errors = new List<StorageDeleteRestrictionError>();
            if (context == null)
            {
                errors.Add(RuntimeError("context", "Context requerido"));
                return errors;
            }

            if (context.IdAlmacen <= 0)
            {
                errors.Add(RuntimeError("idAlmacen", "IdAlmacen inválido"));
            }

            if (context.UsuarioId <= 0)
            {
                errors.Add(RuntimeError("usuarioid", "UsuarioId inválido"));
            }

            if (string.IsNullOrWhiteSpace(context.NombreGabinete))
            {
                errors.Add(RuntimeError("nombreGabinete", "NombreGabinete requerido"));
            }

            if (!DeleteSourceModuleCatalog.TryNormalize(context.SourceModule, out _))
            {
                errors.Add(RuntimeError("sourceModule", "SourceModule invalido"));
            }

            if (string.IsNullOrWhiteSpace(context.DefaultDbAlias))
            {
                errors.Add(RuntimeError("defaulalias", "DefaultDbAlias requerido"));
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                errors.Add(RuntimeError("requestId", "RequestId requerido"));
            }

            return errors;
        }

        private static StorageDeleteRestrictionError RuntimeError(string field, string message)
        {
            return new StorageDeleteRestrictionError
            {
                Code = RuntimeInvalidCode,
                Field = field,
                Message = message,
                Type = "Validation",
                Order = 0,
                RuleName = nameof(StorageDeleteRestrictionPipeline)
            };
        }
    }
}

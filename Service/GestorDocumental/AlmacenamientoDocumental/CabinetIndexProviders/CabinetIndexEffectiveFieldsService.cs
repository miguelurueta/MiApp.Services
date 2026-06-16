using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class CabinetIndexEffectiveFieldsService : ICabinetIndexEffectiveFieldsService
    {
        private readonly ICabinetIndexFieldOwnershipPolicy _ownershipPolicy;
        private readonly ILogger<CabinetIndexEffectiveFieldsService> _logger;

        public CabinetIndexEffectiveFieldsService(
            ICabinetIndexFieldOwnershipPolicy ownershipPolicy,
            ILogger<CabinetIndexEffectiveFieldsService>? logger = null)
        {
            _ownershipPolicy = ownershipPolicy;
            _logger = logger ?? NullLogger<CabinetIndexEffectiveFieldsService>.Instance;
        }

        public CabinetIndexEffectiveFieldsResult Build(
            StorageContext context,
            StorageCabinetIndexResolution? resolution,
            StorageCabinetIndexProviderPolicy? policy)
        {
            if (context?.Command == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "StorageContext.Command requerido");
            }

            var warnings = new List<string>();
            var conflicts = 0;
            var effective = new Dictionary<string, StorageIndexFieldInputModel>(StringComparer.OrdinalIgnoreCase);
            var seedIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var providerIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seedFieldsCount = context.Command.StorageCamposIndexacion?.Count ?? 0;
            var providerFieldsCount = resolution?.Fields?.Count ?? 0;
            var sw = Stopwatch.StartNew();

            _logger.LogInformation(
                "CabinetIndex merge started requestId={RequestId} usuarioId={UsuarioId} providerName={ProviderName} cabinetName={CabinetName} sourceModule={SourceModule} seedFields={SeedFields} providerFields={ProviderFields}",
                context.RequestId,
                context.UsuarioId,
                policy?.ProviderName ?? resolution?.ProviderName,
                context.NombreGabinete ?? resolution?.CabinetName,
                policy?.SourceModule ?? resolution?.SourceModule,
                seedFieldsCount,
                providerFieldsCount);

            _logger.LogInformation(
                "CabinetIndex ownership policy loaded requestId={RequestId} providerName={ProviderName} ownershipRules={OwnershipRules}",
                context.RequestId,
                policy?.ProviderName ?? resolution?.ProviderName,
                policy?.FieldOwnership.Count ?? 0);

            foreach (var field in context.Command.StorageCamposIndexacion ?? Array.Empty<StorageIndexFieldInputModel>())
            {
                var logicalName = NormalizeLogicalName(field.NombreCampo);
                if (string.IsNullOrWhiteSpace(logicalName))
                {
                    _logger.LogError(
                        "CabinetIndex merge validation fail requestId={RequestId} errorCode={ErrorCode} metaStatus={MetaStatus}",
                        context.RequestId,
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "validation");
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "Campo seed sin nombre logico");
                }

                if (!seedIdentities.Add(logicalName))
                {
                    _logger.LogError(
                        "CabinetIndex duplicate seed field requestId={RequestId} field={Field} errorCode={ErrorCode} metaStatus={MetaStatus}",
                        context.RequestId,
                        logicalName,
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "validation");
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        $"Campo seed duplicado: {logicalName}");
                }

                effective[logicalName] = new StorageIndexFieldInputModel
                {
                    NombreCampo = logicalName,
                    Valor = field.Valor,
                    EsObligatorio = field.EsObligatorio
                };
            }

            foreach (var providerField in resolution?.Fields ?? Array.Empty<StorageCabinetIndexField>())
            {
                var logicalName = NormalizeLogicalName(providerField.LogicalName);
                if (string.IsNullOrWhiteSpace(logicalName))
                {
                    _logger.LogError(
                        "CabinetIndex merge validation fail requestId={RequestId} errorCode={ErrorCode} metaStatus={MetaStatus}",
                        context.RequestId,
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "validation");
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "Campo provider sin nombre logico");
                }

                if (!providerIdentities.Add(logicalName))
                {
                    _logger.LogError(
                        "CabinetIndex duplicate provider field requestId={RequestId} field={Field} errorCode={ErrorCode} metaStatus={MetaStatus}",
                        context.RequestId,
                        logicalName,
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        "validation");
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        $"Campo provider duplicado: {logicalName}");
                }

                var providerDto = new StorageIndexFieldInputModel
                {
                    NombreCampo = logicalName,
                    Valor = providerField.Value,
                    EsObligatorio = providerField.IsRequired
                };

                if (!effective.TryGetValue(logicalName, out var requestField))
                {
                    effective[logicalName] = providerDto;
                    continue;
                }

                if (string.Equals(requestField.Valor, providerDto.Valor, StringComparison.Ordinal))
                {
                    effective[logicalName] = MergeFlags(requestField, providerDto);
                    continue;
                }

                conflicts++;
                var strategy = _ownershipPolicy.Resolve(logicalName, policy);
                ApplyConflict(logicalName, requestField, providerDto, strategy, effective, warnings);
            }

            if (effective.Count == 0)
            {
                _logger.LogError(
                    "CabinetIndex effective fields empty requestId={RequestId} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    context.RequestId,
                    CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                    "validation");
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                    "Campos efectivos vacios");
            }

            var missingRequired = effective.Values.FirstOrDefault(field =>
                field.EsObligatorio && string.IsNullOrWhiteSpace(field.Valor));
            if (missingRequired != null)
            {
                _logger.LogError(
                    "CabinetIndex required field missing requestId={RequestId} field={Field} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    context.RequestId,
                    missingRequired.NombreCampo,
                    CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                    "validation");
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                    $"Campo obligatorio vacio: {missingRequired.NombreCampo}");
            }

            if (warnings.Count > 0)
            {
                _logger.LogWarning(
                    "CabinetIndex merge warnings requestId={RequestId} usuarioId={UsuarioId} providerName={ProviderName} cabinetName={CabinetName} sourceModule={SourceModule} seedFields={SeedFields} providerFields={ProviderFields} effectiveFields={EffectiveFields} warningsCount={WarningsCount} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    context.RequestId,
                    context.UsuarioId,
                    policy?.ProviderName ?? resolution?.ProviderName,
                    context.NombreGabinete ?? resolution?.CabinetName,
                    policy?.SourceModule ?? resolution?.SourceModule,
                    seedFieldsCount,
                    providerFieldsCount,
                    effective.Count,
                    warnings.Count,
                    sw.ElapsedMilliseconds,
                    string.Empty,
                    "warning");
            }

            _logger.LogInformation(
                "CabinetIndex merge completed requestId={RequestId} usuarioId={UsuarioId} providerName={ProviderName} cabinetName={CabinetName} sourceModule={SourceModule} seedFields={SeedFields} providerFields={ProviderFields} effectiveFields={EffectiveFields} warningsCount={WarningsCount} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                context.RequestId,
                context.UsuarioId,
                policy?.ProviderName ?? resolution?.ProviderName,
                context.NombreGabinete ?? resolution?.CabinetName,
                policy?.SourceModule ?? resolution?.SourceModule,
                seedFieldsCount,
                providerFieldsCount,
                effective.Count,
                warnings.Count,
                sw.ElapsedMilliseconds,
                string.Empty,
                "ok");

            return new CabinetIndexEffectiveFieldsResult
            {
                StorageFields = effective.Values.ToList(),
                Warnings = warnings,
                OwnershipConflicts = conflicts
            };
        }

        private static string NormalizeLogicalName(string? logicalName)
        {
            return logicalName?.Trim() ?? string.Empty;
        }

        private static StorageIndexFieldInputModel MergeFlags(StorageIndexFieldInputModel requestField, StorageIndexFieldInputModel providerField)
        {
            return new StorageIndexFieldInputModel
            {
                NombreCampo = requestField.NombreCampo,
                Valor = requestField.Valor,
                EsObligatorio = requestField.EsObligatorio || providerField.EsObligatorio
            };
        }

        private static void ApplyConflict(
            string logicalName,
            StorageIndexFieldInputModel requestField,
            StorageIndexFieldInputModel providerField,
            CabinetIndexFieldOwnershipStrategy strategy,
            IDictionary<string, StorageIndexFieldInputModel> effective,
            ICollection<string> warnings)
        {
            switch (strategy)
            {
                case CabinetIndexFieldOwnershipStrategy.FrontendOwned:
                case CabinetIndexFieldOwnershipStrategy.WarnAndKeepRequest:
                    warnings.Add($"Ownership conflict en {logicalName}: conserva request");
                    effective[logicalName] = MergeFlags(requestField, requestField);
                    break;
                case CabinetIndexFieldOwnershipStrategy.ProviderOwned:
                case CabinetIndexFieldOwnershipStrategy.WarnAndKeepProvider:
                    warnings.Add($"Ownership conflict en {logicalName}: conserva provider");
                    effective[logicalName] = providerField;
                    break;
                case CabinetIndexFieldOwnershipStrategy.ProviderOwnedWhenSourceExists:
                    if (string.IsNullOrWhiteSpace(providerField.Valor))
                    {
                        warnings.Add($"Ownership conflict en {logicalName}: provider sin valor, conserva request");
                        effective[logicalName] = requestField;
                    }
                    else
                    {
                        warnings.Add($"Ownership conflict en {logicalName}: conserva provider");
                        effective[logicalName] = providerField;
                    }
                    break;
                case CabinetIndexFieldOwnershipStrategy.FailOnConflict:
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                        $"Conflicto no permitido en campo {logicalName}");
                default:
                    warnings.Add($"Ownership conflict en {logicalName}: conserva request por defecto");
                    effective[logicalName] = requestField;
                    break;
            }
        }
    }
}

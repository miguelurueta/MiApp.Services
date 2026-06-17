using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;
namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class CabinetIndexResolutionPoint : ICabinetIndexResolutionPoint
    {
        private readonly ILogger<CabinetIndexResolutionPoint> _logger;
        private readonly ICabinetIndexSeedEnvelopeValidationService _seedValidationService;
        private readonly ICabinetIndexProviderExecutionContextBuilder _executionContextBuilder;
        private readonly IStorageCabinetIndexPolicyResolver _policyResolver;
        private readonly IStorageCabinetIndexProviderResolver _providerResolver;
        private readonly ICabinetIndexValidationService _validationService;
        private readonly ICabinetIndexEffectiveFieldsService _effectiveFieldsService;
        private readonly IStorageGabineteMetadataProvider _metadataProvider;

        public CabinetIndexResolutionPoint(
            ILogger<CabinetIndexResolutionPoint> logger,
            ICabinetIndexSeedEnvelopeValidationService seedValidationService,
            ICabinetIndexProviderExecutionContextBuilder executionContextBuilder,
            IStorageCabinetIndexPolicyResolver policyResolver,
            IStorageCabinetIndexProviderResolver providerResolver,
            ICabinetIndexValidationService validationService,
            ICabinetIndexEffectiveFieldsService effectiveFieldsService,
            IStorageGabineteMetadataProvider metadataProvider)
        {
            _logger = logger;
            _seedValidationService = seedValidationService;
            _executionContextBuilder = executionContextBuilder;
            _policyResolver = policyResolver;
            _providerResolver = providerResolver;
            _validationService = validationService;
            _effectiveFieldsService = effectiveFieldsService;
            _metadataProvider = metadataProvider;
        }

        public async Task ResolveAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var sw = Stopwatch.StartNew();
            var seed = context.StorageCabinetIndexSeed ?? context.Command?.StorageCabinetIndexSeed;
            if (seed == null)
            {
                var noSeedResult = _effectiveFieldsService.Build(context, null, null);
                context.StorageEffectiveCamposIndexacion = noSeedResult.StorageFields;

                _logger.LogInformation(
                    "CabinetIndex seed ausente requestId={RequestId} nombreGabinete={NombreGabinete} fieldsInputCount={FieldsInputCount} effectiveFieldsCount={EffectiveFieldsCount} durationMs={DurationMs}",
                    context.RequestId,
                    context.NombreGabinete,
                    context.Command?.StorageCamposIndexacion?.Count ?? 0,
                    context.StorageEffectiveCamposIndexacion.Count,
                    sw.ElapsedMilliseconds);
                return;
            }

            _seedValidationService.Validate(context);
            var policy = _policyResolver.Resolve(context);
            _seedValidationService.Validate(context, policy);
            context.CabinetIndexProviderContext = _executionContextBuilder.Build(context, policy);

            var provider = _providerResolver.Resolve(policy);
            var resolution = await provider.BuildAsync(context.CabinetIndexProviderContext);
            resolution = await FilterProviderFieldsByTargetMetadataAsync(context, resolution);
            _validationService.Validate(context, resolution);

            var effectiveFields = _effectiveFieldsService.Build(context, resolution, policy);
            context.CabinetIndexResolution = resolution;
            context.StorageEffectiveCamposIndexacion = effectiveFields.StorageFields;

            if (effectiveFields.Warnings.Count > 0 || resolution.Warnings.Count > 0)
            {
                _logger.LogWarning(
                    "CabinetIndex warnings requestId={RequestId} providerKey={ProviderKey} providerName={ProviderName} warningsCount={WarningsCount} ownershipConflicts={OwnershipConflicts}",
                    context.RequestId,
                    policy.ProviderKey,
                    provider.ProviderName,
                    effectiveFields.Warnings.Count + resolution.Warnings.Count,
                    effectiveFields.OwnershipConflicts);
            }

            _logger.LogInformation(
                "CabinetIndex resuelto requestId={RequestId} nombreGabinete={NombreGabinete} sourceModule={SourceModule} providerKey={ProviderKey} providerName={ProviderName} providerVersion={ProviderVersion} payloadVersion={PayloadVersion} fieldsInputCount={FieldsInputCount} providerFieldsCount={ProviderFieldsCount} effectiveFieldsCount={EffectiveFieldsCount} warningsCount={WarningsCount} ownershipConflicts={OwnershipConflicts} durationMs={DurationMs}",
                context.RequestId,
                context.NombreGabinete,
                seed.SourceModule,
                policy.ProviderKey,
                provider.ProviderName,
                provider.ProviderVersion,
                seed.Version,
                context.Command?.StorageCamposIndexacion?.Count ?? 0,
                resolution.Fields.Count,
                context.StorageEffectiveCamposIndexacion.Count,
                effectiveFields.Warnings.Count + resolution.Warnings.Count,
                effectiveFields.OwnershipConflicts,
                sw.ElapsedMilliseconds);
        }

        private async Task<StorageCabinetIndexResolution?> FilterProviderFieldsByTargetMetadataAsync(
            StorageContext context,
            StorageCabinetIndexResolution? resolution)
        {
            if (resolution?.Fields == null || resolution.Fields.Count == 0)
            {
                return resolution;
            }

            var metadata = await _metadataProvider.GetFieldsAsync(context.NombreGabinete, context.DefaultDbAlias);
            if (metadata == null || metadata.Count == 0)
            {
                return resolution;
            }

            var metadataNames = metadata
                .Where(field => !string.IsNullOrWhiteSpace(field.FieldName))
                .Select(field => field.FieldName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var fields = resolution.Fields
                .Where(field => metadataNames.Contains(field.LogicalName))
                .ToList();

            var skipped = resolution.Fields.Count - fields.Count;
            if (skipped <= 0)
            {
                return resolution;
            }

            _logger.LogWarning(
                "CabinetIndex provider fields skipped by target metadata requestId={RequestId} nombreGabinete={NombreGabinete} providerName={ProviderName} skippedFields={SkippedFields}",
                context.RequestId,
                context.NombreGabinete,
                resolution.ProviderName,
                skipped);

            return new StorageCabinetIndexResolution
            {
                ProviderName = resolution.ProviderName,
                ProviderVersion = resolution.ProviderVersion,
                CabinetName = resolution.CabinetName,
                SourceModule = resolution.SourceModule,
                Fields = fields,
                Warnings = resolution.Warnings,
                ResolvedExpediente = resolution.ResolvedExpediente,
                SourceTrace = resolution.SourceTrace
            };
        }
    }
}

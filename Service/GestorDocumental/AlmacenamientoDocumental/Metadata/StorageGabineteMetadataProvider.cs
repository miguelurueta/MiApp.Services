using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.GabineteMetadata;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public sealed class StorageGabineteMetadataProvider : IStorageGabineteMetadataProvider
    {
        private const int DefaultCacheTtlMinutes = 30;
        private readonly IStorageGabineteMetadataRepository _repository;
        private readonly IMemoryCache _memoryCache;
        private readonly StorageMetadataOptions _options;
        private readonly ILogger<StorageGabineteMetadataProvider> _logger;

        public StorageGabineteMetadataProvider(
            IStorageGabineteMetadataRepository repository,
            IMemoryCache memoryCache,
            IOptions<StorageMetadataOptions> options,
            ILogger<StorageGabineteMetadataProvider> logger)
        {
            _repository = repository;
            _memoryCache = memoryCache;
            _options = options.Value ?? new StorageMetadataOptions();
            _logger = logger;
        }

        public async Task<IReadOnlyList<GabineteFieldMetadata>> GetFieldsAsync(string nombreGabinete, string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                return [];
            }

            var cacheKey = BuildCacheKey(nombreGabinete, defaultDbAlias);
            if (_memoryCache.TryGetValue(cacheKey, out IReadOnlyList<GabineteFieldMetadata>? cached) && cached != null)
            {
                _logger.LogInformation(
                    "Metadata gabinete cache hit alias={Alias} nombreGabinete={NombreGabinete}",
                    defaultDbAlias,
                    nombreGabinete);
                return cached;
            }

            _logger.LogInformation(
                "Metadata gabinete cache miss alias={Alias} nombreGabinete={NombreGabinete}",
                defaultDbAlias,
                nombreGabinete);

            var fields = await _repository.GetIndexableFieldsAsync(nombreGabinete, defaultDbAlias);
            var normalized = fields.Select(NormalizeTypeMetadata).ToList();

            if (_options.ValidatePhysicalSchema)
            {
                normalized = await ValidateAgainstPhysicalSchemaAsync(
                    normalized,
                    nombreGabinete,
                    defaultDbAlias);
            }

            var cacheTtlMinutes = _options.CacheTtlMinutes > 0
                ? _options.CacheTtlMinutes
                : DefaultCacheTtlMinutes;

            _memoryCache.Set(
                cacheKey,
                normalized,
                TimeSpan.FromMinutes(cacheTtlMinutes));

            _logger.LogInformation(
                "Metadata gabinete resuelta alias={Alias} nombreGabinete={NombreGabinete}",
                defaultDbAlias,
                nombreGabinete);

            return normalized;
        }

        private static string BuildCacheKey(string nombreGabinete, string alias)
        {
            return $"storage-metadata::{alias.Trim().ToUpperInvariant()}::{nombreGabinete.Trim().ToUpperInvariant()}";
        }

        private async Task<List<GabineteFieldMetadata>> ValidateAgainstPhysicalSchemaAsync(
            IReadOnlyList<GabineteFieldMetadata> fields,
            string nombreGabinete,
            string defaultDbAlias)
        {
            var physicalColumns = await _repository.GetPhysicalColumnsAsync(nombreGabinete, defaultDbAlias);
            var physicalByName = physicalColumns.ToDictionary(
                c => c.ColumnName,
                c => c,
                StringComparer.OrdinalIgnoreCase);

            var result = new List<GabineteFieldMetadata>(fields.Count);
            foreach (var field in fields)
            {
                if (!physicalByName.TryGetValue(field.FieldName, out var physical))
                {
                    result.Add(new GabineteFieldMetadata
                    {
                        FieldName = field.FieldName,
                        IsRequired = field.IsRequired,
                        Orden = field.Orden,
                        DeclaredType = field.DeclaredType,
                        NormalizedType = field.NormalizedType,
                        MaxLength = field.MaxLength,
                        IsUiEnabled = field.IsUiEnabled,
                        IsPhysicalColumnPresent = false
                    });
                    continue;
                }

                result.Add(new GabineteFieldMetadata
                {
                    FieldName = field.FieldName,
                    IsRequired = field.IsRequired,
                    Orden = field.Orden,
                    DeclaredType = field.DeclaredType,
                    NormalizedType = field.NormalizedType,
                    MaxLength = field.MaxLength,
                    IsUiEnabled = field.IsUiEnabled,
                    IsPhysicalColumnPresent = true,
                    PhysicalDataType = physical.DataType,
                    PhysicalMaxLength = physical.MaxLength
                });
            }

            return result;
        }

        private static GabineteFieldMetadata NormalizeTypeMetadata(GabineteFieldMetadata field)
        {
            var parsed = ParseDeclaredType(field.DeclaredType);
            return new GabineteFieldMetadata
            {
                FieldName = field.FieldName,
                IsRequired = field.IsRequired,
                Orden = field.Orden,
                DeclaredType = field.DeclaredType,
                NormalizedType = parsed.NormalizedType,
                MaxLength = parsed.MaxLength,
                IsUiEnabled = field.IsUiEnabled,
                IsPhysicalColumnPresent = field.IsPhysicalColumnPresent,
                PhysicalDataType = field.PhysicalDataType,
                PhysicalMaxLength = field.PhysicalMaxLength
            };
        }

        private static (string NormalizedType, int? MaxLength) ParseDeclaredType(string? declaredType)
        {
            if (string.IsNullOrWhiteSpace(declaredType))
            {
                return (string.Empty, null);
            }

            var cleaned = declaredType.Trim().ToUpperInvariant().Replace(" ", string.Empty);
            if (cleaned.StartsWith("VARCHAR(", StringComparison.Ordinal))
            {
                return ("VARCHAR", ParseLength(cleaned, "VARCHAR"));
            }

            if (cleaned.StartsWith("CHAR(", StringComparison.Ordinal))
            {
                return ("CHAR", ParseLength(cleaned, "CHAR"));
            }

            if (cleaned is "INT" or "INTEGER")
            {
                return ("INT", null);
            }

            if (cleaned is "DATE" or "DATETIME" or "TEXT" or "LONGTEXT")
            {
                return (cleaned, null);
            }

            return (cleaned, null);
        }

        private static int? ParseLength(string normalized, string typeName)
        {
            var start = typeName.Length + 1;
            var end = normalized.LastIndexOf(')');
            if (end <= start)
            {
                return null;
            }

            var inner = normalized.Substring(start, end - start);
            return int.TryParse(inner, out var parsed) ? parsed : null;
        }
    }
}

using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Data;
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
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Descriptors;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Descriptors
{
    public interface IStorageDescriptorResolver
    {
        Task<StorageResolvedDescriptorsModel> ResolveAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction);
    }

    public sealed class StorageDescriptorResolver : IStorageDescriptorResolver
    {
        private readonly IStorageDescriptorCatalogRepository _catalogRepository;
        private readonly ILogger<StorageDescriptorResolver> _logger;

        public StorageDescriptorResolver(
            IStorageDescriptorCatalogRepository catalogRepository,
            ILogger<StorageDescriptorResolver> logger)
        {
            _catalogRepository = catalogRepository;
            _logger = logger;
        }

        public async Task<StorageResolvedDescriptorsModel> ResolveAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var trd = context.Command?.StorageTrd;
            var expediente = context.Command?.StorageExpediente;

            var nombreAreaCatalogo = await ResolveSafeAsync(
                () => trd?.IdArea > 0
                    ? _catalogRepository.GetNombreAreaAsync(trd.IdArea.Value, connection, transaction)
                    : Task.FromResult<string?>(null),
                context,
                "NOMBRE_AREA_DEPARTAMENTO",
                trd?.IdArea);

            var nombreSerieCatalogo = await ResolveSafeAsync(
                () => trd?.IdSerie > 0
                    ? _catalogRepository.GetNombreSerieAsync(trd.IdSerie.Value, trd.IdArea, connection, transaction)
                    : Task.FromResult<string?>(null),
                context,
                "SERIE_DOCUMENTO",
                trd?.IdSerie);

            var nombreSubSerieCatalogo = await ResolveSafeAsync(
                () => trd?.IdSubSerie > 0
                    ? _catalogRepository.GetNombreSubSerieAsync(trd.IdSubSerie.Value, trd.IdSerie, connection, transaction)
                    : Task.FromResult<string?>(null),
                context,
                "SUBSERIE_DOCUMENTO",
                trd?.IdSubSerie);

            var tipoDocumentoCatalogo = await ResolveSafeAsync(
                () => trd?.IdTipoDocumento > 0
                    ? _catalogRepository.GetDescripcionTipoDocumentoAsync(trd.IdTipoDocumento.Value, trd.IdSubSerie, connection, transaction)
                    : Task.FromResult<string?>(null),
                context,
                "DESCRIPCION_TIPO_DOCUMENTO",
                trd?.IdTipoDocumento);

            var expedienteCatalogo = await ResolveSafeAsync(
                () => expediente?.IdExpediente > 0
                    ? _catalogRepository.GetNombreExpedienteAsync(expediente.IdExpediente.Value, connection, transaction)
                    : Task.FromResult<string?>(null),
                context,
                "EXPEDIENTE",
                expediente?.IdExpediente);

            var claseUnidad = await ResolveSafeAsync(
                () => expediente?.IdClaseDocumento > 0
                    ? _catalogRepository.GetClaseYUnidadAsync(expediente.IdClaseDocumento.Value, connection, transaction)
                    : Task.FromResult<(string? ClaseDocumento, string? UnidadConserva)>((null, null)),
                context,
                "CLASEDOCUMENTO/UNIDADCONSERVA",
                expediente?.IdClaseDocumento);

            var resolved = new StorageResolvedDescriptorsModel
            {
                NombreArea = Choose(nombreAreaCatalogo, trd?.NombreArea),
                NombreSerie = Choose(nombreSerieCatalogo, trd?.NombreSerie),
                NombreSubSerie = Choose(nombreSubSerieCatalogo, trd?.NombreSubSerie),
                TipoDocumento = Choose(tipoDocumentoCatalogo, trd?.NombreTipoDocumento),
                NombreExpediente = Choose(expedienteCatalogo, expediente?.NombreExpediente),
                ClaseDocumento = Choose(claseUnidad.ClaseDocumento, expediente?.ClaseDocumento),
                UnidadConserva = Choose(claseUnidad.UnidadConserva, expediente?.NombreUnidadConservacion)
            };

            if (string.IsNullOrWhiteSpace(resolved.TipoDocumento))
            {
                _logger.LogWarning(
                    "TipoDocumento descriptivo no resuelto requestId={RequestId} idTipoDocumento={IdTipoDocumento} idSubSerie={IdSubSerie} nombreTipoDocumentoFront={NombreTipoDocumentoFront}",
                    context.RequestId,
                    trd?.IdTipoDocumento,
                    trd?.IdSubSerie,
                    trd?.NombreTipoDocumento);
            }

            return resolved;
        }

        private async Task<string?> ResolveSafeAsync(
            Func<Task<string?>> action,
            StorageContext context,
            string field,
            int? id)
        {
            try
            {
                return await action();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible resolver descriptor requestId={RequestId} field={Field} id={Id}",
                    context.RequestId,
                    field,
                    id);
                return null;
            }
        }

        private async Task<(string? ClaseDocumento, string? UnidadConserva)> ResolveSafeAsync(
            Func<Task<(string? ClaseDocumento, string? UnidadConserva)>> action,
            StorageContext context,
            string field,
            int? id)
        {
            try
            {
                return await action();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible resolver descriptor requestId={RequestId} field={Field} id={Id}",
                    context.RequestId,
                    field,
                    id);
                return (null, null);
            }
        }

        private static string? Choose(string? primary, string? secondary)
        {
            if (!string.IsNullOrWhiteSpace(primary))
            {
                return primary.Trim();
            }

            return string.IsNullOrWhiteSpace(secondary) ? null : secondary.Trim();
        }
    }
}

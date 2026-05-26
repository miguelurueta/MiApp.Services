using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Repository.Repositorio.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.Documentos.FirmaElectronica;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction
{
    public interface IStorageDeleteRestrictionDataProvider
    {
        Task<StorageDeleteSnapshot?> ResolveSnapshotAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default);

        bool HasDeletePermission();
        bool HasPermission(string permission);
        bool HasMasterSignatureDeletePermission();
        Task<bool> HasMasterDeleteByGabineteAsync(
            long usuarioId,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<long?> GetInventarioIdByDocumentAsync(
            string nombreGabinete,
            long idAlmacen,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<string?> GetRadicadoByInventarioIdAsync(
            long idInventario,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<string?> GetGabineteOwnerByIdAsync(
            string nombreGabinete,
            long idAlmacen,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        string? GetCurrentLogin();
    }

    public sealed class StorageDeleteRestrictionDataProvider : IStorageDeleteRestrictionDataProvider
    {
        private static readonly Regex SqlIdentifierRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
        private readonly IStorageDeleteLookupRepository _lookupRepository;
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IFirmaElectronicaDocumentoService _firmaService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<StorageDeleteRestrictionDataProvider> _logger;

        public StorageDeleteRestrictionDataProvider(
            IStorageDeleteLookupRepository lookupRepository,
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IFirmaElectronicaDocumentoService firmaService,
            ICurrentUserService currentUserService,
            ILogger<StorageDeleteRestrictionDataProvider> logger)
        {
            _lookupRepository = lookupRepository;
            _locationRepository = locationRepository;
            _firmaService = firmaService;
            _currentUserService = currentUserService;
            _logger = logger;
        }

        public async Task<StorageDeleteSnapshot?> ResolveSnapshotAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context == null)
            {
                return null;
            }

            var gabinete = context.NombreGabinete?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(gabinete) || !SqlIdentifierRegex.IsMatch(gabinete))
            {
                return null;
            }

            var existsInSystem1 = await _lookupRepository.ExistsGabineteInSystem1Async(
                gabinete,
                context.DefaultDbAlias);
            if (!existsInSystem1)
            {
                return null;
            }

            var location = await _locationRepository.GetLocationByIdAsync(
                gabinete,
                context.IdAlmacen,
                context.DefaultDbAlias);
            if (location == null)
            {
                return null;
            }

            var lookup = await _lookupRepository.GetLatestLogByIdAndGabineteAsync(
                context.IdAlmacen,
                gabinete,
                context.DefaultDbAlias);

            var hasExpediente = await _lookupRepository.HasExpedienteLinkAsync(
                context.IdAlmacen,
                context.DefaultDbAlias);
            var isExpedienteClosed = hasExpediente && await _lookupRepository.IsAnyLinkedExpedienteClosedAsync(
                context.IdAlmacen,
                context.DefaultDbAlias);

            var signedVersions = await _lookupRepository.CountSignedVersionsAsync(
                context.IdAlmacen,
                gabinete,
                context.DefaultDbAlias);

            var firmaResult = await _firmaService.GetFirmaElectronicaDocumentoAsync(
                context.IdAlmacen,
                gabinete,
                context.DefaultDbAlias);
            if (!firmaResult.success)
            {
                throw new InvalidOperationException(firmaResult.message ?? "No fue posible validar firma electrónica");
            }

            return new StorageDeleteSnapshot
            {
                IdAlmacen = context.IdAlmacen,
                NombreGabinete = gabinete,
                Disco = location.Disco,
                Carpeta = location.Carpeta,
                Paginas = location.Paginas,
                TipoDocumentoEstado = location.TipoDocumentoEstado,
                UsuarioPropietario = lookup?.UsuarioPropietario,
                IdTareaWorkflow = lookup?.IdTareaWorkflow ?? 0,
                IdRutaWorkflow = lookup?.IdRutaWorkflow ?? 0,
                HasExpedienteLink = hasExpediente,
                IsExpedienteClosed = isExpedienteClosed,
                SignedVersionsCount = signedVersions,
                IsSignedDocument = firmaResult.data?.FirmadoElectronico == true,
                LastOperation = lookup?.LastOperation
            };
        }

        public bool HasDeletePermission()
        {
            var canDelete = _currentUserService.HasPermission(DocuArchiPermissionsGD.GA_ELIMINAR_DOCUMENTO)
                || _currentUserService.HasPermission(DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS);

            if (!canDelete)
            {
                _logger.LogWarning("Delete restriction: usuario sin permisos de eliminación documental");
            }

            return canDelete;
        }

        public bool HasPermission(string permission)
        {
            return !string.IsNullOrWhiteSpace(permission)
                && _currentUserService.HasPermission(permission.Trim());
        }

        public bool HasMasterSignatureDeletePermission()
        {
            return _currentUserService.HasPermission(DocuArchiPermissionsGD.FIR_MASTER_ELIMINA_DOCUMENTO);
        }

        public Task<bool> HasMasterDeleteByGabineteAsync(
            long usuarioId,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            return _lookupRepository.HasMasterDeleteByGabineteAsync(
                usuarioId,
                nombreGabinete,
                defaultDbAlias);
        }

        public Task<long?> GetInventarioIdByDocumentAsync(
            string nombreGabinete,
            long idAlmacen,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            return _lookupRepository.GetInventarioIdByDocumentAsync(
                nombreGabinete,
                idAlmacen,
                defaultDbAlias);
        }

        public Task<string?> GetRadicadoByInventarioIdAsync(
            long idInventario,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            return _lookupRepository.GetRadicadoByInventarioIdAsync(
                idInventario,
                defaultDbAlias);
        }

        public Task<string?> GetGabineteOwnerByIdAsync(
            string nombreGabinete,
            long idAlmacen,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            return _lookupRepository.GetGabineteOwnerByIdAsync(
                nombreGabinete,
                idAlmacen,
                defaultDbAlias);
        }

        public string? GetCurrentLogin()
        {
            return _currentUserService.GetClaimValue("login");
        }
    }
}

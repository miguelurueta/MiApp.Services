using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.Docuarchi.Grupo;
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
        Task<int?> ResolveDocuarchiGroupIdAsync(
            long idUsuarioDa,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<StorageGabineteDeletePermission> ResolveDocuarchiGabineteDeletePermissionAsync(
            long idUsuarioDa,
            int? idGrupoDocuarchi,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<StorageSharedDocumentRestrictionState> ResolveSharedDocumentStateAsync(
            long idAlmacen,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        Task<StorageProductionRadicadoRestrictionState> ResolveProductionRadicadoStateAsync(
            long idAlmacen,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
        bool TryGetIdUsuarioDa(out long idUsuarioDa);
        string? GetCurrentLogin();
    }

    public sealed class StorageDeleteRestrictionDataProvider : IStorageDeleteRestrictionDataProvider
    {
        private static readonly Regex SqlIdentifierRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
        private readonly IStorageDeleteLookupRepository _lookupRepository;
        private readonly IRelacionUsuGrupR _relacionUsuGrupR;
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IFirmaElectronicaDocumentoService _firmaService;
        private readonly IWorkflowDeleteRelationResolver _workflowRelationResolver;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<StorageDeleteRestrictionDataProvider> _logger;

        public StorageDeleteRestrictionDataProvider(
            IStorageDeleteLookupRepository lookupRepository,
            IRelacionUsuGrupR relacionUsuGrupR,
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IFirmaElectronicaDocumentoService firmaService,
            IWorkflowDeleteRelationResolver workflowRelationResolver,
            ICurrentUserService currentUserService,
            ILogger<StorageDeleteRestrictionDataProvider> logger)
        {
            _lookupRepository = lookupRepository;
            _relacionUsuGrupR = relacionUsuGrupR;
            _locationRepository = locationRepository;
            _firmaService = firmaService;
            _workflowRelationResolver = workflowRelationResolver;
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

            var workflowLookup = lookup?.IdTareaWorkflow > 0
                ? lookup
                : await _lookupRepository.GetLatestWorkflowLogByIdAndGabineteAsync(
                    context.IdAlmacen,
                    gabinete,
                    context.DefaultDbAlias);

            var expedienteState = await _lookupRepository.ResolveExpedienteStateByDocumentAsync(
                context.IdAlmacen,
                gabinete,
                context.DefaultDbAlias);

            if (expedienteState.HasMissingExpediente)
            {
                _logger.LogWarning(
                    "Delete expediente validation found missing expediente row requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRegistroProduccion={IdRegistroProduccion} idExpediente={IdExpediente}",
                    context.RequestId,
                    context.IdAlmacen,
                    gabinete,
                    expedienteState.ProduccionRecordId,
                    expedienteState.IdExpediente);
            }

            _logger.LogInformation(
                "Delete expediente validation resolved requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRegistroProduccion={IdRegistroProduccion} hasExpedienteLink={HasExpedienteLink} idExpediente={IdExpediente} estadoExpediente={EstadoExpediente} isExpedienteClosed={IsExpedienteClosed}",
                context.RequestId,
                context.IdAlmacen,
                gabinete,
                expedienteState.ProduccionRecordId,
                expedienteState.HasExpedienteLink,
                expedienteState.IdExpediente,
                expedienteState.EstadoExpediente,
                expedienteState.IsExpedienteClosed);

            var signedVersions = await _lookupRepository.CountSignedVersionsAsync(
                context.IdAlmacen,
                gabinete,
                context.DefaultDbAlias);

            var workflowRelationState = await _workflowRelationResolver.ResolveAsync(
                context,
                workflowLookup,
                cancellationToken);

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
                TipoDocumento = location.TipoDocumento,
                UsuarioPropietario = lookup?.UsuarioPropietario,
                IdTareaWorkflow = workflowLookup?.IdTareaWorkflow ?? 0,
                IdRutaWorkflow = workflowLookup?.IdRutaWorkflow ?? 0,
                HasExpedienteLink = expedienteState.HasExpedienteLink,
                IsExpedienteClosed = expedienteState.IsExpedienteClosed,
                SignedVersionsCount = signedVersions,
                IsSignedDocument = firmaResult.data?.FirmadoElectronico == true,
                LastOperation = lookup?.LastOperation,
                WorkflowRelationState = workflowRelationState,
                WorkflowReplacementUpdate = workflowRelationState.ReplacementUpdate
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

        public async Task<int?> ResolveDocuarchiGroupIdAsync(
            long idUsuarioDa,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (idUsuarioDa <= 0 || idUsuarioDa > int.MaxValue)
                {
                    return null;
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return null;
                }

                var relationResponse = await _relacionUsuGrupR.SolicitaRelacionUsuarioGrupo(
                    (int)idUsuarioDa,
                    defaultDbAlias.Trim());

                if (relationResponse == null)
                {
                    _logger.LogWarning(
                        "DocuArchi group resolve returned null response idUsuarioDa={IdUsuarioDa}",
                        idUsuarioDa);
                    return null;
                }

                if (!relationResponse.Success)
                {
                    throw new InvalidOperationException(
                        relationResponse.ErrorMessage ??
                        relationResponse.Message ??
                        "No fue posible resolver grupo DocuArchi");
                }

                var groupId = relationResponse.Data?.GRUPOS_DA_Clave_Grupo ?? 0;
                return groupId > 0 ? groupId : null;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error resolving DocuArchi group idUsuarioDa={IdUsuarioDa}",
                    idUsuarioDa);
                throw;
            }
        }

        public async Task<StorageGabineteDeletePermission> ResolveDocuarchiGabineteDeletePermissionAsync(
            long idUsuarioDa,
            int? idGrupoDocuarchi,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var gabinete = nombreGabinete?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(gabinete) || !SqlIdentifierRegex.IsMatch(gabinete))
                {
                    return new StorageGabineteDeletePermission
                    {
                        HasRow = false,
                        Source = "NONE"
                    };
                }

                if (idGrupoDocuarchi.HasValue && idGrupoDocuarchi.Value > 0)
                {
                    var groupPermission = await _lookupRepository.GetGroupGabineteDeletePermissionAsync(
                        idGrupoDocuarchi.Value,
                        gabinete,
                        defaultDbAlias);

                    if (groupPermission?.HasRow == true)
                    {
                        return groupPermission;
                    }
                }

                var userPermission = await _lookupRepository.GetUserGabineteDeletePermissionAsync(
                    idUsuarioDa,
                    gabinete,
                    defaultDbAlias);

                if (userPermission?.HasRow == true)
                {
                    return userPermission;
                }

                return new StorageGabineteDeletePermission
                {
                    HasRow = false,
                    Source = "NONE"
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error resolving DocuArchi gabinete permission idUsuarioDa={IdUsuarioDa} idGrupoDocuarchi={IdGrupoDocuarchi} nombreGabinete={NombreGabinete}",
                    idUsuarioDa,
                    idGrupoDocuarchi,
                    nombreGabinete);
                throw;
            }
        }

        public async Task<StorageSharedDocumentRestrictionState> ResolveSharedDocumentStateAsync(
            long idAlmacen,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (idAlmacen <= 0)
                {
                    return StorageSharedDocumentRestrictionState.Empty();
                }

                var gabinete = nombreGabinete?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(gabinete) || !SqlIdentifierRegex.IsMatch(gabinete))
                {
                    return StorageSharedDocumentRestrictionState.Empty();
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return StorageSharedDocumentRestrictionState.Empty();
                }

                var sharedRecordId = await _lookupRepository.GetSharedDocumentRecordIdByImageAndGabineteAsync(
                    idAlmacen,
                    gabinete,
                    defaultDbAlias.Trim());

                if (!sharedRecordId.HasValue || sharedRecordId.Value <= 0)
                {
                    return StorageSharedDocumentRestrictionState.Empty();
                }

                var existsPrincipal = await _lookupRepository.ExistsSharedDocumentRecordAsync(
                    sharedRecordId.Value,
                    defaultDbAlias.Trim());

                return new StorageSharedDocumentRestrictionState
                {
                    HasRelation = true,
                    SharedRecordId = sharedRecordId.Value,
                    IsActiveSharedRecord = existsPrincipal
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error resolving shared-document restriction state idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete}",
                    idAlmacen,
                    nombreGabinete);
                throw;
            }
        }

        public async Task<StorageProductionRadicadoRestrictionState> ResolveProductionRadicadoStateAsync(
            long idAlmacen,
            string nombreGabinete,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (idAlmacen <= 0)
                {
                    return StorageProductionRadicadoRestrictionState.Empty();
                }

                var gabinete = nombreGabinete?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(gabinete) || !SqlIdentifierRegex.IsMatch(gabinete))
                {
                    return StorageProductionRadicadoRestrictionState.Empty();
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return StorageProductionRadicadoRestrictionState.Empty();
                }

                var produccionRecordId = await _lookupRepository.GetProduccionRecordIdByDocumentoGabineteAsync(
                    idAlmacen,
                    gabinete,
                    defaultDbAlias.Trim());

                if (!produccionRecordId.HasValue || produccionRecordId.Value <= 0)
                {
                    return StorageProductionRadicadoRestrictionState.Empty();
                }

                var radicado = await _lookupRepository.GetRadicadoByProduccionRecordIdAsync(
                    produccionRecordId.Value,
                    defaultDbAlias.Trim());

                var normalizedRadicado = string.IsNullOrWhiteSpace(radicado)
                    ? null
                    : radicado.Trim();

                return new StorageProductionRadicadoRestrictionState
                {
                    HasProduccionRecord = true,
                    ProduccionRecordId = produccionRecordId.Value,
                    HasRadicadoRelacion = !string.IsNullOrWhiteSpace(normalizedRadicado),
                    RadicadoRelacionado = normalizedRadicado
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error resolving production-radicado restriction state idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete}",
                    idAlmacen,
                    nombreGabinete);
                throw;
            }
        }

        public bool TryGetIdUsuarioDa(out long idUsuarioDa)
        {
            idUsuarioDa = 0;
            var claimValue = _currentUserService.GetClaimValue("IdUsuarioDa");
            return long.TryParse(claimValue, out idUsuarioDa) && idUsuarioDa > 0;
        }

        public string? GetCurrentLogin()
        {
            return _currentUserService.GetClaimValue("login");
        }
    }

    public sealed class StorageSharedDocumentRestrictionState
    {
        public bool HasRelation { get; init; }
        public long SharedRecordId { get; init; }
        public bool IsActiveSharedRecord { get; init; }

        public static StorageSharedDocumentRestrictionState Empty()
        {
            return new StorageSharedDocumentRestrictionState
            {
                HasRelation = false,
                SharedRecordId = 0,
                IsActiveSharedRecord = false
            };
        }
    }

    public sealed class StorageProductionRadicadoRestrictionState
    {
        public bool HasProduccionRecord { get; init; }
        public long ProduccionRecordId { get; init; }
        public bool HasRadicadoRelacion { get; init; }
        public string? RadicadoRelacionado { get; init; }

        public static StorageProductionRadicadoRestrictionState Empty()
        {
            return new StorageProductionRadicadoRestrictionState
            {
                HasProduccionRecord = false,
                ProduccionRecordId = 0,
                HasRadicadoRelacion = false,
                RadicadoRelacionado = null
            };
        }
    }
}

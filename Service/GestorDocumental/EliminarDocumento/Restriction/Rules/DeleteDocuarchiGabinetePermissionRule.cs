using System;
using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteDocuarchiGabinetePermissionRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteDocuarchiGabinetePermissionRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 35;
        public string Code => "DELETE_FORBIDDEN_OWNER";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!DeleteSourceModuleCatalog.TryNormalize(context?.SourceModule, out var sourceModule))
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "SourceModule invalido para validacion de permisos DocuArchi",
                        Order,
                        "sourceModule",
                        nameof(DeleteDocuarchiGabinetePermissionRule));
                }

                if (sourceModule != DeleteSourceModuleCatalog.DaConsultaLibre)
                {
                    return StorageDeleteRuleResultFactory.Allow();
                }

                if (!_dataProvider.TryGetIdUsuarioDa(out var idUsuarioDa))
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "No se pudo resolver IdUsuarioDa para validar permisos de gabinete",
                        Order,
                        "IdUsuarioDa",
                        nameof(DeleteDocuarchiGabinetePermissionRule));
                }

                var nombreGabinete = context?.Snapshot?.NombreGabinete?.Trim();
                if (string.IsNullOrWhiteSpace(nombreGabinete))
                {
                    nombreGabinete = context?.NombreGabinete?.Trim() ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(nombreGabinete))
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "NombreGabinete requerido para validar permisos de gabinete",
                        Order,
                        "nombreGabinete",
                        nameof(DeleteDocuarchiGabinetePermissionRule));
                }

                var idGrupoDocuarchi = await _dataProvider.ResolveDocuarchiGroupIdAsync(
                    idUsuarioDa,
                    context!.DefaultDbAlias,
                    cancellationToken);

                var permission = await _dataProvider.ResolveDocuarchiGabineteDeletePermissionAsync(
                    idUsuarioDa,
                    idGrupoDocuarchi,
                    nombreGabinete,
                    context.DefaultDbAlias,
                    cancellationToken);

                if (!permission.HasRow)
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "No existe permiso de eliminacion para el gabinete",
                        Order,
                        "nombreGabinete",
                        nameof(DeleteDocuarchiGabinetePermissionRule));
                }

                if (permission.MasterEliminarRegistro || permission.EliminarRegistro)
                {
                    return StorageDeleteRuleResultFactory.Allow();
                }

                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "El usuario no tiene permiso de eliminacion para el gabinete",
                    Order,
                    "usuarioid",
                    nameof(DeleteDocuarchiGabinetePermissionRule));
            }
            catch (Exception)
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No fue posible validar permisos de eliminacion por gabinete",
                    Order,
                    "delete",
                    nameof(DeleteDocuarchiGabinetePermissionRule));
            }
        }
    }
}

using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteOwnershipRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteOwnershipRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 30;
        public string Code => "DELETE_FORBIDDEN_OWNER";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (!DeleteSourceModuleCatalog.TryNormalize(context?.SourceModule, out var sourceModule))
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "SourceModule invalido para validacion de permisos",
                    Order,
                    "sourceModule",
                    nameof(DeleteOwnershipRule)));
            }

            var requiredPermission = ResolveRequiredPermission(sourceModule);
            if (string.IsNullOrWhiteSpace(requiredPermission))
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    $"No existe politica de permisos para SourceModule '{sourceModule}'",
                    Order,
                    "sourceModule",
                    nameof(DeleteOwnershipRule)));
            }

            if (_dataProvider.HasPermission(requiredPermission))
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                Code,
                $"El usuario no tiene permiso '{requiredPermission}' para eliminar documentos en '{sourceModule}'",
                Order,
                "usuarioid",
                nameof(DeleteOwnershipRule)));
        }

        private static string ResolveRequiredPermission(string sourceModule)
        {
            return sourceModule switch
            {
                DeleteSourceModuleCatalog.GdProduccion => DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS,
                _ => string.Empty
            };
        }
    }
}

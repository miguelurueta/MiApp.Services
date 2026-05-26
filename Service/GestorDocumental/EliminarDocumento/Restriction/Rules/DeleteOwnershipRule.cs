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

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (!DeleteSourceModuleCatalog.TryNormalize(context?.SourceModule, out var sourceModule))
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "SourceModule invalido para validacion de permisos",
                    Order,
                    "sourceModule",
                    nameof(DeleteOwnershipRule));
            }

            if (sourceModule == DeleteSourceModuleCatalog.GdProduccion)
            {
                return EvaluateGdProduccion();
            }

            if (sourceModule == DeleteSourceModuleCatalog.Workflow)
            {
                return await EvaluateWorkflowAsync(context!, cancellationToken);
            }

            if (sourceModule == DeleteSourceModuleCatalog.DaConsultaLibre)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            return StorageDeleteRuleResultFactory.Block(
                Code,
                $"No existe politica de permisos para SourceModule '{sourceModule}'",
                Order,
                "sourceModule",
                nameof(DeleteOwnershipRule));
        }

        private StorageDeleteRestrictionResult EvaluateGdProduccion()
        {
            if (_dataProvider.HasPermission(DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS))
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            return StorageDeleteRuleResultFactory.Block(
                Code,
                $"El usuario no tiene permiso '{DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS}' para eliminar documentos en '{DeleteSourceModuleCatalog.GdProduccion}'",
                Order,
                "usuarioid",
                nameof(DeleteOwnershipRule));
        }

        private async Task<StorageDeleteRestrictionResult> EvaluateWorkflowAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken)
        {
            if (context.Snapshot?.IdTareaWorkflow > 0)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var nombreGabinete = context.Snapshot?.NombreGabinete?.Trim();
            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                nombreGabinete = context.NombreGabinete?.Trim();
            }

            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "NombreGabinete requerido para validar ownership en WORKFLOW",
                    Order,
                    "nombreGabinete",
                    nameof(DeleteOwnershipRule));
            }

            var hasMasterDelete = await _dataProvider.HasMasterDeleteByGabineteAsync(
                context.UsuarioId,
                nombreGabinete,
                context.DefaultDbAlias,
                cancellationToken);

            if (hasMasterDelete)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var currentLogin = Normalize(_dataProvider.GetCurrentLogin());
            if (string.IsNullOrWhiteSpace(currentLogin))
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No se pudo resolver claim login para validar ownership WORKFLOW",
                    Order,
                    "login",
                    nameof(DeleteOwnershipRule));
            }

            var owner = Normalize(await _dataProvider.GetGabineteOwnerByIdAsync(
                nombreGabinete,
                context.IdAlmacen,
                context.DefaultDbAlias,
                cancellationToken));

            if (string.IsNullOrWhiteSpace(owner))
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No se pudo resolver propietario del documento en el gabinete",
                    Order,
                    "idAlmacen",
                    nameof(DeleteOwnershipRule));
            }

            if (string.Equals(currentLogin, owner, System.StringComparison.Ordinal))
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            return StorageDeleteRuleResultFactory.Block(
                Code,
                $"No puede eliminar el documento. Pertenece al usuario '{owner}'",
                Order,
                "usuarioid",
                nameof(DeleteOwnershipRule));
        }

        private static string Normalize(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : value.Trim().ToUpperInvariant();
        }
    }
}

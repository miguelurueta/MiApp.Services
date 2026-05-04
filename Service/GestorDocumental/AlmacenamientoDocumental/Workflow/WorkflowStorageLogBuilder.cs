using System.Text;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public sealed class WorkflowStorageLogBuilder : IWorkflowStorageLogBuilder
    {
        public WorkflowStorageLogModel Build(
            StorageContext context,
            StorageTransactionResult transactionResult)
        {
            if (context == null)
            {
                throw new StorageTransactionException("StorageContext requerido");
            }

            if (context.Command == null)
            {
                throw new StorageTransactionException("Command requerido");
            }

            if (transactionResult == null)
            {
                throw new StorageTransactionException("StorageTransactionResult requerido");
            }

            var workflow = context.Command.Workflow;
            if (workflow?.IdTareaWorkflow == null || workflow.IdTareaWorkflow.Value <= 0)
            {
                throw new StorageTransactionException("IdTareaWorkflow inválido para construir workflow log");
            }

            var idAlmacen = transactionResult.IdentityReservation?.Identity.IdAlmacen ?? 0;
            if (idAlmacen <= 0)
            {
                throw new StorageTransactionException("IdAlmacen inválido para workflow log");
            }

            var rutaDocumento = BuildLogicalRoute(context);
            var tipologia = (context.Command.Trd?.IdTipoDocumento ?? 0) > 0
                ? context.Command.Trd!.IdTipoDocumento.ToString()
                : null;

            return new WorkflowStorageLogModel
            {
                IdAlmacen = idAlmacen,
                DescripcionOperacion = "Registra",
                UsuarioOperacion = context.Usuario,
                FechaTransaccion = DateTime.UtcNow.Date,
                RutaDocumento = rutaDocumento,
                ModuloRegistro = "WORKFLOW",
                NombreGabinete = context.NombreGabinete,
                Campos = BuildCampos(context),
                IpTransaccion = string.Empty,
                HoraRegistro = DateTime.UtcNow.TimeOfDay,
                Radicado = context.Command.Inventario?.Radicado,
                IdTareaWorkflow = workflow.IdTareaWorkflow.Value,
                IdRutaWorkflow = workflow.IdRutaWorkflow ?? 0,
                UsuarioPropietario = context.Usuario,
                TipologiaDocumental = tipologia
            };
        }

        private static string BuildLogicalRoute(StorageContext context)
        {
            var doc = context.Command?.Documentos.FirstOrDefault();
            var archivoTemporalId = doc?.ArchivoTemporalId ?? string.Empty;

            if (string.IsNullOrWhiteSpace(context.RutaTemporalId))
            {
                return string.IsNullOrWhiteSpace(archivoTemporalId) ? string.Empty : archivoTemporalId.Trim();
            }

            return string.IsNullOrWhiteSpace(archivoTemporalId)
                ? context.RutaTemporalId.Trim()
                : $"{context.RutaTemporalId.Trim()}/{archivoTemporalId.Trim()}";
        }

        private static string BuildCampos(StorageContext context)
        {
            var camposIndexacion = context.EffectiveCamposIndexacion.Count > 0
                ? context.EffectiveCamposIndexacion
                : context.Command?.CamposIndexacion;

            if (camposIndexacion == null || camposIndexacion.Count == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            foreach (var campo in camposIndexacion)
            {
                if (builder.Length > 0)
                {
                    builder.Append('|');
                }

                builder.Append(campo.NombreCampo?.Trim() ?? string.Empty);
                builder.Append(':');
                builder.Append(campo.Valor?.Trim() ?? string.Empty);
            }

            return builder.ToString();
        }
    }
}

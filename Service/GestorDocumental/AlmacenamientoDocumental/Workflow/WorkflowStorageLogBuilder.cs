using System.IO;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.Common.Audit;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public sealed class WorkflowStorageLogBuilder : IWorkflowStorageLogBuilder
    {
        public WorkflowStorageLogBuildResult Build(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(context.Command);
            ArgumentNullException.ThrowIfNull(identity);
            ArgumentNullException.ThrowIfNull(naming);
            ArgumentNullException.ThrowIfNull(physicalPath);

            if (identity.IdAlmacen <= 0)
            {
                throw new InvalidOperationException("IdAlmacen inválido");
            }

            if (string.IsNullOrWhiteSpace(physicalPath.RutaFinal))
            {
                throw new InvalidOperationException("RutaFinal inválida para workflow log");
            }

            if (string.IsNullOrWhiteSpace(naming.NombreArchivoPrincipal))
            {
                throw new InvalidOperationException("NombreArchivoPrincipal inválido");
            }

            var workflow = context.Command.Workflow;
            if (workflow?.IdTareaWorkflow is null or <= 0)
            {
                return new WorkflowStorageLogBuildResult
                {
                    ShouldInsert = false,
                    Estado = "NO_WORKFLOW"
                };
            }

            var now = DateTime.UtcNow;
            var rutaDocumento = Path.Combine(physicalPath.RutaFinal, naming.NombreArchivoPrincipal);
            var campos = BuildCamposLegacy(context);
            var tipologia = context.ResolvedDescriptors?.TipoDocumento;
            if (string.IsNullOrWhiteSpace(tipologia))
            {
                tipologia = context.Command.Trd?.NombreTipoDocumento;
            }

            var model = new WorkflowStorageLogModel
            {
                IdTran = identity.IdAlmacen,
                DescOp = "Registra",
                UserOper = context.Usuario,
                DateTrans = now.Date,
                RutDocu = rutaDocumento,
                ModuloRegistro = AuditModuleCatalog.Workflow,
                Gabinete = context.Command.NombreGabinete,
                Campos = campos,
                IpTrans = context.IpTrans ?? string.Empty,
                HoraRegistro = now.ToString("HH:mm:ss"),
                Radicado = context.Command.Inventario?.Radicado,
                IdTareaWorkflow = workflow.IdTareaWorkflow.Value,
                IdRutaWorkflow = workflow.IdRutaWorkflow ?? 0,
                UserPropietario = context.Usuario,
                TipologiaDocumental = tipologia
            };

            return new WorkflowStorageLogBuildResult
            {
                ShouldInsert = true,
                Model = model,
                Estado = "READY"
            };
        }

        private static string BuildCamposLegacy(StorageContext context)
        {
            var campos = context.EffectiveCamposIndexacion.Count > 0
                ? context.EffectiveCamposIndexacion
                : context.Command?.CamposIndexacion;

            if (campos == null || campos.Count == 0)
            {
                return string.Empty;
            }

            var values = campos
                .Where(c => !string.IsNullOrWhiteSpace(c.Valor))
                .Select(c => c.Valor!.Trim())
                .ToList();

            if (values.Count == 0)
            {
                return string.Empty;
            }

            return "|" + string.Join("|", values);
        }
    }
}

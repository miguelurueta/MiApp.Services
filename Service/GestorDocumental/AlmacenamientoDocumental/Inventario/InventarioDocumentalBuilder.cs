using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Inventario
{
    public sealed class InventarioDocumentalBuilder : IInventarioDocumentalBuilder
    {
        public InventarioDocumentalBuildResult Build(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            if (naming == null)
            {
                throw new ArgumentNullException(nameof(naming));
            }

            var options = context.ResolvedOptions;
            if (options == null || !options.AplicaInventarioDocumental)
            {
                return new InventarioDocumentalBuildResult
                {
                    ShouldInsert = false,
                    Model = null
                };
            }

            var command = context.Command ?? throw new InvalidOperationException("Command requerido");
            var inventario = command.StorageInventario ?? throw new InvalidOperationException("Inventario documental requerido");

            if (inventario.IdUsuarioGestion <= 0)
            {
                throw new InvalidOperationException("IdUsuarioGestion inválido");
            }

            if (inventario.IdEmpresa <= 0)
            {
                throw new InvalidOperationException("IdEmpresa inválido");
            }

            var physical = context.PhysicalMetadata ?? throw new InvalidOperationException("Metadata física requerida para inventario");
            var trd = command.StorageTrd;
            var expediente = command.StorageExpediente;
            var descriptors = context.ResolvedDescriptors;
            var tipoDocumentoHomologado = ResolveLabel(
                ResolveLabel(descriptors?.TipoDocumento, trd?.NombreTipoDocumento),
                ResolveCampoIndexacion(context, "TIPODOCUMENTO"));

            var tieneExpediente = expediente?.IdExpediente.HasValue == true && expediente.IdExpediente.Value > 0;
            var tieneUnidad = expediente?.IdUnidadConservacion.HasValue == true && expediente.IdUnidadConservacion.Value > 0;
            var estadoArchivo = (tieneExpediente || tieneUnidad) ? 0 : 1;

            int? idTipoUnidadDocumental = context.ExpedienteUnidadResult?.IdTipoUnidadDocumental;
            if (!idTipoUnidadDocumental.HasValue)
            {
                if (expediente?.IdTipoUnidadDocumental.HasValue == true && expediente.IdTipoUnidadDocumental.Value > 0)
                {
                    idTipoUnidadDocumental = expediente.IdTipoUnidadDocumental;
                }

                else if (tieneUnidad)
                {
                    idTipoUnidadDocumental = 1;
                }

                else if (tieneExpediente)
                {
                    idTipoUnidadDocumental = 2;
                }
            }

            var model = new InventarioDocumentalInsertModel
            {
                RemitDestInternoId = inventario.IdUsuarioGestion,
                IdUsuarioGestion = inventario.IdUsuarioGestion,
                FechaDocumento = DateTime.UtcNow,
                IdAreaDepartamento = trd?.IdArea,
                IdSerieDocumento = trd?.IdSerie,
                SerieDocumento = ResolveLabel(descriptors?.NombreSerie, trd?.NombreSerie),
                IdSubserieDocumento = trd?.IdSubSerie,
                SubserieDocumento = ResolveLabel(descriptors?.NombreSubSerie, trd?.NombreSubSerie),
                IdTipoDocumento = trd?.IdTipoDocumento,
                DescripcionTipoDocumento = tipoDocumentoHomologado,
                FullTextDocumento = BuildFullText(context),
                IdDocumentoDocuarchiAlmacen = identity.IdAlmacen,
                EstadoDocumentoArchivo = estadoArchivo,
                NombreGabinete = command.NombreGabinete,
                NumeroFolios = physical.NumeroPaginas,
                IdExpediente = expediente?.IdExpediente,
                Expediente = ResolveLabel(descriptors?.NombreExpediente, expediente?.NombreExpediente),
                IdTipoExpediente = expediente?.IdTipoExpediente,
                IdTipoUnidadConservacion = expediente?.IdTipoUnidadConservacion,
                IdUnidadConservacion = expediente?.IdUnidadConservacion,
                IdClaseDocumento = expediente?.IdClaseDocumento,
                ClaseDocumento = ResolveLabel(descriptors?.ClaseDocumento, expediente?.ClaseDocumento),
                FechaElaboracion = ParseDate(inventario.FechaElaboracion),
                // Legacy-compatible: this field is FK-constrained in some environments and
                // must stay NULL in registro_producion_documental to avoid invalid references.
                UnidadConserva = null,
                NombreAreaDepartamento = ResolveLabel(descriptors?.NombreArea, trd?.NombreArea),
                IdTipoUnidadDocumental = idTipoUnidadDocumental,
                IdEmpresaDocumento = inventario.IdEmpresa,
                RadicadoDocumento = inventario.Radicado,
                SegundoNombreDocumento = naming.SegundoNombre,
                DocumentoProduccionDocumental = 0,
                Tamano = physical.TamanoLegacy,
                Formato = physical.Formato
            };

            return new InventarioDocumentalBuildResult
            {
                ShouldInsert = true,
                Model = model
            };
        }

        private static string BuildFullText(StorageContext context)
        {
            var explicitText = context.Command?.FullText?.Trim();
            if (!string.IsNullOrWhiteSpace(explicitText))
            {
                return explicitText;
            }

            var source = context.StorageEffectiveCamposIndexacion.Count > 0
                ? context.StorageEffectiveCamposIndexacion
                : context.Command?.StorageCamposIndexacion ?? Array.Empty<StorageIndexFieldInputModel>();

            return string.Join(
                Environment.NewLine,
                source
                    .Where(c => !string.IsNullOrWhiteSpace(c.Valor))
                    .Select(c => c.Valor!.Trim()));
        }

        private static DateTime? ParseDate(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            return DateTime.TryParse(input.Trim(), out var parsed) ? parsed : null;
        }

        private static string? ResolveLabel(string? primary, string? secondary)
        {
            if (!string.IsNullOrWhiteSpace(primary))
            {
                return primary.Trim();
            }

            return string.IsNullOrWhiteSpace(secondary) ? null : secondary.Trim();
        }

        private static string? ResolveCampoIndexacion(StorageContext context, string nombreCampo)
        {
            if (string.IsNullOrWhiteSpace(nombreCampo))
            {
                return null;
            }

            var source = context.StorageEffectiveCamposIndexacion.Count > 0
                ? context.StorageEffectiveCamposIndexacion
                : context.Command?.StorageCamposIndexacion ?? Array.Empty<StorageIndexFieldInputModel>();

            foreach (var campo in source)
            {
                if (!string.Equals(campo.NombreCampo?.Trim(), nombreCampo, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return string.IsNullOrWhiteSpace(campo.Valor) ? null : campo.Valor.Trim();
            }

            return null;
        }

    }
}

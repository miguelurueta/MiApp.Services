using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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
            var inventario = command.Inventario ?? throw new InvalidOperationException("Inventario documental requerido");

            if (inventario.IdUsuarioGestion <= 0)
            {
                throw new InvalidOperationException("IdUsuarioGestion inválido");
            }

            if (inventario.IdEmpresa <= 0)
            {
                throw new InvalidOperationException("IdEmpresa inválido");
            }

            var physical = context.PhysicalMetadata ?? throw new InvalidOperationException("Metadata física requerida para inventario");
            var trd = command.Trd;
            var expediente = command.Expediente;

            var tieneExpediente = expediente?.IdExpediente.HasValue == true && expediente.IdExpediente.Value > 0;
            var tieneUnidad = expediente?.IdUnidadConservacion.HasValue == true && expediente.IdUnidadConservacion.Value > 0;

            var estadoArchivo = (tieneExpediente || tieneUnidad) ? 0 : 1;

            int? idTipoUnidadDocumental = context.ExpedienteUnidadResult?.IdTipoUnidadDocumental;
            if (!idTipoUnidadDocumental.HasValue)
            {
                if (tieneExpediente)
                {
                    idTipoUnidadDocumental = 2;
                }

                if (tieneUnidad)
                {
                    idTipoUnidadDocumental = 1;
                }
            }

            var model = new InventarioDocumentalInsertModel
            {
                RemitDestInternoId = inventario.IdUsuarioGestion,
                IdUsuarioGestion = inventario.IdUsuarioGestion,
                FechaDocumento = DateTime.UtcNow,
                IdAreaDepartamento = trd?.IdArea,
                IdSerieDocumento = trd?.IdSerie,
                SerieDocumento = trd?.NombreSerie,
                IdSubserieDocumento = trd?.IdSubSerie,
                SubserieDocumento = trd?.NombreSubSerie,
                IdTipoDocumento = trd?.IdTipoDocumento,
                DescripcionTipoDocumento = trd?.NombreTipoDocumento,
                FullTextDocumento = BuildFullText(context),
                IdDocumentoDocuarchiAlmacen = identity.IdAlmacen,
                EstadoDocumentoArchivo = estadoArchivo,
                NombreGabinete = command.NombreGabinete,
                NumeroFolios = physical.NumeroPaginas,
                IdExpediente = expediente?.IdExpediente,
                Expediente = expediente?.NombreExpediente,
                IdTipoExpediente = expediente?.IdTipoExpediente,
                IdTipoUnidadConservacion = expediente?.IdTipoUnidadConservacion,
                IdUnidadConservacion = expediente?.IdUnidadConservacion,
                IdClaseDocumento = expediente?.IdClaseDocumento,
                ClaseDocumento = expediente?.ClaseDocumento,
                FechaElaboracion = ParseDate(inventario.FechaElaboracion),
                UnidadConserva = expediente?.NombreUnidadConservacion,
                NombreAreaDepartamento = trd?.NombreArea,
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

            var source = context.EffectiveCamposIndexacion.Count > 0
                ? context.EffectiveCamposIndexacion
                : context.Command?.CamposIndexacion ?? Array.Empty<MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.CampoIndexacionDto>();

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
    }
}



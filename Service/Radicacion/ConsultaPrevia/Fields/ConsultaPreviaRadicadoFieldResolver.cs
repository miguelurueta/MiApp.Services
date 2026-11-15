using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields
{
    public interface IConsultaPreviaRadicadoFieldResolver
    {
        /// <summary>Construye la whitelist de campos y columnas desde la metadata autorizada del servidor.</summary>
        /// <param name="campos">Campos configurados de estructura con visibilidad y comportamiento.</param>
        /// <returns>Campos permitidos sin columnas arbitrarias ni comportamientos fuera de la política.</returns>
        IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> ResolveAllowedFields(
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos);
    }

    public sealed class ConsultaPreviaRadicadoFieldResolver : IConsultaPreviaRadicadoFieldResolver
    {
        private static readonly Regex SafeColumnRegex = new(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled);

        private static readonly IReadOnlyDictionary<string, string> FixedColumns =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["radicado"] = "r.Consecutivo_Rad",
                ["codigoBarras"] = "r.Consecutivo_CodBarra",
                ["fechaRadicacion"] = "r.Fecha_Radicado",
                ["remitente"] = "r.Remitente_Cor",
                ["destinatario"] = "r.Destinatario_Cor",
                ["cargoDestinatario"] = "r.CARGO_DESTINATARIO",
                ["areaDestinatario"] = "r.Area_remit_dest_interno",
                ["asunto"] = "r.Asunto",
                ["expedienteRelacionado"] = "r.Expediente",
                ["descripcionTramite"] = "r.Descripcion_Documento",
                ["idRadicado"] = "r.id_Radicado",
                ["idPlantilla"] = "r.System_Plantilla_Radicado_id_Plantilla",
                ["tipo"] = "r.TipoRadicado"
            };

        /// <summary>Acredita campos fijos, digitación visible y selecciones soportadas sin cambiar el contrato compartido.</summary>
        /// <param name="campos">Metadata del backend; no se aceptan columnas desde la solicitud HTTP.</param>
        /// <returns>Whitelist ordenada por metadata, deduplicada por nombre canónico y con columna segura.</returns>
        public IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> ResolveAllowedFields(
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos)
        {
            ArgumentNullException.ThrowIfNull(campos);

            return campos
                .Select(MapearCampoPermitidoConsultaPrevia)
                .Where(campo => campo != null)
                .Cast<ConsultaPreviaRadicadoCampoPermitido>()
                .GroupBy(campo => campo.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(campo => campo.Orden)
                .ToArray();
        }

        /// <summary>Acredita campos dinámicos visibles de digitación o las selecciones configuradas y soportadas.</summary>
        /// <param name="campo">Metadata backend con nombre físico, control y visibilidad.</param>
        /// <returns>Campo permitido con columna segura o nulo para campos fuera de la política.</returns>
        private static ConsultaPreviaRadicadoCampoPermitido? MapearCampoPermitidoConsultaPrevia(
            ConsultaPreviaRadicadoCampoDto campo)
        {
            if (FixedColumns.TryGetValue(campo.NombreCanonico, out var fixedColumn))
            {
                return ProyectarCampoPermitidoConsultaPrevia(campo, fixedColumn);
            }

            var isAuthorizedDynamicField = !campo.EsFijo
                && campo.Visible
                && campo.CampoSistema == 0
                && (string.Equals(campo.ComportamientoCampo, "DIGITACION", StringComparison.OrdinalIgnoreCase)
                    || SeleccionConsultaPreviaService.EsCampoSeleccionConsultaPrevia(campo.NombreCampo, campo.ComportamientoCampo)
                        && string.Equals(campo.Control, "select", StringComparison.OrdinalIgnoreCase))
                && SafeColumnRegex.IsMatch(campo.NombreCampo?.Trim() ?? string.Empty);

            return isAuthorizedDynamicField
                ? ProyectarCampoPermitidoConsultaPrevia(campo, $"r.{campo.NombreCampo.Trim()}")
                : null;
        }

        /// <summary>Proyecta la autorización del campo sin aceptar nombres físicos de la solicitud HTTP.</summary>
        /// <param name="campo">Metadata configurada y validada.</param>
        /// <param name="column">Columna fija o identificador seguro con alias r.</param>
        /// <returns>Plan interno que conserva visibilidad y distingue selección de digitación.</returns>
        private static ConsultaPreviaRadicadoCampoPermitido ProyectarCampoPermitidoConsultaPrevia(
            ConsultaPreviaRadicadoCampoDto campo,
            string column)
        {
            return new ConsultaPreviaRadicadoCampoPermitido
            {
                EsSeleccion = SeleccionConsultaPreviaService.EsCampoSeleccionConsultaPrevia(campo.NombreCampo, campo.ComportamientoCampo)
                    && string.Equals(campo.Control, "select", StringComparison.OrdinalIgnoreCase),
                NombreCampo = campo.NombreCampo,
                NombreCanonico = campo.NombreCanonico,
                Columna = column,
                Etiqueta = campo.Etiqueta,
                TipoDato = campo.TipoDato,
                Orden = campo.Orden,
                Visible = campo.Visible,
                Consultable = campo.Visible,
                Sortable = campo.Visible,
                Filterable = campo.Visible,
                EsFijo = campo.EsFijo,
                Origen = campo.Origen
            };
        }
    }
}

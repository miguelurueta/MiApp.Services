using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields
{
    public interface IConsultaPreviaRadicadoFieldResolver
    {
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

        public IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> ResolveAllowedFields(
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos)
        {
            ArgumentNullException.ThrowIfNull(campos);

            return campos
                .Select(MapAllowedField)
                .Where(campo => campo != null)
                .Cast<ConsultaPreviaRadicadoCampoPermitido>()
                .GroupBy(campo => campo.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(campo => campo.Orden)
                .ToArray();
        }

        private static ConsultaPreviaRadicadoCampoPermitido? MapAllowedField(
            ConsultaPreviaRadicadoCampoDto campo)
        {
            if (FixedColumns.TryGetValue(campo.NombreCanonico, out var fixedColumn))
            {
                return Map(campo, fixedColumn);
            }

            var isAuthorizedDynamicField = !campo.EsFijo
                && campo.Visible
                && campo.CampoSistema == 0
                && string.Equals(campo.ComportamientoCampo, "DIGITACION", StringComparison.OrdinalIgnoreCase)
                && SafeColumnRegex.IsMatch(campo.NombreCampo?.Trim() ?? string.Empty);

            return isAuthorizedDynamicField
                ? Map(campo, $"r.{campo.NombreCampo.Trim()}")
                : null;
        }

        private static ConsultaPreviaRadicadoCampoPermitido Map(
            ConsultaPreviaRadicadoCampoDto campo,
            string column)
        {
            return new ConsultaPreviaRadicadoCampoPermitido
            {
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

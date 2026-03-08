using Dapper;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using System.Text.RegularExpressions;

namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroPlantillaBuilder
    {
        RegistroPlantillaBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            IReadOnlyCollection<DetallePlantillaRadicado> camposDinamicosPlantilla,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            string consecutivoRadTexto,
            string consecutivoCodBarraTexto);
    }

    public sealed class RegistroPlantillaBuilder : IRegistroPlantillaBuilder
    {
        private static readonly string[] FixedRadicacionColumns =
        [
            "Destinatario_Externo_id_Dest_Ext",
            "Remit_Dest_Interno_id_Remit_Dest_Int",
            "Usuario_Radicador_id_usuario",
            "System_Plantilla_Radicado_id_Plantilla",
            "Consecutivo_Rad",
            "Consecutivo_CodBarra",
            "Fecha_Radicado",
            "Fecha_Documento",
            "Descripcion_Documento",
            "Numero_Folios",
            "Flag_Flow",
            "Estado_Radicado",
            "Destinatario_Cor",
            "Remitente_Cor",
            "Anexos_Cor",
            "Asunto",
            "Expediente",
            "id_Expediente",
            "Codigo_Sede",
            "CITARADICADO",
            "FECHALIMITERESPUESTA",
            "Id_Imagen",
            "Nombre_Gabinete",
            "Id_area_remit_dest_interno",
            "Area_remit_dest_interno",
            "CARGO_DESTINATARIO",
            "Tipo_radicado_plantilla",
            "Estado_Leido",
            "tipo_doc_entrante_id_tipo_doc_entrante",
            "id_tipo_flujo_workflow",
            "TipoRadicado",
            "IdtipoRadicado",
            "IdTipoRadicado"
        ];

        public RegistroPlantillaBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            IReadOnlyCollection<DetallePlantillaRadicado> camposDinamicosPlantilla,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            string consecutivoRadTexto,
            string consecutivoCodBarraTexto)
        {
            try
            {
                var values = ResolveQ03Values(
                    request,
                    parametrosBackendResult,
                    idUsuarioRadicador,
                    consecutivoRadTexto,
                    consecutivoCodBarraTexto);

                var columns = new List<string>();
                var parameters = new DynamicParameters();
                var registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                void AddColumn(string column, object? value)
                {
                    if (string.IsNullOrWhiteSpace(column) || registered.Contains(column))
                    {
                        return;
                    }

                    columns.Add(column);
                    parameters.Add(GetParamName(column), value);
                    registered.Add(column);
                }

                AddColumn("Destinatario_Externo_id_Dest_Ext", values.DestinatarioExternoId);
                AddColumn("Remit_Dest_Interno_id_Remit_Dest_Int", values.RemitDestInternoId);
                AddColumn("Usuario_Radicador_id_usuario", values.IdUsuarioRadicador);
                AddColumn("System_Plantilla_Radicado_id_Plantilla", request.IdPlantilla);
                AddColumn("Consecutivo_Rad", values.ConsecutivoRadTexto);
                AddColumn("Consecutivo_CodBarra", values.ConsecutivoCodBarraTexto);
                AddColumn("Fecha_Radicado", DateTime.UtcNow);
                AddColumn("Fecha_Documento", DateTime.UtcNow.Date);
                AddColumn("Descripcion_Documento", values.DescripcionDocumento);
                AddColumn("Numero_Folios", values.NumeroFolios);
                AddColumn("Flag_Flow", 1);
                AddColumn("Estado_Radicado", 1);
                AddColumn("Destinatario_Cor", values.DestinatarioNombre);
                AddColumn("Remitente_Cor", values.RemitenteTexto);
                AddColumn("Anexos_Cor", values.AnexosCor);
                AddColumn("Asunto", values.Asunto);
                AddColumn("Expediente", values.ExpedienteTexto);
                AddColumn("id_Expediente", values.IdExpediente ?? 0);
                AddColumn("Codigo_Sede", values.CodigoSede);
                AddColumn("CITARADICADO", values.CitaRadicado);
                AddColumn("FECHALIMITERESPUESTA", values.FechaLimiteRespuesta);
                AddColumn("Id_Imagen", 0);
                AddColumn("Nombre_Gabinete", values.NombreGabinete);
                AddColumn("Id_area_remit_dest_interno", values.IdAreaRemitDestInterno);
                AddColumn("Area_remit_dest_interno", values.AreaRemitDestInterno);
                AddColumn("CARGO_DESTINATARIO", parametrosBackendResult.NombreAreaRemitdest.CargoRemite);
                AddColumn("Tipo_radicado_plantilla", values.IdTipoPlantillaRdicado);
                AddColumn("Estado_Leido", 0);
                AddColumn("tipo_doc_entrante_id_tipo_doc_entrante", values.TipoDocEntrante);
                AddColumn("id_tipo_flujo_workflow", values.TipoFlujo);
                AddColumn("TipoRadicado", string.IsNullOrWhiteSpace(values.TipoRadicadoTexto) ? "NO DEFINIDO" : values.TipoRadicadoTexto);
                AddColumn("IdtipoRadicado", values.IdTipoRadicado);

                var dynamicWhitelist = ResolveDynamicColumnsWhitelist(camposDinamicosPlantilla);
                foreach (var campo in request.Campos.Where(c =>
                             !string.IsNullOrWhiteSpace(c.NombreCampo) &&
                             dynamicWhitelist.Contains(c.NombreCampo.Trim())))
                {
                    AddColumn(campo.NombreCampo.Trim(), campo.Valor);
                }

                return new RegistroPlantillaBuildResult(columns, parameters);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"RegistroPlantillaBuilder.Build fallo: {ex.Message}", ex);
            }
        }

        private static RegistroPlantillaBuildValues ResolveQ03Values(
            RegistrarRadicacionEntranteRequestDto request,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            string consecutivoRadTexto,
            string consecutivoCodBarraTexto)
        {
            var asunto = request.ASUNTO?.Trim();
            var descripcionDocumento = string.IsNullOrWhiteSpace(request.Tipo_tramite?.Descripcion)
                ? request.Campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "Descripcion_Documento", StringComparison.OrdinalIgnoreCase))?.Valor?.Trim()
                : request.Tipo_tramite.Descripcion.Trim();
            if (string.IsNullOrWhiteSpace(descripcionDocumento))
            {
                descripcionDocumento = string.IsNullOrWhiteSpace(asunto) ? "TRAMITE" : asunto.Trim();
            }

            var numeroFolios = request.numeroFolios ?? 0;
            if (request.numeroFolios is null)
            {
                var numeroFoliosRaw = request.Campos
                    .FirstOrDefault(c => string.Equals(c.NombreCampo, "Numero_Folios", StringComparison.OrdinalIgnoreCase))
                    ?.Valor;
                if (!int.TryParse(numeroFoliosRaw, out numeroFolios))
                {
                    numeroFolios = 0;
                }
            }

            var anexosCor = string.IsNullOrWhiteSpace(request.ANEXOS_COR)
                ? request.Campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "ANEXOS_COR", StringComparison.OrdinalIgnoreCase))?.Valor
                : request.ANEXOS_COR.Trim();
            var expedienteTexto = string.IsNullOrWhiteSpace(request.expedienteRelacionado?.Expediente)
                ? request.Campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "Expediente", StringComparison.OrdinalIgnoreCase))?.Valor
                : request.expedienteRelacionado.Expediente.Trim();
            int? idExpediente = request.expedienteRelacionado?.idExpediente > 0
                ? request.expedienteRelacionado.idExpediente
                : null;
            var citaRadicado = request.Campos
                .FirstOrDefault(c => string.Equals(c.NombreCampo, "CITARADICADO", StringComparison.OrdinalIgnoreCase))
                ?.Valor;
            var fechaLimiteRespuestaRaw = string.IsNullOrWhiteSpace(request.FECHALIMITERESPUESTA)
                ? request.Campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "FECHALIMITERESPUESTA", StringComparison.OrdinalIgnoreCase))?.Valor
                : request.FECHALIMITERESPUESTA.Trim();
            DateTime? fechaLimiteRespuesta = DateTime.TryParse(fechaLimiteRespuestaRaw, out var fechaTmp)
                ? fechaTmp.Date
                : null;
            var nombreGabinete = request.Campos
                .FirstOrDefault(c => string.Equals(c.NombreCampo, "Nombre_Gabinete", StringComparison.OrdinalIgnoreCase))
                ?.Valor;
            var areaRemitDestInternoRaw = request.Campos
                .FirstOrDefault(c => string.Equals(c.NombreCampo, "Area_remit_dest_interno", StringComparison.OrdinalIgnoreCase))
                ?.Valor;

            int? tipoDocEntrante = request.Tipo_tramite?.tipo_doc_entrante > 0
                ? request.Tipo_tramite.tipo_doc_entrante
                : null;
            if (tipoDocEntrante is null)
            {
                var tipoDocEntranteRaw = request.Campos
                    .FirstOrDefault(c => string.Equals(c.NombreCampo, "tipo_doc_entrante_id_tipo_doc_entrante", StringComparison.OrdinalIgnoreCase))
                    ?.Valor;
                tipoDocEntrante = int.TryParse(tipoDocEntranteRaw, out var tipoDocTmp) ? tipoDocTmp : null;
            }
            if (tipoDocEntrante is null && parametrosBackendResult.TipoDocEntrante.IdTipoDocEntrante > 0)
            {
                tipoDocEntrante = parametrosBackendResult.TipoDocEntrante.IdTipoDocEntrante;
            }

            int? tipoFlujo = request.RE_flujo_trabajo?.id_tipo_flujo_workflow > 0
                ? request.RE_flujo_trabajo.id_tipo_flujo_workflow
                : null;
            if (tipoFlujo is null)
            {
                var tipoFlujoRaw = request.Campos
                    .FirstOrDefault(c => string.Equals(c.NombreCampo, "id_tipo_flujo_workflow", StringComparison.OrdinalIgnoreCase))
                    ?.Valor;
                tipoFlujo = int.TryParse(tipoFlujoRaw, out var tipoFlujoTmp) ? tipoFlujoTmp : null;
            }

            var tipoRadicadoTexto = request.TipoRadicado?.TipoRadicacion?.Trim() ?? string.Empty;
            var idTipoRadicado = request.TipoRadicado?.IdTipoRadicado ?? 0;
            var idTipoPlantillaRdicado = request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado ?? 0;
            if (idTipoPlantillaRdicado <= 0)
            {
                var tipoPlantillaCampo = request.Campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "Tipo_Radicado_plantilla", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.NombreCampo, "IdTipoPlantillaRdicado", StringComparison.OrdinalIgnoreCase));
                if (int.TryParse(tipoPlantillaCampo?.Valor, out var parsedTipoPlantilla) && parsedTipoPlantilla > 0)
                {
                    idTipoPlantillaRdicado = parsedTipoPlantilla;
                }
            }

            var areaRemitDestInterno = string.IsNullOrWhiteSpace(areaRemitDestInternoRaw)
                ? parametrosBackendResult.NombreAreaRemitdest.NombreArea
                : areaRemitDestInternoRaw;

            return new RegistroPlantillaBuildValues
            {
                ConsecutivoRadTexto = consecutivoRadTexto,
                ConsecutivoCodBarraTexto = consecutivoCodBarraTexto,
                Asunto = asunto,
                DescripcionDocumento = descripcionDocumento,
                NumeroFolios = numeroFolios,
                DestinatarioNombre = GetDestinatarioNombre(request),
                RemitenteTexto = GetRemitenteTexto(request),
                DestinatarioExternoId = GetDestinatarioExternoId(request),
                RemitDestInternoId = GetRemitDestInternoId(request),
                AnexosCor = anexosCor,
                ExpedienteTexto = expedienteTexto,
                IdExpediente = idExpediente,
                CitaRadicado = citaRadicado,
                FechaLimiteRespuesta = fechaLimiteRespuesta,
                NombreGabinete = nombreGabinete,
                IdAreaRemitDestInterno = ResolveIdAreaRemitDestInterno(request, parametrosBackendResult),
                AreaRemitDestInterno = areaRemitDestInterno,
                CodigoSede = ResolveCodigoSede(request, parametrosBackendResult),
                TipoDocEntrante = tipoDocEntrante,
                TipoFlujo = tipoFlujo,
                TipoRadicadoTexto = tipoRadicadoTexto,
                IdTipoRadicado = idTipoRadicado,
                IdTipoPlantillaRdicado = idTipoPlantillaRdicado,
                IdUsuarioRadicador = idUsuarioRadicador
            };
        }

        private static HashSet<string> ResolveDynamicColumnsWhitelist(IReadOnlyCollection<DetallePlantillaRadicado> camposDinamicosPlantilla)
        {
            var fixedSet = new HashSet<string>(FixedRadicacionColumns, StringComparer.OrdinalIgnoreCase);
            return camposDinamicosPlantilla
                .Where(c => c != null && !string.IsNullOrWhiteSpace(c.Campo_Plantilla))
                .Select(c => c.Campo_Plantilla.Trim())
                .Where(c => !fixedSet.Contains(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static string GetParamName(string columnName)
        {
            return Regex.Replace(columnName, "[^A-Za-z0-9_]", "_");
        }

        private static string GetRemitenteNombre(RegistrarRadicacionEntranteRequestDto request)
        {
            return request.Remitente?.Nombre?.Trim() ?? string.Empty;
        }

        private static string GetDestinatarioNombre(RegistrarRadicacionEntranteRequestDto request)
        {
            return request.Destinatario?.Destinatario?.Trim() ?? string.Empty;
        }

        private static string GetRemitenteTexto(RegistrarRadicacionEntranteRequestDto request)
        {
            var nombre = GetRemitenteNombre(request);
            if (string.IsNullOrWhiteSpace(nombre))
            {
                return request.Remitente?.id_Dest_Ext > 0
                    ? request.Remitente.id_Dest_Ext.ToString()
                    : string.Empty;
            }

            return nombre;
        }

        private static long GetDestinatarioExternoId(RegistrarRadicacionEntranteRequestDto request)
        {
            if ((request.Remitente?.id_Dest_Ext ?? 0) > 0)
            {
                return request.Remitente!.id_Dest_Ext;
            }

            var campoIdentificacion = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "Destinatario_Externo_id_Dest_Ext", StringComparison.OrdinalIgnoreCase));

            if (long.TryParse(campoIdentificacion?.Valor, out var parsed) && parsed > 0)
            {
                return parsed;
            }

            return 0;
        }

        private static long GetRemitDestInternoId(RegistrarRadicacionEntranteRequestDto request)
        {
            if ((request.Destinatario?.id_Remit_Dest_Int ?? 0) > 0)
            {
                return request.Destinatario!.id_Remit_Dest_Int;
            }

            var campoInterno = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "Remit_Dest_Interno_id_Remit_Dest_Int", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.NombreCampo, "id_remit_dest_int", StringComparison.OrdinalIgnoreCase));

            if (long.TryParse(campoInterno?.Valor, out var parsed) && parsed > 0)
            {
                return parsed;
            }

            return 0;
        }

        private static int ResolveCodigoSede(RegistrarRadicacionEntranteRequestDto request, ParametrosRadicadosDto parametrosBackendResult)
        {
            var campoCodigoSede = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "Codigo_Sede", StringComparison.OrdinalIgnoreCase));
            if (int.TryParse(campoCodigoSede?.Valor, out var codigoSede) && codigoSede > 0)
            {
                return codigoSede;
            }

            return parametrosBackendResult.IdSedeNombre.IdSede > 0 ? parametrosBackendResult.IdSedeNombre.IdSede : 0;
        }

        private static int ResolveIdAreaRemitDestInterno(RegistrarRadicacionEntranteRequestDto request, ParametrosRadicadosDto parametrosBackendResult)
        {
            var campoIdArea = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "Id_area_remit_dest_interno", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.NombreCampo, "ID_AREA", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.NombreCampo, "id_area", StringComparison.OrdinalIgnoreCase));
            if (int.TryParse(campoIdArea?.Valor, out var idArea) && idArea > 0)
            {
                return idArea;
            }

            return parametrosBackendResult.NombreAreaRemitdest.IdArea > 0 ? parametrosBackendResult.NombreAreaRemitdest.IdArea : 0;
        }

    }

    public sealed class RegistroPlantillaBuildValues
    {
        public string ConsecutivoRadTexto { get; set; } = string.Empty;
        public string ConsecutivoCodBarraTexto { get; set; } = string.Empty;
        public string? Asunto { get; set; }
        public string DescripcionDocumento { get; set; } = string.Empty;
        public int NumeroFolios { get; set; }
        public string DestinatarioNombre { get; set; } = string.Empty;
        public string RemitenteTexto { get; set; } = string.Empty;
        public long DestinatarioExternoId { get; set; }
        public long RemitDestInternoId { get; set; }
        public string? AnexosCor { get; set; }
        public string? ExpedienteTexto { get; set; }
        public int? IdExpediente { get; set; }
        public string? CitaRadicado { get; set; }
        public DateTime? FechaLimiteRespuesta { get; set; }
        public string? NombreGabinete { get; set; }
        public int CodigoSede { get; set; }
        public int IdAreaRemitDestInterno { get; set; }
        public string? AreaRemitDestInterno { get; set; }
        public int? TipoDocEntrante { get; set; }
        public int? TipoFlujo { get; set; }
        public string? TipoRadicadoTexto { get; set; }
        public int IdTipoRadicado { get; set; }
        public int IdTipoPlantillaRdicado { get; set; }
        public int IdUsuarioRadicador { get; set; }
    }

    public sealed class RegistroPlantillaBuildResult
    {
        public RegistroPlantillaBuildResult(List<string> columns, DynamicParameters parameters)
        {
            Columns = columns;
            Parameters = parameters;
        }

        public List<string> Columns { get; }
        public DynamicParameters Parameters { get; }
    }
}

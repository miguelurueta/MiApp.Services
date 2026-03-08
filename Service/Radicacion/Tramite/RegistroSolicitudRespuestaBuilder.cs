using MiApp.DTOs.DTOs.Radicacion.Tramite;

namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroSolicitudRespuestaBuilder
    {
        RegistroSolicitudRespuestaBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            int idUsuarioGestion,
            int idRadicadoPlantilla,
            string radicadoTexto);
    }

    public sealed class RegistroSolicitudRespuestaBuilder : IRegistroSolicitudRespuestaBuilder
    {
        public RegistroSolicitudRespuestaBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            int idUsuarioGestion,
            int idRadicadoPlantilla,
            string radicadoTexto)
        {
            try
            {
                var remitDestInternoId = GetRemitDestInternoId(request);
                var idAreaRemitDestInterno = ResolveIdAreaRemitDestInterno(request, parametrosBackendResult);
                var idTipoRadicado = request.TipoRadicado?.IdTipoRadicado > 0 ? request.TipoRadicado.IdTipoRadicado : 0;
                var tramiteDocumento = string.IsNullOrWhiteSpace(request.Tipo_tramite?.Descripcion)
                    ? parametrosBackendResult.TipoDocEntrante.DescripcionDoc
                    : request.Tipo_tramite.Descripcion.Trim();

                var campos = new List<RegistroSolicitudRespuestaCampo>
                {
                    new(request.IdPlantilla, "system_plantilla_radicado_id_plantilla", "System_Plantilla_Radicado_id_Plantilla", "id_plantilla"),
                    new(idRadicadoPlantilla, "id_radicado_plantilla", "id_radicado"),
                    new(radicadoTexto, "RADICADO", "radicado"),
                    new(GetDestinatarioNombre(request), "DESTINATARIO", "destinatario"),
                    new(tramiteDocumento, "TRAMITE_DOCUMENTO", "tramite_documento"),
                    new(idUsuarioGestion, "ID_USER", "id_usuario_gestion_propietario"),
                    new(idUsuarioRadicador, "id_usuario_responsable", "id_usuario_radicador", "id_usuario"),
                    new(GetDestinatarioExternoId(request), "codigo_dest_externo"),
                    new(parametrosBackendResult.NombreAreaRemitdest.NombreArea, "AREA_RESPONSABLE", "area_responsable"),
                    new(parametrosBackendResult.NombreAreaRemitdest.CargoRemite, "CARGO_RESPONSABLE", "cargo_responsable"),
                    new(GetDestinatarioNombre(request), "USUARIO_RESPONSABLE", "usuario_responsable"),
                    new(idTipoRadicado, "IdtipoRadicado", "IdTipoRadicado"),
                    new(parametrosBackendResult.RemitDestInterno.Login_Usuario, "USER_OPER", "user_oper", "usuario_oper"),
                    new(request.ASUNTO, "asunto", "Asunto"),
                    new(request.TipoRadicado?.TipoRadicacion, "tipo_radicacion", "tipo_radicado", "TipoRadicado"),
                    new(remitDestInternoId, "ID_REMIT_DEST_INT", "id_remit_dest_int", "Remit_Dest_Interno_id_Remit_Dest_Int"),
                    new(idAreaRemitDestInterno, "ID_AREA", "id_area"),
                    new(ResolveFechaVence(request), "FECHA_VENCE", "fecha_vence"),
                    new(DateTime.UtcNow, "fecha_registro_utc", "fecha_registro", "Fecha_Registro")
                };

                return new RegistroSolicitudRespuestaBuildResult(campos);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"RegistroSolicitudRespuestaBuilder.Build fallo: {ex.Message}", ex);
            }
        }

        private static string GetDestinatarioNombre(RegistrarRadicacionEntranteRequestDto request)
        {
            return request.Destinatario?.Destinatario?.Trim() ?? string.Empty;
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

        private static DateTime ResolveFechaVence(RegistrarRadicacionEntranteRequestDto request)
        {
            if (DateTime.TryParse(request.FECHALIMITERESPUESTA, out var fecha))
            {
                return fecha.Date;
            }

            var campoFecha = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "FECHALIMITERESPUESTA", StringComparison.OrdinalIgnoreCase));
            if (DateTime.TryParse(campoFecha?.Valor, out fecha))
            {
                return fecha.Date;
            }

            return DateTime.UtcNow.Date;
        }
    }

    public sealed class RegistroSolicitudRespuestaBuildResult
    {
        public RegistroSolicitudRespuestaBuildResult(IReadOnlyList<RegistroSolicitudRespuestaCampo> campos)
        {
            Campos = campos;
        }

        public IReadOnlyList<RegistroSolicitudRespuestaCampo> Campos { get; }
    }

    public sealed class RegistroSolicitudRespuestaCampo
    {
        public RegistroSolicitudRespuestaCampo(object? valor, params string[] candidatos)
        {
            Valor = valor;
            Candidatos = candidatos
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .ToArray();
        }

        public object? Valor { get; }
        public IReadOnlyList<string> Candidatos { get; }
    }
}

using MiApp.DTOs.DTOs.Radicacion.Tramite;

namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroEstadoIniciallBuilder
    {
        RegistroEstadoIniciallBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            int idRadicadoPlantilla,
            int consecutivo,
            string consecutivoRadicadoTexto);
    }

    public sealed class RegistroEstadoIniciallBuilder : IRegistroEstadoIniciallBuilder
    {
        public RegistroEstadoIniciallBuildResult Build(
            RegistrarRadicacionEntranteRequestDto request,
            ParametrosRadicadosDto parametrosBackendResult,
            int idUsuarioRadicador,
            int idRadicadoPlantilla,
            int consecutivo,
            string consecutivoRadicadoTexto)
        {
            try
            {
                var remitDestInternoId = GetRemitDestInternoId(request);
                var tipoDocEntrante = ResolveTipoDocEntrante(request, parametrosBackendResult);
                var now = DateTime.UtcNow;

                var campos = new List<RegistroEstadoIniciallCampo>
                {
                    new(request.IdPlantilla, "system_plantilla_radicado_id_Plantilla", "System_Plantilla_Radicado_id_Plantilla", "id_plantilla"),
                    new(idRadicadoPlantilla, "id_radicado", "id_radicado_plantilla"),
                    new(consecutivoRadicadoTexto, "consecutivo_radicado"),
                    new(consecutivo, "consecutivo"),
                    new(now, "fecha_registro", "fecha_registro_utc"),
                    new(1, "estado"),
                    new(GetRemitenteTexto(request), "remitente"),
                    new(idUsuarioRadicador, "id_usuario_radicado", "id_usuario"),
                    new(remitDestInternoId, "ID_REMIT_DEST_INT", "id_remit_dest_int", "Remit_Dest_Interno_id_Remit_Dest_Int"),
                    new(0, "id_tarea_workflow"),
                    new(tipoDocEntrante, "tipo_doc_entrante_id_Tipo_Doc_Entrante"),
                    new(request.IdPlantilla, "tipo_plantilla_radicado"),
                    new(string.Empty, "log_error_wf_asing")
                };

                return new RegistroEstadoIniciallBuildResult(campos);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"RegistroEstadoIniciallBuilder.Build fallo: {ex.Message}", ex);
            }
        }

        private static string GetRemitenteNombre(RegistrarRadicacionEntranteRequestDto request)
        {
            return request.Remitente?.Nombre?.Trim() ?? string.Empty;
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

        private static int? ResolveTipoDocEntrante(RegistrarRadicacionEntranteRequestDto request, ParametrosRadicadosDto parametrosBackendResult)
        {
            if (request.Tipo_tramite?.tipo_doc_entrante > 0)
            {
                return request.Tipo_tramite.tipo_doc_entrante;
            }

            var campoTipoDocEntrante = request.Campos.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, "tipo_doc_entrante_id_tipo_doc_entrante", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.NombreCampo, "tipo_doc_entrante", StringComparison.OrdinalIgnoreCase));
            if (int.TryParse(campoTipoDocEntrante?.Valor, out var idTipoDoc) && idTipoDoc > 0)
            {
                return idTipoDoc;
            }

            return parametrosBackendResult.TipoDocEntrante.IdTipoDocEntrante > 0
                ? parametrosBackendResult.TipoDocEntrante.IdTipoDocEntrante
                : null;
        }
    }

    public sealed class RegistroEstadoIniciallBuildResult
    {
        public RegistroEstadoIniciallBuildResult(IReadOnlyList<RegistroEstadoIniciallCampo> campos)
        {
            Campos = campos;
        }

        public IReadOnlyList<RegistroEstadoIniciallCampo> Campos { get; }
    }

    public sealed class RegistroEstadoIniciallCampo
    {
        public RegistroEstadoIniciallCampo(object? valor, params string[] candidatos)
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

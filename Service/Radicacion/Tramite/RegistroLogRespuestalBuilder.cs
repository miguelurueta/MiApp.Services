using MiApp.Models.Models.GestorDocumental.Common.Audit;

namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroLogRespuestalBuilder
    {
        RegistroLogRespuestalBuildResult Build(
            int idRespuesta,
            int idUsuarioRadicador,
            int idUsuarioGestion,
            string ipUsuario,
            string moduloRegistro,
            string userOper);
    }

    public sealed class RegistroLogRespuestalBuilder : IRegistroLogRespuestalBuilder
    {
        public RegistroLogRespuestalBuildResult Build(
            int idRespuesta,
            int idUsuarioRadicador,
            int idUsuarioGestion,
            string ipUsuario,
            string moduloRegistro,
            string userOper)
        {
            try
            {
                var now = DateTime.UtcNow;
                var moduloOficial = ResolveModuloRadicacion(moduloRegistro);
                var campos = new List<RegistroLogRespuestalCampo>
                {
                    new(idRespuesta, "id_respuesta", "id_respuesta_radicado"),
                    new(idUsuarioGestion, "ID_USER"),
                    new(idUsuarioRadicador, "id_usuario", "id_usuario_responsable", "id_usuario_radicador"),
                    new(now, "DATE_TRANS", "date_trans"),
                    new(now.ToString("HH:mm:ss"), "HORA_REGISTRO", "hora_registro"),
                    new(ipUsuario, "IP_TRANS", "ip_trans", "ip_usuario"),
                    new(moduloOficial, "MODULO_REGISTRO", "modulo_registro"),
                    new(userOper, "USER_OPER", "user_oper", "usuario_oper"),
                    new("Registro inicial de respuesta", "desc_operacion", "descripcion", "observacion"),
                    new(now, "fecha_operacion_utc", "fecha_operacion", "fecha_registro")
                };

                return new RegistroLogRespuestalBuildResult(campos);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"RegistroLogRespuestalBuilder.Build fallo: {ex.Message}", ex);
            }
        }

        private static string ResolveModuloRadicacion(string? moduloRegistro)
        {
            if (string.IsNullOrWhiteSpace(moduloRegistro))
            {
                return AuditModuleCatalog.Radicacion;
            }

            if (!AuditModuleCatalog.TryNormalize(moduloRegistro, out var normalized) ||
                !string.Equals(normalized, AuditModuleCatalog.Radicacion, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"ModuloRegistro invalido para radicacion: {moduloRegistro.Trim()}");
            }

            return normalized;
        }
    }

    public sealed class RegistroLogRespuestalBuildResult
    {
        public RegistroLogRespuestalBuildResult(IReadOnlyList<RegistroLogRespuestalCampo> campos)
        {
            Campos = campos;
        }

        public IReadOnlyList<RegistroLogRespuestalCampo> Campos { get; }
    }

    public sealed class RegistroLogRespuestalCampo
    {
        public RegistroLogRespuestalCampo(object? valor, params string[] candidatos)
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

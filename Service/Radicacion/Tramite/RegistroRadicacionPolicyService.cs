using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Models.Models.Radicacion.TipoTramite;

namespace MiApp.Repository.Repositorio.Radicador.Tramite
{
    public interface IRegistroRadicacionPolicyService
    {
        RegistroRadicacionDecision Evaluate(
            RegistrarRadicacionEntranteRequestDto request,
            TipoDocEntrante citaEstructuraTipoDoEntrante);
    }

    public sealed class RegistroRadicacionPolicyService : IRegistroRadicacionPolicyService
    {
        public RegistroRadicacionDecision Evaluate(
            RegistrarRadicacionEntranteRequestDto request,
            TipoDocEntrante citaEstructuraTipoDoEntrante)
        {
            var tipoModuloRadicacion = request?.tipoModuloRadicacion > 0
                ? request.tipoModuloRadicacion
                : citaEstructuraTipoDoEntrante?.util_tipo_modulo_envio ?? 1;
            var ejecutaQ06Q07 = citaEstructuraTipoDoEntrante?.requiere_respuesta == 1;
            var ejecutaQ08 = tipoModuloRadicacion == 2
                || tipoModuloRadicacion == 3;
            var ejecutaQ09 = string.Equals(
                request?.TipoRadicado?.TipoRadicacion,
                "PQR",
                StringComparison.OrdinalIgnoreCase);

            return new RegistroRadicacionDecision
            {
                EjecutaQ06Q07 = ejecutaQ06Q07,
                EjecutaQ08 = ejecutaQ08,
                EjecutaQ09 = ejecutaQ09
            };
        }
    }

    public sealed class RegistroRadicacionDecision
    {
        public bool EjecutaQ06Q07 { get; set; }
        public bool EjecutaQ08 { get; set; }
        public bool EjecutaQ09 { get; set; }
    }
}

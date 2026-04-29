using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestionCorrespondencia.Firmas
{
    public interface IServiceSolicitaFirmasDocumentoRespuestaOrquestado
    {
        Task<AppResponses<List<ResponseDropdownDto>>> SolicitaFirmasDocumentoRespuestaOrquestadoAsync(
            int idUsuarioGestion,
            long idSolicitudAprobacion,
            int usuarioId,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaFirmasDocumentoRespuestaOrquestado : IServiceSolicitaFirmasDocumentoRespuestaOrquestado
    {
        private readonly IServiceSolicitaUsuarioPrincipalRespuesta _usuarioPrincipalService;
        private readonly IServiceSolicitaListaFirmasAutorizadasDocumento _firmasAutorizadasService;
        private readonly IServiceSolicitaListaFirmasPermitidasSolicitudAprobacion _firmasPermitidasSolicitudService;

        public ServiceSolicitaFirmasDocumentoRespuestaOrquestado(
            IServiceSolicitaUsuarioPrincipalRespuesta usuarioPrincipalService,
            IServiceSolicitaListaFirmasAutorizadasDocumento firmasAutorizadasService,
            IServiceSolicitaListaFirmasPermitidasSolicitudAprobacion firmasPermitidasSolicitudService)
        {
            _usuarioPrincipalService = usuarioPrincipalService;
            _firmasAutorizadasService = firmasAutorizadasService;
            _firmasPermitidasSolicitudService = firmasPermitidasSolicitudService;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaFirmasDocumentoRespuestaOrquestadoAsync(
            int idUsuarioGestion,
            long idSolicitudAprobacion,
            int usuarioId,
            string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (idUsuarioGestion <= 0)
                {
                    return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
                }

                if (idSolicitudAprobacion <= 0)
                {
                    return Validation("idSolicitudAprobacion", "IdSolicitudAprobacion requerido");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioId", "Claim invalido: usuarioid");
                }

                var alias = defaultDbAlias.Trim();

                var principal = await _usuarioPrincipalService.SolicitaUsuarioPrincipalRespuestaAsync(
                    idUsuarioGestion,
                    usuarioId,
                    alias);
                if (!principal.success)
                {
                    return new AppResponses<List<ResponseDropdownDto>>
                    {
                        success = false,
                        message = principal.message,
                        data = [],
                        meta = principal.meta,
                        errors = principal.errors
                    };
                }

                var firmasAutorizadas = await _firmasAutorizadasService.SolicitaListaFirmasAutorizadasDocumentoAsync(
                    idUsuarioGestion,
                    usuarioId,
                    alias);
                if (!firmasAutorizadas.success)
                {
                    return firmasAutorizadas;
                }

                var firmasPermitidas = await _firmasPermitidasSolicitudService.SolicitaListaFirmasPermitidasPorSolicitudAsync(
                    idSolicitudAprobacion,
                    usuarioId,
                    alias);
                if (!firmasPermitidas.success)
                {
                    return firmasPermitidas;
                }

                var resultado = new List<ResponseDropdownDto>();

                if (principal.data != null)
                {
                    resultado.Add(principal.data);
                }

                foreach (var firma in firmasAutorizadas.data)
                {
                    if (resultado.All(x => x.Id != firma.Id))
                    {
                        resultado.Add(firma);
                    }
                }

                foreach (var firma in firmasPermitidas.data)
                {
                    if (resultado.All(x => x.Id != firma.Id))
                    {
                        resultado.Add(firma);
                    }
                }

                if (resultado.Count == 0)
                {
                    return new AppResponses<List<ResponseDropdownDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = [],
                        meta = new AppMeta { Status = "empty" },
                        errors = []
                    };
                }

                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = true,
                    message = "YES",
                    data = resultado.Take(100).ToList(),
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaFirmasDocumentoRespuestaOrquestado",
                    data = [],
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idUsuarioGestion",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<List<ResponseDropdownDto>> Validation(string field, string message)
        {
            return new AppResponses<List<ResponseDropdownDto>>
            {
                success = false,
                message = message,
                data = [],
                meta = new AppMeta { Status = "error" },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}

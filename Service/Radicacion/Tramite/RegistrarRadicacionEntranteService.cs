using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRegistrarRadicacionEntranteService
    {
        Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    public sealed class RegistrarRadicacionEntranteService : IRegistrarRadicacionEntranteService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _systemPlantillaRadicadoRepository;
        private readonly IRegistrarRadicacionEntranteRepository _registrarRepository;

        public RegistrarRadicacionEntranteService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR systemPlantillaRadicadoRepository,
            IRegistrarRadicacionEntranteRepository registrarRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _systemPlantillaRadicadoRepository = systemPlantillaRadicadoRepository;
            _registrarRepository = registrarRepository;
        }

        public async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            if (request.IdPlantilla <= 0)
            {
                return Validation("IdPlantilla", "IdPlantilla requerido");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Validation("idUsuarioGestion", "Usuario de gestion no encontrado");
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation("Relacion_Id_Usuario_Radicacion", "Usuario radicador relacionado invalido");
                }

                var requestCanonico = CanonicalizarRequest(request);
                var estructuraPlantilla = await _systemPlantillaRadicadoRepository
                    .SolicitaEstructuraPlantillaRadicacion(requestCanonico.IdPlantilla, defaultDbAlias);

                if (!estructuraPlantilla.Success || estructuraPlantilla.Data == null)
                {
                    return Validation("IdPlantilla", $"No se encontró estructura para idPlantilla={requestCanonico.IdPlantilla}");
                }

                return await _registrarRepository.RegistrarRadicacionEntranteAsync(
                    requestCanonico,
                    idUsuarioRadicacion,
                    defaultDbAlias,
                    estructuraPlantilla.Data);
            }
            catch (Exception ex)
            {
                return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = "Error al registrar radicacion entrante",
                    errors =
                    [
                        new AppError
                        {
                            Field = "RegistrarRadicacionEntranteAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<RegistrarRadicacionEntranteResponseDto> Validation(string field, string message)
        {
            return new AppResponses<RegistrarRadicacionEntranteResponseDto>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = null!
            };
        }

        private static RegistrarRadicacionEntranteRequestDto CanonicalizarRequest(RegistrarRadicacionEntranteRequestDto request)
        {
            var campos = request.Campos
                .Where(c => c != null && c.IdDetallePlantillaRadicado > 0 && !string.IsNullOrWhiteSpace(c.NombreCampo))
                .Select(c => new CampoRadicacionDto
                {
                    IdDetallePlantillaRadicado = c.IdDetallePlantillaRadicado,
                    NombreCampo = c.NombreCampo.Trim(),
                    Valor = c.Valor?.Trim() ?? string.Empty
                })
                .ToList();

            var radicadosRelacionados = request.RadicadosRelacionados
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            return new RegistrarRadicacionEntranteRequestDto
            {
                IdPlantilla = request.IdPlantilla,
                TipoRadicacion = request.TipoRadicacion?.Trim() ?? string.Empty,
                Asunto = request.Asunto?.Trim() ?? string.Empty,
                Remitente = request.Remitente?.Trim() ?? string.Empty,
                IdExpediente = request.IdExpediente,
                EsRelacionado = request.EsRelacionado,
                RadicadosRelacionados = radicadosRelacionados,
                Campos = campos
            };
        }
    }
}

using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.TipoTramite;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface ISolicitaEstructuraTipoDocEntranteService
    {
        Task<AppResponses<TipoDocEntrante>> SolicitaEstructuraTipoDocEntranteAsync(
            int idTipoDocEntrante,
            string defaultDbAlias);
    }

    public sealed class SolicitaEstructuraTipoDocEntranteService : ISolicitaEstructuraTipoDocEntranteService
    {
        private readonly ITipoDocEntranteR _tipoDocEntranteRepository;

        public SolicitaEstructuraTipoDocEntranteService(ITipoDocEntranteR tipoDocEntranteRepository)
        {
            _tipoDocEntranteRepository = tipoDocEntranteRepository;
        }

        public async Task<AppResponses<TipoDocEntrante>> SolicitaEstructuraTipoDocEntranteAsync(
            int idTipoDocEntrante,
            string defaultDbAlias)
        {
            if (idTipoDocEntrante <= 0)
            {
                return Validation("idTipoDocEntrante", "Id de tipo documento entrante requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            try
            {
                var tipoDocResult = await _tipoDocEntranteRepository
                    .SolicitaEstructuraTipoDoEntrante(idTipoDocEntrante, defaultDbAlias);

                if (!tipoDocResult.success || tipoDocResult.data == null)
                {
                    return new AppResponses<TipoDocEntrante>
                    {
                        success = false,
                        message = tipoDocResult.message,
                        errors = tipoDocResult.errors,
                        data = null!
                    };
                }

                return new AppResponses<TipoDocEntrante>
                {
                    success = true,
                    message = "YES",
                    data = tipoDocResult.data,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<TipoDocEntrante>
                {
                    success = false,
                    message = "Error consultando estructura de tipo documento entrante",
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "SolicitaEstructuraTipoDocEntrante",
                            Message = ex.Message
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<TipoDocEntrante> Validation(string field, string message)
        {
            return new AppResponses<TipoDocEntrante>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ],
                data = null!
            };
        }
    }
}

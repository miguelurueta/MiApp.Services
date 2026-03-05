using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IFlujoInicialRadicacionService
    {
        Task<AppResponses<FlujoInicialDto>> ObtenerFlujoInicialAsync(int idTipoTramite, string defaultDbAlias);
    }

    public sealed class FlujoInicialRadicacionService : IFlujoInicialRadicacionService
    {
        public Task<AppResponses<FlujoInicialDto>> ObtenerFlujoInicialAsync(int idTipoTramite, string defaultDbAlias)
        {
            if (idTipoTramite <= 0)
            {
                return Task.FromResult(new AppResponses<FlujoInicialDto>
                {
                    success = false,
                    message = "IdTipoTramite requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "idTipoTramite",
                            Message = "IdTipoTramite requerido",
                            Type = "Validation"
                        }
                    ],
                    data = null!
                });
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Task.FromResult(new AppResponses<FlujoInicialDto>
                {
                    success = false,
                    message = "DefaultDbAlias requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "defaultDbAlias",
                            Message = "DefaultDbAlias requerido",
                            Type = "Validation"
                        }
                    ],
                    data = null!
                });
            }

            return Task.FromResult(new AppResponses<FlujoInicialDto>
            {
                success = true,
                message = "OK",
                errors = [],
                data = new FlujoInicialDto
                {
                    IdTipoTramite = idTipoTramite,
                    CodigoFlujo = $"FLUJO-{idTipoTramite}",
                    ActividadInicial = "Radicar"
                }
            });
        }
    }
}

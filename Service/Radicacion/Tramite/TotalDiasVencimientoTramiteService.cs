using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface ITotalDiasVencimientoTramiteService
    {
        /// <summary>
        /// Orquesta la consulta de dias vencidos de un tramite por plantilla.
        /// </summary>
        /// <param name="idPlantilla">Identificacion de la plantilla de radicado.</param>
        /// <param name="idTipoTramite">Identificacion del tipo de tramite.</param>
        /// <param name="defaultDbAlias">Alias de conexion a la base de datos.</param>
        /// <returns>Respuesta estandar AppResponses con el total de dias vencidos.</returns>
        Task<AppResponses<int>> ServiceSolicitaTotalDiasVencimientoTramite(int idPlantilla, int idTipoTramite, string defaultDbAlias);
    }

    public sealed class TotalDiasVencimientoTramiteService : ITotalDiasVencimientoTramiteService
    {
        private readonly ITotalDiasVencimientoTramiteRepository _repository;

        public TotalDiasVencimientoTramiteService(ITotalDiasVencimientoTramiteRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<int>> ServiceSolicitaTotalDiasVencimientoTramite(int idPlantilla, int idTipoTramite, string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = "DefaultDbAlias requerido",
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Message = "DefaultDbAlias requerido",
                            Field = "defaultDbAlias"
                        }
                    ],
                    data = 0
                };
            }

            try
            {
                var result = await _repository.SolicitaTotalDiasVencimientoTramite(idPlantilla, idTipoTramite, defaultDbAlias);
                if (!result.success)
                {
                    return new AppResponses<int>
                    {
                        success = false,
                        message = result.message,
                        errors = result.errors,
                        data = 0
                    };
                }

                return new AppResponses<int>
                {
                    success = true,
                    message = result.message,
                    errors = [],
                    data = result.data
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = "Error inesperado en el servicio de dias vencidos",
                    errors = new[]
                    {
                        new AppError
                        {
                            Type = "Technical",
                            Message = ex.Message,
                            Field = "IdTipoTramite"
                        }
                    },
                    data = 0
                };
            }
        }
    }
}

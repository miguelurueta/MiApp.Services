using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IListaDiasFeriadosTramiteService
    {
        /// <summary>
        /// Orquesta la consulta de la lista de dias feriados activos.
        /// </summary>
        /// <param name="defaultDbAlias">Alias de conexion a la base de datos.</param>
        /// <returns>Respuesta estandar AppResponses con fechas en formato yyyy-MM-dd.</returns>
        Task<AppResponses<List<string>>> ServiceSolicitaListaDiasFeriados(string defaultDbAlias);
    }

    public sealed class ListaDiasFeriadosTramiteService : IListaDiasFeriadosTramiteService
    {
        private readonly IListaDiasFeriadosTramiteRepository _repository;

        public ListaDiasFeriadosTramiteService(IListaDiasFeriadosTramiteRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<string>>> ServiceSolicitaListaDiasFeriados(string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return new AppResponses<List<string>>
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
                    data = []
                };
            }

            try
            {
                var result = await _repository.SolicitaListaDiasFeriados(defaultDbAlias);
                if (!result.success)
                {
                    return new AppResponses<List<string>>
                    {
                        success = false,
                        message = result.message,
                        errors = result.errors,
                        data = []
                    };
                }

                return new AppResponses<List<string>>
                {
                    success = true,
                    message = result.message,
                    errors = [],
                    data = result.data ?? []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<string>>
                {
                    success = false,
                    message = "Error inesperado en el servicio de dias feriados",
                    errors =
                    [
                        new AppError
                        {
                            Type = "Technical",
                            Message = ex.Message,
                            Field = "IdTipoTramite"
                        }
                    ],
                    data = []
                };
            }
        }
    }
}

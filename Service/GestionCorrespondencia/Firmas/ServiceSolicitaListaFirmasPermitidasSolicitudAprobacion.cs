using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestionCorrespondencia.Firmas;

namespace MiApp.Services.Service.GestionCorrespondencia.Firmas
{
    public interface IServiceSolicitaListaFirmasPermitidasSolicitudAprobacion
    {
        Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaFirmasPermitidasPorSolicitudAsync(
            long idSolicitudAprobacion,
            int usuarioId,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaListaFirmasPermitidasSolicitudAprobacion : IServiceSolicitaListaFirmasPermitidasSolicitudAprobacion
    {
        private readonly ISolicitaListaFirmasPermitidasSolicitudAprobacionRepository _repository;

        public ServiceSolicitaListaFirmasPermitidasSolicitudAprobacion(
            ISolicitaListaFirmasPermitidasSolicitudAprobacionRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaFirmasPermitidasPorSolicitudAsync(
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

                if (usuarioId <= 0)
                {
                    return Validation("usuarioId", "No autorizado");
                }

                if (idSolicitudAprobacion <= 0)
                {
                    return Validation("idSolicitudAprobacion", "IdSolicitudAprobacion requerido");
                }

                var rows = await _repository.SolicitaListaFirmasPermitidasPorSolicitudAsync(
                    idSolicitudAprobacion,
                    defaultDbAlias.Trim());

                var mapped = rows
                    .GroupBy(x => x.Id)
                    .Select(g =>
                    {
                        var row = g.First();
                        var nombre = string.IsNullOrWhiteSpace(row.NombreRemitente)
                            ? "Sin nombre"
                            : row.NombreRemitente.Trim();
                        var cargo = string.IsNullOrWhiteSpace(row.CargoRemite)
                            ? string.Empty
                            : row.CargoRemite.Trim();

                        return new ResponseDropdownDto
                        {
                            Id = row.Id,
                            Descripcion = string.IsNullOrWhiteSpace(cargo) ? nombre : $"{nombre} - {cargo}"
                        };
                    })
                    .Take(100)
                    .ToList();

                if (mapped.Count == 0)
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
                    data = mapped,
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaListaFirmasPermitidasPorSolicitud",
                    data = [],
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idSolicitudAprobacion",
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

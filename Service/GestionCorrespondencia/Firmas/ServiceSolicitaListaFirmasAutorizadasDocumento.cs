using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestionCorrespondencia.Firmas;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.Firmas
{
    public interface IServiceSolicitaListaFirmasAutorizadasDocumento
    {
        Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaFirmasAutorizadasDocumentoAsync(
            long idUsuarioAutorizado,
            int usuarioId,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaListaFirmasAutorizadasDocumento : IServiceSolicitaListaFirmasAutorizadasDocumento
    {
        private readonly ISolicitaListaFirmasAutorizadasDocumentoRepository _repository;
        private readonly ILogger<ServiceSolicitaListaFirmasAutorizadasDocumento> _logger;

        public ServiceSolicitaListaFirmasAutorizadasDocumento(
            ISolicitaListaFirmasAutorizadasDocumentoRepository repository,
            ILogger<ServiceSolicitaListaFirmasAutorizadasDocumento> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaFirmasAutorizadasDocumentoAsync(
            long idUsuarioAutorizado,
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

                if (idUsuarioAutorizado <= 0)
                {
                    return Validation("idUsuarioAutorizado", "IdUsuarioAutorizado requerido");
                }

                if (usuarioId != idUsuarioAutorizado)
                {
                    return Validation("usuarioId", "No autorizado");
                }

                var rows = await _repository.SolicitaListaFirmasAutorizadasDocumentoAsync(
                    idUsuarioAutorizado,
                    defaultDbAlias.Trim());

                var deduped = rows
                    .GroupBy(x => x.Id)
                    .Select(g => g.First())
                    .ToList();

                var truncated = deduped.Count > 100;
                var mapped = deduped
                    .Take(100)
                    .Select(row =>
                    {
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
                    .ToList();

                if (truncated)
                {
                    _logger.LogWarning(
                        "SolicitaListaFirmasAutorizadasDocumentoAsync: truncado a 100 idUsuarioAutorizado={IdUsuarioAutorizado} usuarioId={UsuarioId} alias={Alias} cantidadInicial={CantidadInicial}",
                        idUsuarioAutorizado,
                        usuarioId,
                        defaultDbAlias,
                        deduped.Count);
                }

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
                _logger.LogError(
                    ex,
                    "SolicitaListaFirmasAutorizadasDocumentoAsync: error idUsuarioAutorizado={IdUsuarioAutorizado} usuarioId={UsuarioId}",
                    idUsuarioAutorizado,
                    usuarioId);

                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaListaFirmasAutorizadasDocumento",
                    data = [],
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idUsuarioAutorizado",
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

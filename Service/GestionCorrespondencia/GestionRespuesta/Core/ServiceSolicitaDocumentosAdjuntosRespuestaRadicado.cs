using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.Core;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core
{
    public interface IServiceSolicitaDocumentosAdjuntosRespuestaRadicado
    {
        Task<AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(long idRespuestaRadicado, string defaultDbAlias);
    }

    public sealed class ServiceSolicitaDocumentosAdjuntosRespuestaRadicado : IServiceSolicitaDocumentosAdjuntosRespuestaRadicado
    {
        private readonly ISolicitaDocumentosAdjuntosRespuestaRadicadoRepository _repository;

        public ServiceSolicitaDocumentosAdjuntosRespuestaRadicado(ISolicitaDocumentosAdjuntosRespuestaRadicadoRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(long idRespuestaRadicado, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (idRespuestaRadicado <= 0)
                {
                    return Validation("idRespuestaRadicado", "IdRespuestaRadicado requerido");
                }

                var result = await _repository.SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(idRespuestaRadicado, defaultDbAlias.Trim());
                if (!result.success)
                {
                    return new AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        meta = result.meta,
                        errors = result.errors
                    };
                }

                var data = (result.data ?? [])
                    .GroupBy(x => new { x.IdAnexoRespuesta, x.IdRespuestaRadicado, x.TipoAdjunto, x.IdImagen })
                    .Select(g => g.First())
                    .Take(100)
                    .ToList();

                if (data.Count == 0)
                {
                    return new AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = [],
                        meta = new AppMeta { Status = "empty" },
                        errors = []
                    };
                }

                return new AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>
                {
                    success = true,
                    message = "YES",
                    data = data,
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaDocumentosAdjuntosRespuestaRadicado",
                    data = [],
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idRespuestaRadicado",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>> Validation(string field, string message)
        {
            return new AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>
            {
                success = false,
                message = message,
                data = [],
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

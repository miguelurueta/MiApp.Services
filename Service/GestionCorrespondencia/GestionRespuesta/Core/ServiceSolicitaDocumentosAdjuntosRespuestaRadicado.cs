using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.Core;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core
{
    public interface IServiceSolicitaDocumentosAdjuntosRespuestaRadicado
    {
        Task<AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(long idRespuestaRadicado, string defaultDbAlias);
        Task<AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(long idRespuestaRadicado, int usuarioId, string defaultDbAlias);
        Task<AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(
            long idRespuestaRadicado,
            int usuarioId,
            string defaultDbAlias,
            DocumentoAdjuntoRespuestaRadicadoQueryDto query);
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
            return await SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(idRespuestaRadicado, 0, defaultDbAlias);
        }

        public async Task<AppResponses<List<DocumentoAdjuntoRespuestaRadicadoDto>>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(
            long idRespuestaRadicado,
            int usuarioId,
            string defaultDbAlias)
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

                if (usuarioId < 0)
                {
                    return Validation("usuarioid", "UsuarioId invalido");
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
                            Message = "Error no controlado al listar anexos de respuesta"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>> SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(
            long idRespuestaRadicado,
            int usuarioId,
            string defaultDbAlias,
            DocumentoAdjuntoRespuestaRadicadoQueryDto query)
        {
            try
            {
                var validation = ValidateCanonical(idRespuestaRadicado, usuarioId, defaultDbAlias);
                if (validation is not null)
                {
                    return validation;
                }

                var normalized = Normalize(query);
                var access = await _repository.UsuarioTieneAccesoRespuestaRadicadoAsync(idRespuestaRadicado, usuarioId, defaultDbAlias.Trim());
                if (!access.success)
                {
                    return new AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>
                    {
                        success = false,
                        message = access.message,
                        data = EmptyList(idRespuestaRadicado, normalized),
                        meta = access.meta,
                        errors = access.errors
                    };
                }

                if (!access.data)
                {
                    return new AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>
                    {
                        success = false,
                        message = "Usuario sin acceso a la respuesta radicada",
                        data = EmptyList(idRespuestaRadicado, normalized),
                        meta = new AppMeta { Status = "forbidden" },
                        errors =
                        [
                            new AppError
                            {
                                Type = "Security",
                                Field = "usuarioid",
                                Message = "Usuario sin acceso a la respuesta radicada",
                                Code = "DOCUMENTOS_ADJUNTOS_RESPUESTA_FORBIDDEN",
                                UserMessage = "No tiene permisos para consultar los anexos de esta respuesta."
                            }
                        ]
                    };
                }

                return await _repository.SolicitaDocumentosAdjuntosRespuestaRadicadoAsync(
                    idRespuestaRadicado,
                    defaultDbAlias.Trim(),
                    normalized);
            }
            catch (Exception)
            {
                return new AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaDocumentosAdjuntosRespuestaRadicado",
                    data = new DocumentoAdjuntoRespuestaRadicadoListDto { IdRespuestaRadicado = idRespuestaRadicado },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idRespuestaRadicado",
                            Message = "Error no controlado al listar anexos de respuesta"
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

        private static AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>? ValidateCanonical(
            long idRespuestaRadicado,
            int usuarioId,
            string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ValidationCanonical("defaultDbAlias", "DefaultDbAlias requerido", idRespuestaRadicado);
            }

            if (idRespuestaRadicado <= 0)
            {
                return ValidationCanonical("idRespuestaRadicado", "IdRespuestaRadicado requerido", idRespuestaRadicado);
            }

            if (usuarioId <= 0)
            {
                return ValidationCanonical("usuarioid", "UsuarioId invalido", idRespuestaRadicado);
            }

            return null;
        }

        private static AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto> ValidationCanonical(
            string field,
            string message,
            long idRespuestaRadicado)
        {
            return new AppResponses<DocumentoAdjuntoRespuestaRadicadoListDto>
            {
                success = false,
                message = message,
                data = new DocumentoAdjuntoRespuestaRadicadoListDto { IdRespuestaRadicado = idRespuestaRadicado },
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

        private static DocumentoAdjuntoRespuestaRadicadoQueryDto Normalize(DocumentoAdjuntoRespuestaRadicadoQueryDto? query)
        {
            var source = query ?? new DocumentoAdjuntoRespuestaRadicadoQueryDto();
            var sortField = NormalizeSortField(source.SortField);

            return new DocumentoAdjuntoRespuestaRadicadoQueryDto
            {
                Page = source.Page <= 0 ? 1 : source.Page,
                PageSize = source.PageSize <= 0 ? 25 : Math.Min(source.PageSize, 100),
                SortField = sortField,
                SortDir = string.Equals(source.SortDir, "ASC", StringComparison.OrdinalIgnoreCase) ? "ASC" : "DESC",
                IncludeTotal = source.IncludeTotal
            };
        }

        private static string NormalizeSortField(string? sortField)
        {
            return sortField?.Trim() switch
            {
                "idImagen" => "idImagen",
                "nombreArchivo" => "nombreArchivo",
                "gabinete" => "gabinete",
                _ => "idAnexoRespuesta"
            };
        }

        private static DocumentoAdjuntoRespuestaRadicadoListDto EmptyList(long idRespuestaRadicado, DocumentoAdjuntoRespuestaRadicadoQueryDto query)
        {
            return new DocumentoAdjuntoRespuestaRadicadoListDto
            {
                IdRespuestaRadicado = idRespuestaRadicado,
                Page = query.Page,
                PageSize = query.PageSize,
                TotalRecords = 0,
                Items = []
            };
        }
    }
}

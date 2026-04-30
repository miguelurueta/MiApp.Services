using System.Collections.Concurrent;
using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestionCorrespondencia.TiposRespuesta;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.TiposRespuesta
{
    public interface IServiceSolicitaListaTiposRespuesta
    {
        Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaTiposRespuestaAsync(string defaultDbAlias, string requestId);
    }

    public sealed class ServiceSolicitaListaTiposRespuesta : IServiceSolicitaListaTiposRespuesta
    {
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
        private static readonly ConcurrentDictionary<string, CacheEntry> Cache = new();
        private readonly ISolicitaListaTiposRespuestaRepository _repository;
        private readonly ILogger<ServiceSolicitaListaTiposRespuesta> _logger;

        public ServiceSolicitaListaTiposRespuesta(
            ISolicitaListaTiposRespuestaRepository repository,
            ILogger<ServiceSolicitaListaTiposRespuesta> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaTiposRespuestaAsync(string defaultDbAlias, string requestId)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            var alias = defaultDbAlias.Trim();
            var cacheKey = $"catalogo:ra_tipo_respuesta:{alias}";

            try
            {
                var cachedData = TryGetCache(cacheKey);
                if (cachedData != null)
                {
                    _logger.LogInformation(
                        "SolicitaListaTiposRespuestaAsync: cache hit alias={Alias} requestId={RequestId} count={Count}",
                        alias,
                        requestId,
                        cachedData.Count);
                    return SuccessResponse(cachedData, true);
                }

                _logger.LogInformation(
                    "SolicitaListaTiposRespuestaAsync: cache miss alias={Alias} requestId={RequestId}",
                    alias,
                    requestId);

                var rows = await _repository.SolicitaListaTiposRespuestaAsync(alias);
                if (rows.Count == 0)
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

                SetCache(cacheKey, rows);
                return SuccessResponse(rows, false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SolicitaListaTiposRespuestaAsync: error alias={Alias} requestId={RequestId}", alias, requestId);
                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = false,
                    message = "Error consultando tipos de respuesta",
                    data = [],
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "defaultDbAlias",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static List<ResponseDropdownDto>? TryGetCache(string cacheKey)
        {
            if (!Cache.TryGetValue(cacheKey, out var entry))
            {
                return null;
            }

            if (entry.ExpiresAtUtc <= DateTime.UtcNow)
            {
                Cache.TryRemove(cacheKey, out _);
                return null;
            }

            return entry.Rows;
        }

        private static void SetCache(string cacheKey, List<ResponseDropdownDto> rows)
        {
            Cache[cacheKey] = new CacheEntry(DateTime.UtcNow.Add(CacheTtl), rows);
        }

        private static AppResponses<List<ResponseDropdownDto>> SuccessResponse(List<ResponseDropdownDto> data, bool cacheHit)
        {
            return new AppResponses<List<ResponseDropdownDto>>
            {
                success = true,
                message = cacheHit ? "YES (cache)" : "YES",
                data = data,
                meta = new AppMeta
                {
                    Status = "success"
                },
                errors = []
            };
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

        private sealed record CacheEntry(DateTime ExpiresAtUtc, List<ResponseDropdownDto> Rows);
    }
}

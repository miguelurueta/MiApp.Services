using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
using MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
    public interface ITercerosPlantillaUbicacionService
    {
        Task<AppResponses<TerceroUbicacionMetadataDto>> ObtenerMetadataFormularioAsync(int idScript, IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata, IDictionary<string, object?> valores, string defaultDbAlias, string requestId, int? usuarioId = null);
        Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerPaisesAsync(int idScript, string defaultDbAlias, string requestId, int? usuarioId = null);
        Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerDepartamentosPorPaisAsync(int idScript, int idPais, string defaultDbAlias, string requestId, int? usuarioId = null);
        Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerMunicipiosPorDepartamentoAsync(int idScript, int idDepartamento, string defaultDbAlias, string requestId, int? usuarioId = null);
    }

    public sealed class TercerosPlantillaUbicacionService : ITercerosPlantillaUbicacionService
    {
        private const string CanonicoPais = "pais";
        private const string CanonicoDepartamento = "departamento";
        private const string CanonicoMunicipio = "municipio";
        private readonly ITercerosPlantillaUbicacionRepository _repository;
        private readonly ILogger<TercerosPlantillaUbicacionService> _logger;

        public TercerosPlantillaUbicacionService(ITercerosPlantillaUbicacionRepository repository, ILogger<TercerosPlantillaUbicacionService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<TerceroUbicacionMetadataDto>> ObtenerMetadataFormularioAsync(int idScript, IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata, IDictionary<string, object?> valores, string defaultDbAlias, string requestId, int? usuarioId = null)
        {
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);
            var validation = ValidateBase<TerceroUbicacionMetadataDto>(idScript, defaultDbAlias, effectiveRequestId);
            if (validation != null)
            {
                return validation;
            }

            var enabled = await ObtenerEstadoHabilitadoAsync(idScript, defaultDbAlias.Trim(), effectiveRequestId);
            if (!enabled.success)
            {
                return Error<TerceroUbicacionMetadataDto>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, "ubicacion", enabled.message);
            }

            if (!enabled.data)
            {
                return Success(new TerceroUbicacionMetadataDto { Habilitada = false }, effectiveRequestId);
            }

            var campos = ResolverCamposUbicacion(metadata);
            if (campos.Count == 0)
            {
                return Error<TerceroUbicacionMetadataDto>(TercerosPlantillaValidacionErrorCatalog.UbicacionCampoNoConfigurado, effectiveRequestId, "ubicacion", "Habilita_Ubicacion activo sin campos Pais/Departamento/Municipio configurados.");
            }

            var paisesResult = await _repository.ObtenerPaisesAsync(defaultDbAlias.Trim());
            if (!paisesResult.Success)
            {
                return Error<TerceroUbicacionMetadataDto>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, "pais", paisesResult.ErrorMessage ?? paisesResult.Message);
            }

            var paisField = campos.FirstOrDefault(x => x.Canonico == CanonicoPais);
            var departamentoField = campos.FirstOrDefault(x => x.Canonico == CanonicoDepartamento);
            var paisSeleccionado = ResolverIdSeleccionado(paisField?.Campo.Nombre_Campo, valores, paisesResult.Data ?? new List<TerceroCampoOpcionDto>());
            var departamentos = new List<TerceroCampoOpcionDto>();
            int? departamentoSeleccionado = null;

            if (paisSeleccionado.HasValue)
            {
                var departamentosResult = await _repository.ObtenerDepartamentosPorPaisAsync(paisSeleccionado.Value, defaultDbAlias.Trim());
                if (!departamentosResult.Success)
                {
                    return Error<TerceroUbicacionMetadataDto>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, "departamento", departamentosResult.ErrorMessage ?? departamentosResult.Message);
                }

                departamentos = departamentosResult.Data ?? new List<TerceroCampoOpcionDto>();
                departamentoSeleccionado = ResolverIdSeleccionado(departamentoField?.Campo.Nombre_Campo, valores, departamentos);
            }

            var municipios = new List<TerceroCampoOpcionDto>();
            if (departamentoSeleccionado.HasValue)
            {
                var municipiosResult = await _repository.ObtenerMunicipiosPorDepartamentoAsync(departamentoSeleccionado.Value, defaultDbAlias.Trim());
                if (!municipiosResult.Success)
                {
                    return Error<TerceroUbicacionMetadataDto>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, "municipio", municipiosResult.ErrorMessage ?? municipiosResult.Message);
                }

                municipios = municipiosResult.Data ?? new List<TerceroCampoOpcionDto>();
            }

            var response = new TerceroUbicacionMetadataDto
            {
                Habilitada = true,
                CamposRequeridos = campos.Where(x => x.Campo.Visible_Campo == 1 && x.Campo.Obligatorio_Campo == 1).Select(x => x.Campo.Nombre_Campo.Trim()).ToList(),
                Campos = campos.Select(x => CrearCampoSeleccion(x, valores, x.Canonico == CanonicoPais ? paisesResult.Data ?? new List<TerceroCampoOpcionDto>() : x.Canonico == CanonicoDepartamento ? departamentos : municipios)).ToList()
            };

            _logger.LogInformation("terceros_ubicacion_metadata_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} campos={Campos}", effectiveRequestId, usuarioId, idScript, response.Campos.Count);
            return Success(response, effectiveRequestId);
        }

        public Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerPaisesAsync(int idScript, string defaultDbAlias, string requestId, int? usuarioId = null)
        {
            return ObtenerOpcionesConGateAsync(idScript, defaultDbAlias, requestId, () => _repository.ObtenerPaisesAsync(defaultDbAlias.Trim()), "pais", usuarioId);
        }

        public Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerDepartamentosPorPaisAsync(int idScript, int idPais, string defaultDbAlias, string requestId, int? usuarioId = null)
        {
            if (idPais <= 0)
            {
                return Task.FromResult(Error<List<TerceroCampoOpcionDto>>(TercerosPlantillaValidacionErrorCatalog.UbicacionValidation, requestId, "idPais", "IdPais debe ser mayor que cero."));
            }

            return ObtenerOpcionesConGateAsync(idScript, defaultDbAlias, requestId, () => _repository.ObtenerDepartamentosPorPaisAsync(idPais, defaultDbAlias.Trim()), "departamento", usuarioId);
        }

        public Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerMunicipiosPorDepartamentoAsync(int idScript, int idDepartamento, string defaultDbAlias, string requestId, int? usuarioId = null)
        {
            if (idDepartamento <= 0)
            {
                return Task.FromResult(Error<List<TerceroCampoOpcionDto>>(TercerosPlantillaValidacionErrorCatalog.UbicacionValidation, requestId, "idDepartamento", "IdDepartamento debe ser mayor que cero."));
            }

            return ObtenerOpcionesConGateAsync(idScript, defaultDbAlias, requestId, () => _repository.ObtenerMunicipiosPorDepartamentoAsync(idDepartamento, defaultDbAlias.Trim()), "municipio", usuarioId);
        }

        private async Task<AppResponses<List<TerceroCampoOpcionDto>>> ObtenerOpcionesConGateAsync(int idScript, string defaultDbAlias, string requestId, Func<Task<MiApp.Repository.ErrorController.AppResponse<List<TerceroCampoOpcionDto>>>> resolver, string field, int? usuarioId)
        {
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);
            var validation = ValidateBase<List<TerceroCampoOpcionDto>>(idScript, defaultDbAlias, effectiveRequestId);
            if (validation != null)
            {
                return validation;
            }

            var enabled = await ObtenerEstadoHabilitadoAsync(idScript, defaultDbAlias.Trim(), effectiveRequestId);
            if (!enabled.success)
            {
                return Error<List<TerceroCampoOpcionDto>>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, field, enabled.message);
            }

            if (!enabled.data)
            {
                return Error<List<TerceroCampoOpcionDto>>(TercerosPlantillaValidacionErrorCatalog.UbicacionDisabled, effectiveRequestId, field, "La ubicacion no esta habilitada para el script.");
            }

            var result = await resolver();
            if (!result.Success)
            {
                return Error<List<TerceroCampoOpcionDto>>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, field, result.ErrorMessage ?? result.Message);
            }

            _logger.LogInformation("terceros_ubicacion_opciones_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} campo={Campo} resultados={Resultados}", effectiveRequestId, usuarioId, idScript, field, result.Data?.Count ?? 0);
            return Success(result.Data ?? new List<TerceroCampoOpcionDto>(), effectiveRequestId);
        }

        private async Task<AppResponses<bool>> ObtenerEstadoHabilitadoAsync(int idScript, string alias, string requestId)
        {
            var result = await _repository.ObtenerEstadoUbicacionAsync(idScript, alias);
            if (!result.Success)
            {
                return Error<bool>(TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, requestId, "idScript", result.ErrorMessage ?? result.Message);
            }

            return Success(result.Data, requestId);
        }

        private static List<UbicacionCampoConfigurado> ResolverCamposUbicacion(IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata)
        {
            return metadata
                .Select(x => new { Campo = x, Canonico = ResolverCanonico(x.Nombre_Campo) })
                .Where(x => x.Canonico != null && x.Campo.Visible_Campo == 1)
                .OrderBy(x => OrdenCanonico(x.Canonico!))
                .ThenBy(x => x.Campo.Orden_Campos)
                .Select(x => new UbicacionCampoConfigurado(x.Campo, x.Canonico!))
                .ToList();
        }

        private static string? ResolverCanonico(string? nombreCampo)
        {
            var normalized = Normalizar(nombreCampo);
            if (normalized == CanonicoPais || normalized.Contains("pais"))
            {
                return CanonicoPais;
            }

            if (normalized.Contains("departamento") || normalized.Contains("departemento") || normalized.Contains("depto"))
            {
                return CanonicoDepartamento;
            }

            if (normalized.Contains("municipio") || normalized.Contains("ciudad"))
            {
                return CanonicoMunicipio;
            }

            return null;
        }

        private static int OrdenCanonico(string canonico)
        {
            return canonico switch
            {
                CanonicoPais => 0,
                CanonicoDepartamento => 1,
                CanonicoMunicipio => 2,
                _ => 99
            };
        }

        private static TerceroCampoSeleccionDto CrearCampoSeleccion(UbicacionCampoConfigurado configurado, IDictionary<string, object?> valores, List<TerceroCampoOpcionDto> opciones)
        {
            var nombreCampo = configurado.Campo.Nombre_Campo.Trim();
            valores.TryGetValue(nombreCampo, out var valorActual);
            var idActual = ResolverIdSeleccionado(nombreCampo, valores, opciones);

            return new TerceroCampoSeleccionDto
            {
                NombreCampoLegacy = nombreCampo,
                NombreCanonico = configurado.Canonico,
                Etiqueta = ResolverEtiqueta(configurado.Canonico, configurado.Campo),
                Control = "select",
                ValorActual = valorActual?.ToString(),
                IdValorActual = idActual,
                Opciones = opciones.Select(x => new TerceroCampoOpcionDto { Id = x.Id, Valor = x.Valor, Seleccionado = idActual.HasValue && x.Id == idActual.Value }).ToList(),
                Dependencia = ResolverDependencia(configurado.Canonico)
            };
        }

        private static string ResolverEtiqueta(string canonico, CAMPOS_PLANTILLA_VALIDACION_PQR campo)
        {
            if (!string.IsNullOrWhiteSpace(campo.Aleas_Campo_pqr))
            {
                return campo.Aleas_Campo_pqr.Trim();
            }

            return canonico switch
            {
                CanonicoPais => "Pais",
                CanonicoDepartamento => "Departamento",
                CanonicoMunicipio => "Municipio",
                _ => campo.Nombre_Campo.Trim()
            };
        }

        private static TerceroCampoDependenciaDto? ResolverDependencia(string canonico)
        {
            return canonico switch
            {
                CanonicoDepartamento => new TerceroCampoDependenciaDto { CampoPadreCanonico = CanonicoPais, EndpointOpciones = "/api/PlantillaRadicado/terceros/ubicacion/departamentos", ParametroPadre = "idPais" },
                CanonicoMunicipio => new TerceroCampoDependenciaDto { CampoPadreCanonico = CanonicoDepartamento, EndpointOpciones = "/api/PlantillaRadicado/terceros/ubicacion/municipios", ParametroPadre = "idDepartamento" },
                _ => null
            };
        }

        private static int? ResolverIdSeleccionado(string? nombreCampo, IDictionary<string, object?> valores, List<TerceroCampoOpcionDto> opciones)
        {
            if (string.IsNullOrWhiteSpace(nombreCampo) || !valores.TryGetValue(nombreCampo.Trim(), out var valor) || valor == null)
            {
                return null;
            }

            if (int.TryParse(valor.ToString(), out var id) && opciones.Any(x => x.Id == id))
            {
                return id;
            }

            var texto = valor.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }

            return opciones.FirstOrDefault(x => string.Equals(x.Valor?.Trim(), texto, StringComparison.OrdinalIgnoreCase))?.Id;
        }

        private static string Normalizar(string? value)
        {
            return (value ?? string.Empty).Trim().ToLowerInvariant().Replace("_", string.Empty).Replace(" ", string.Empty);
        }

        private static AppResponses<T>? ValidateBase<T>(int idScript, string defaultDbAlias, string requestId)
        {
            if (idScript <= 0)
            {
                return Error<T>(TercerosPlantillaValidacionErrorCatalog.UbicacionValidation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Error<T>(TercerosPlantillaValidacionErrorCatalog.UbicacionClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            return null;
        }

        private static AppResponses<T> Success<T>(T data, string requestId)
        {
            return new AppResponses<T> { success = true, message = "OK", data = data, meta = new AppMeta { Status = "OK", RequestId = requestId }, errors = Array.Empty<object>() };
        }

        private static AppResponses<T> Error<T>(string code, string requestId, string? field = null, string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<T>(code, requestId, field, technicalDetail);
        }

        private sealed record UbicacionCampoConfigurado(CAMPOS_PLANTILLA_VALIDACION_PQR Campo, string Canonico);
    }
}




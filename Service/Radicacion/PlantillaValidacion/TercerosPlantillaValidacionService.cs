using System.Collections;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
using MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
    public interface ITercerosPlantillaValidacionService
    {
        Task<AppResponses<TerceroFormularioResponseDto>> ObtenerFormularioAsync(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);

        Task<AppResponses<TerceroFormularioResponseDto>> ObtenerFormularioAsync(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId,
            TerceroPermisosDto? permisos);

        Task<AppResponses<List<TerceroCampoAutocompleteOptionDto>>> AutocompleteCampoAsync(
            TerceroCampoAutocompleteRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);

        Task<AppResponses<TerceroOperacionResponseDto>> CrearAsync(
            TerceroGuardarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);

        Task<AppResponses<TerceroOperacionResponseDto>> ActualizarAsync(
            int idRegistro,
            TerceroActualizarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);

        Task<AppResponses<TerceroOperacionResponseDto>> EliminarAsync(
            int idRegistro,
            TerceroEliminarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);
    }

    public sealed class TercerosPlantillaValidacionService : ITercerosPlantillaValidacionService
    {
        private const string ModoCrear = "crear";
        private const string ModoEditar = "editar";
        private readonly ITercerosPlantillaValidacionRepository _repository;
        private readonly ICamposPlantillaValidacionR _camposPlantillaValidacionR;
        private readonly ITercerosPlantillaUbicacionService? _ubicacionService;
        private readonly ITercerosDuplicidadValidacionService? _duplicidadValidacionService;
        private readonly ILogger<TercerosPlantillaValidacionService> _logger;

        public TercerosPlantillaValidacionService(
            ITercerosPlantillaValidacionRepository repository,
            ICamposPlantillaValidacionR camposPlantillaValidacionR,
            ILogger<TercerosPlantillaValidacionService> logger,
            ITercerosPlantillaUbicacionService? ubicacionService = null,
            ITercerosDuplicidadValidacionService? duplicidadValidacionService = null)
        {
            _repository = repository;
            _camposPlantillaValidacionR = camposPlantillaValidacionR;
            _logger = logger;
            _ubicacionService = ubicacionService;
            _duplicidadValidacionService = duplicidadValidacionService;
        }

        public Task<AppResponses<TerceroFormularioResponseDto>> ObtenerFormularioAsync(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            return ObtenerFormularioAsync(request, defaultDbAlias, requestId, usuarioId, null);
        }

        public async Task<AppResponses<TerceroFormularioResponseDto>> ObtenerFormularioAsync(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId,
            TerceroPermisosDto? permisos)
        {
            var timer = Stopwatch.StartNew();
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                var validation = Validate(request, defaultDbAlias, effectiveRequestId);
                if (validation != null)
                {
                    return validation;
                }

                var modo = request.Modo.Trim().ToLowerInvariant();
                var scriptResult = await _repository.SolicitaScriptFormularioAsync(request.IdScript, defaultDbAlias.Trim());
                if (!scriptResult.Success)
                {
                    return Error(TercerosPlantillaValidacionErrorCatalog.RepositoryError, effectiveRequestId, "idScript", scriptResult.ErrorMessage);
                }

                if (scriptResult.Data == null)
                {
                    return Error(TercerosPlantillaValidacionErrorCatalog.NotFound, effectiveRequestId, "idScript", "Script activo o plantilla de validacion no encontrados.");
                }

                var camposResult = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(request.IdScript, defaultDbAlias.Trim());
                if (!camposResult.Success)
                {
                    return Error(TercerosPlantillaValidacionErrorCatalog.RepositoryError, effectiveRequestId, "campos", camposResult.ErrorMessage ?? camposResult.Message);
                }

                var camposMetadata = camposResult.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                if (camposMetadata.Count == 0)
                {
                    return Error(TercerosPlantillaValidacionErrorCatalog.NotFound, effectiveRequestId, "campos", "La plantilla de validacion no tiene campos configurados.");
                }

                var campoPrimaryKey = await ResolvePrimaryKeyAsync(
                    scriptResult.Data.IdPlantillaValidacion,
                    defaultDbAlias.Trim(),
                    camposMetadata);
                if (string.IsNullOrWhiteSpace(campoPrimaryKey))
                {
                    return Error(TercerosPlantillaValidacionErrorCatalog.NotFound, effectiveRequestId, "campoPrimaryKey", "No existe campo primary key configurado.");
                }

                IDictionary<string, object?> valores = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                if (modo == ModoEditar)
                {
                    var valoresResult = await _repository.SolicitaValoresRegistroAsync(
                        scriptResult.Data.NombrePlantillaValidacion,
                        campoPrimaryKey,
                        request.IdRegistro!.Value,
                        camposMetadata.Select(x => x.Nombre_Campo).ToList(),
                        defaultDbAlias.Trim());

                    if (!valoresResult.Success)
                    {
                        return Error(TercerosPlantillaValidacionErrorCatalog.RepositoryError, effectiveRequestId, "idRegistro", valoresResult.ErrorMessage ?? valoresResult.Message);
                    }

                    var rows = valoresResult.Data ?? new List<object>();
                    if (rows.Count == 0)
                    {
                        return Error(TercerosPlantillaValidacionErrorCatalog.NotFound, effectiveRequestId, "idRegistro", "No se encontro registro de tercero para editar.");
                    }

                    if (rows.Count > 1)
                    {
                        return Error(TercerosPlantillaValidacionErrorCatalog.DuplicatedPk, effectiveRequestId, "idRegistro", "La primary key retorno mas de una fila.");
                    }

                    valores = ToDictionary(rows[0]);
                }

                var response = new TerceroFormularioResponseDto
                {
                    IdScript = request.IdScript,
                    IdRegistro = modo == ModoEditar ? request.IdRegistro : null,
                    NombrePlantillaValidacion = scriptResult.Data.NombrePlantillaValidacion,
                    CampoPrimaryKey = campoPrimaryKey,
                    Campos = camposMetadata
                        .Where(x => x.Visible_Campo == 1)
                        .OrderBy(x => x.Orden_Campos)
                        .Select(x => MapCampo(x, campoPrimaryKey, valores))
                        .ToList(),
                    Permisos = permisos ?? new TerceroPermisosDto()
                };

                if (_ubicacionService != null)
                {
                    var ubicacionResult = await _ubicacionService.ObtenerMetadataFormularioAsync(
                        request.IdScript,
                        camposMetadata,
                        valores,
                        defaultDbAlias.Trim(),
                        effectiveRequestId,
                        usuarioId);

                    if (!ubicacionResult.success)
                    {
                        return Error(ubicacionResult.meta?.Status ?? TercerosPlantillaValidacionErrorCatalog.UbicacionRepositoryError, effectiveRequestId, "ubicacion", ubicacionResult.message);
                    }

                    response.Ubicacion = ubicacionResult.data;
                }

                _logger.LogInformation(
                    "terceros_formulario_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} modo={Modo} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request.IdScript,
                    modo,
                    timer.ElapsedMilliseconds);

                return new AppResponses<TerceroFormularioResponseDto>
                {
                    success = true,
                    message = "YES",
                    data = response,
                    meta = new AppMeta
                    {
                        Status = "OK",
                        RequestId = effectiveRequestId
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "terceros_formulario_unexpected requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request?.IdScript,
                    timer.ElapsedMilliseconds);

                return Error(TercerosPlantillaValidacionErrorCatalog.Unexpected, effectiveRequestId, "formulario", ex.Message);
            }
        }

        public async Task<AppResponses<List<TerceroCampoAutocompleteOptionDto>>> AutocompleteCampoAsync(
            TerceroCampoAutocompleteRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var timer = Stopwatch.StartNew();
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                var validation = ValidateAutocomplete(request, defaultDbAlias, effectiveRequestId);
                if (validation != null)
                {
                    return validation;
                }

                var alias = defaultDbAlias.Trim();
                var scriptResult = await _repository.SolicitaScriptFormularioAsync(request.IdScript, alias);
                if (!scriptResult.Success)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteRepositoryError, effectiveRequestId, "idScript", scriptResult.ErrorMessage ?? scriptResult.Message);
                }

                if (scriptResult.Data == null)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteValidation, effectiveRequestId, "idScript", "Script activo o plantilla de validacion no encontrados.");
                }

                var camposResult = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(request.IdScript, alias);
                if (!camposResult.Success)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteRepositoryError, effectiveRequestId, "campos", camposResult.ErrorMessage ?? camposResult.Message);
                }

                var metadata = camposResult.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                var nombreCampo = request.NombreCampo.Trim();
                var campo = metadata.FirstOrDefault(x =>
                    string.Equals(x.Nombre_Campo?.Trim(), nombreCampo, StringComparison.OrdinalIgnoreCase));

                if (campo == null)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteFieldNotAllowed, effectiveRequestId, "nombreCampo", "Campo no pertenece a la plantilla.");
                }

                if (campo.tipo_iteractua_campo <= 0)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteNotApplicable, effectiveRequestId, "nombreCampo", "Campo sin fuente autocomplete configurada.");
                }

                var repositoryResult = await _repository.SolicitaOpcionesAutocompleteCampoAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campo.Nombre_Campo.Trim(),
                    request.TextoBuscado,
                    10,
                    alias);

                if (!repositoryResult.Success)
                {
                    return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteRepositoryError, effectiveRequestId, "repository", repositoryResult.ErrorMessage ?? repositoryResult.Message);
                }

                var data = repositoryResult.Data ?? new List<TerceroCampoAutocompleteOptionDto>();

                _logger.LogInformation(
                    "terceros_autocomplete_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} nombreCampo={NombreCampo} resultados={Resultados} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request.IdScript,
                    campo.Nombre_Campo,
                    data.Count,
                    timer.ElapsedMilliseconds);

                return new AppResponses<List<TerceroCampoAutocompleteOptionDto>>
                {
                    success = true,
                    message = "OK",
                    data = data,
                    meta = new AppMeta
                    {
                        Status = "OK",
                        RequestId = effectiveRequestId
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "terceros_autocomplete_unexpected requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request?.IdScript,
                    timer.ElapsedMilliseconds);

                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteUnexpected, effectiveRequestId, "autocomplete", ex.Message);
            }
        }

        private static AppResponses<TerceroFormularioResponseDto>? Validate(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (request == null)
            {
                return Error(TercerosPlantillaValidacionErrorCatalog.Validation, requestId, "request", "Request requerido.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Error(TercerosPlantillaValidacionErrorCatalog.ClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            if (request.IdScript <= 0)
            {
                return Error(TercerosPlantillaValidacionErrorCatalog.Validation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            var modo = request.Modo?.Trim().ToLowerInvariant();
            if (modo != ModoCrear && modo != ModoEditar)
            {
                return Error(TercerosPlantillaValidacionErrorCatalog.Validation, requestId, "modo", "Modo debe ser crear o editar.");
            }

            if (modo == ModoEditar && (!request.IdRegistro.HasValue || request.IdRegistro.Value <= 0))
            {
                return Error(TercerosPlantillaValidacionErrorCatalog.Validation, requestId, "idRegistro", "IdRegistro requerido para modo editar.");
            }

            return null;
        }

        private static AppResponses<List<TerceroCampoAutocompleteOptionDto>>? ValidateAutocomplete(
            TerceroCampoAutocompleteRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (request == null)
            {
                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteValidation, requestId, "request", "Request requerido.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            if (request.IdScript <= 0)
            {
                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteValidation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            if (string.IsNullOrWhiteSpace(request.NombreCampo))
            {
                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteValidation, requestId, "nombreCampo", "NombreCampo requerido.");
            }

            if (!string.IsNullOrWhiteSpace(request.TextoBuscado) &&
                request.TextoBuscado.Trim().Length > 100)
            {
                return ErrorAutocomplete(TercerosPlantillaValidacionErrorCatalog.AutocompleteValidation, requestId, "textoBuscado", "TextoBuscado supera la longitud maxima.");
            }

            return null;
        }

        private static string ResolvePrimaryKey(IEnumerable<CAMPOS_PLANTILLA_VALIDACION_PQR> campos)
        {
            return campos.FirstOrDefault(x => x.IDENTI_CAMPO == 1)?.Nombre_Campo?.Trim() ?? string.Empty;
        }

        private async Task<string> ResolvePrimaryKeyAsync(
            int idPlantillaValidacion,
            string defaultDbAlias,
            IEnumerable<CAMPOS_PLANTILLA_VALIDACION_PQR> campos)
        {
            var campoDesdeMetadata = ResolvePrimaryKey(campos);
            if (!string.IsNullOrWhiteSpace(campoDesdeMetadata))
            {
                return campoDesdeMetadata;
            }

            var primaryKeyResult = await _camposPlantillaValidacionR
                .RetornaCampoPrimarykeyPlantillaValidacion(idPlantillaValidacion, defaultDbAlias);

            if (!primaryKeyResult.Success || string.IsNullOrWhiteSpace(primaryKeyResult.Data))
            {
                return string.Empty;
            }

            return primaryKeyResult.Data.Trim();
        }

        private static TerceroCampoFormularioDto MapCampo(
            CAMPOS_PLANTILLA_VALIDACION_PQR campo,
            string campoPrimaryKey,
            IDictionary<string, object?> valores)
        {
            var nombreCampo = campo.Nombre_Campo?.Trim() ?? string.Empty;
            valores.TryGetValue(nombreCampo, out var valor);

            return new TerceroCampoFormularioDto
            {
                NombreCampo = nombreCampo,
                AliasCampo = string.IsNullOrWhiteSpace(campo.Aleas_Campo_pqr) ? nombreCampo : campo.Aleas_Campo_pqr.Trim(),
                TipoCampo = campo.Tipo_Campo ?? string.Empty,
                MaxLength = ResolveMaxLength(campo.Tipo_Campo),
                Orden = campo.Orden_Campos,
                Visible = campo.Visible_Campo == 1,
                Obligatorio = campo.Obligatorio_Campo == 1,
                ValidaCapitalText = campo.valida_capital_text == 1,
                EsPrimaryKey = string.Equals(nombreCampo, campoPrimaryKey, StringComparison.OrdinalIgnoreCase),
                EsCampoNombre = campo.Campo_nombre_pqr == 1,
                EsCampoIdentificacion = campo.Campo_Iidenti_pqr == 1,
                Control = ResolveControl(campo),
                Autocomplete = campo.tipo_iteractua_campo > 0 ? true : null,
                Valor = valor
            };
        }

        private static string ResolveControl(CAMPOS_PLANTILLA_VALIDACION_PQR campo)
        {
            var tipo = campo.Tipo_Campo?.Trim().ToLowerInvariant() ?? string.Empty;
            var nombre = campo.Nombre_Campo?.Trim().ToLowerInvariant() ?? string.Empty;

            if (campo.tipo_iteractua_campo > 0)
            {
                return "autocomplete";
            }

            if (campo.tipo_agrupacion_campo > 0)
            {
                return "select";
            }

            if (tipo.Contains("date") || tipo.Contains("fecha") || nombre.Contains("fecha"))
            {
                return "date";
            }

            if (tipo.Contains("int") || tipo.Contains("decimal") || tipo.Contains("number") || tipo.Contains("numeric"))
            {
                return "number";
            }

            return "input";
        }

        private static IDictionary<string, object?> ToDictionary(object row)
        {
            if (row is IDictionary<string, object?> nullableDictionary)
            {
                return new Dictionary<string, object?>(nullableDictionary, StringComparer.OrdinalIgnoreCase);
            }

            if (row is IDictionary<string, object> dictionary)
            {
                return dictionary.ToDictionary(x => x.Key, x => (object?)x.Value, StringComparer.OrdinalIgnoreCase);
            }

            if (row is IDictionary nonGenericDictionary)
            {
                var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (DictionaryEntry entry in nonGenericDictionary)
                {
                    if (entry.Key != null)
                    {
                        result[entry.Key.ToString() ?? string.Empty] = entry.Value;
                    }
                }

                return result;
            }

            return row.GetType()
                .GetProperties()
                .ToDictionary(x => x.Name, x => x.GetValue(row), StringComparer.OrdinalIgnoreCase);
        }

        private static AppResponses<TerceroFormularioResponseDto> Error(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroFormularioResponseDto>(
                code,
                requestId,
                field,
                technicalDetail);
        }

        private static AppResponses<List<TerceroCampoAutocompleteOptionDto>> ErrorAutocomplete(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<List<TerceroCampoAutocompleteOptionDto>>(
                code,
                requestId,
                field,
                technicalDetail);
        }

        public async Task<AppResponses<TerceroOperacionResponseDto>> CrearAsync(
            TerceroGuardarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var timer = Stopwatch.StartNew();
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                var validation = ValidateCrear(request, defaultDbAlias, effectiveRequestId);
                if (validation != null)
                {
                    return validation;
                }

                var alias = defaultDbAlias.Trim();
                var scriptResult = await _repository.SolicitaScriptFormularioAsync(request.IdScript, alias);
                if (!scriptResult.Success)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearRepositoryError, effectiveRequestId, "idScript", scriptResult.ErrorMessage);
                }

                if (scriptResult.Data == null)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, effectiveRequestId, "idScript", "Script activo o plantilla de validacion no encontrados.");
                }

                var camposResult = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(request.IdScript, alias);
                if (!camposResult.Success)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearRepositoryError, effectiveRequestId, "campos", camposResult.ErrorMessage ?? camposResult.Message);
                }

                var metadata = camposResult.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                if (metadata.Count == 0)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, effectiveRequestId, "campos", "La plantilla de validacion no tiene campos configurados.");
                }

                var campoPrimaryKey = await ResolvePrimaryKeyAsync(
                    scriptResult.Data.IdPlantillaValidacion,
                    alias,
                    metadata);
                if (string.IsNullOrWhiteSpace(campoPrimaryKey))
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, effectiveRequestId, "campoPrimaryKey", "No existe campo primary key configurado.");
                }

                var fieldValidation = ValidateCamposGuardar(
                    request.Campos,
                    metadata,
                    campoPrimaryKey,
                    primaryKeyErrorKind: FieldValidationErrorKind.FieldNotAllowed);
                if (fieldValidation.Error != null)
                {
                    return ErrorCrear(
                        MapCrearFieldValidationCode(fieldValidation.Error.Kind),
                        effectiveRequestId,
                        fieldValidation.Error.Field,
                        fieldValidation.Error.Message);
                }

                var camposNormalizados = fieldValidation.NormalizedFields;
                var duplicidad = await EvaluarDuplicidadAsync(
                    request.IdScript,
                    scriptResult.Data.IdPlantillaValidacion,
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    camposNormalizados,
                    metadata,
                    alias,
                    excluirIdRegistro: null,
                    camposModificados: null,
                    effectiveRequestId,
                    request.ConfirmarHomonimia,
                    request.CodigoConfirmacionHomonimia,
                    request.Homonimia,
                    usuarioId,
                    timer);
                if (duplicidad.Response != null)
                {
                    return duplicidad.Response;
                }

                var createResult = await _repository.CrearRegistroAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    camposNormalizados,
                    metadata,
                    alias,
                    usuarioId?.ToString() ?? string.Empty);

                if (!createResult.Success)
                {
                    var validationType = createResult.Meta?.ValidationErrors?.FirstOrDefault()?.Type;
                    var code = string.Equals(validationType, "Unique", StringComparison.OrdinalIgnoreCase)
                        ? TercerosPlantillaValidacionErrorCatalog.CrearDuplicatedField
                        : TercerosPlantillaValidacionErrorCatalog.CrearRepositoryError;

                    return ErrorCrear(code, effectiveRequestId, createResult.Meta?.ValidationErrors?.FirstOrDefault()?.Field ?? "repository", createResult.ErrorMessage ?? createResult.Message);
                }

                var idRegistro = createResult.Data;
                if (idRegistro <= 0)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearRepositoryError, effectiveRequestId, campoPrimaryKey, "El repositorio no retorno primary key generada.");
                }

                var valoresResult = await _repository.SolicitaValoresRegistroAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    idRegistro,
                    metadata.Select(x => x.Nombre_Campo).ToList(),
                    alias);

                if (!valoresResult.Success)
                {
                    return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearRepositoryError, effectiveRequestId, campoPrimaryKey, valoresResult.ErrorMessage ?? valoresResult.Message);
                }

                var row = valoresResult.Data?.Count == 1
                    ? ToDictionary(valoresResult.Data[0])
                    : new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

                var response = new TerceroOperacionResponseDto
                {
                    IdScript = request.IdScript,
                    IdRegistro = idRegistro,
                    RowTom = new TerceroRowTomDto
                    {
                        IdValue = row.TryGetValue(campoPrimaryKey, out var pkValue) && pkValue != null ? pkValue : idRegistro,
                        TexValue = BuildRowTomText(metadata, row)
                    }
                };

                _logger.LogInformation(
                    "terceros_crear_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idRegistro={IdRegistro} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request.IdScript,
                    idRegistro,
                    timer.ElapsedMilliseconds);

                return new AppResponses<TerceroOperacionResponseDto>
                {
                    success = true,
                    message = "OK",
                    data = response,
                    meta = new AppMeta
                    {
                        Status = duplicidad.HomonimiaConfirmada
                            ? TercerosPlantillaValidacionErrorCatalog.HomonimiaConfirmada
                            : "OK",
                        RequestId = effectiveRequestId
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "terceros_crear_unexpected requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request?.IdScript,
                    timer.ElapsedMilliseconds);

                return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearUnexpected, effectiveRequestId, "crear", ex.Message);
            }
        }

        public async Task<AppResponses<TerceroOperacionResponseDto>> ActualizarAsync(
            int idRegistro,
            TerceroActualizarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var timer = Stopwatch.StartNew();
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                var validation = ValidateActualizar(idRegistro, request, defaultDbAlias, effectiveRequestId);
                if (validation != null)
                {
                    return validation;
                }

                var alias = defaultDbAlias.Trim();
                var scriptResult = await _repository.SolicitaScriptFormularioAsync(request.IdScript, alias);
                if (!scriptResult.Success)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarRepositoryError, effectiveRequestId, "idScript", scriptResult.ErrorMessage);
                }

                if (scriptResult.Data == null)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, effectiveRequestId, "idScript", "Script activo o plantilla de validacion no encontrados.");
                }

                var camposResult = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(request.IdScript, alias);
                if (!camposResult.Success)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarRepositoryError, effectiveRequestId, "campos", camposResult.ErrorMessage ?? camposResult.Message);
                }

                var metadata = camposResult.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                if (metadata.Count == 0)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, effectiveRequestId, "campos", "La plantilla de validacion no tiene campos configurados.");
                }

                var campoPrimaryKey = await ResolvePrimaryKeyAsync(
                    scriptResult.Data.IdPlantillaValidacion,
                    alias,
                    metadata);
                if (string.IsNullOrWhiteSpace(campoPrimaryKey))
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, effectiveRequestId, "campoPrimaryKey", "No existe campo primary key configurado.");
                }

                var valoresActuales = await _repository.SolicitaValoresRegistroAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    idRegistro,
                    metadata.Select(x => x.Nombre_Campo).ToList(),
                    alias);

                if (!valoresActuales.Success)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarRepositoryError, effectiveRequestId, "idRegistro", valoresActuales.ErrorMessage ?? valoresActuales.Message);
                }

                var currentRows = valoresActuales.Data ?? new List<object>();
                if (currentRows.Count == 0)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarNotFound, effectiveRequestId, "idRegistro", "No se encontro registro de tercero para editar.");
                }

                if (currentRows.Count > 1)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarDuplicatedPk, effectiveRequestId, "idRegistro", "La primary key retorno mas de una fila.");
                }

                var fieldValidation = ValidateCamposGuardar(
                    request.Campos,
                    metadata,
                    campoPrimaryKey,
                    primaryKeyErrorKind: FieldValidationErrorKind.PrimaryKeyChangeForbidden,
                    validateRequiredFields: false);
                if (fieldValidation.Error != null)
                {
                    return ErrorEditar(
                        MapEditarFieldValidationCode(fieldValidation.Error.Kind),
                        effectiveRequestId,
                        fieldValidation.Error.Field,
                        fieldValidation.Error.Message);
                }

                var valoresActualesDictionary = ToDictionary(currentRows[0]);
                var camposParaDuplicidad = MergeCamposParaDuplicidad(
                    valoresActualesDictionary,
                    fieldValidation.NormalizedFields,
                    metadata,
                    campoPrimaryKey);
                var requiredValidation = ValidateRequiredFields(
                    camposParaDuplicidad,
                    metadata,
                    campoPrimaryKey);
                if (requiredValidation != null)
                {
                    return ErrorEditar(
                        MapEditarFieldValidationCode(requiredValidation.Kind),
                        effectiveRequestId,
                        requiredValidation.Field,
                        requiredValidation.Message);
                }

                var camposModificados = DetectarCamposModificados(
                    valoresActualesDictionary,
                    fieldValidation.NormalizedFields,
                    metadata,
                    campoPrimaryKey);

                var duplicidad = await EvaluarDuplicidadAsync(
                    request.IdScript,
                    scriptResult.Data.IdPlantillaValidacion,
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    camposParaDuplicidad,
                    metadata,
                    alias,
                    idRegistro,
                    camposModificados,
                    effectiveRequestId,
                    request.ConfirmarHomonimia,
                    request.CodigoConfirmacionHomonimia,
                    request.Homonimia,
                    usuarioId,
                    timer);
                if (duplicidad.Response != null)
                {
                    return duplicidad.Response;
                }

                var camposModificadosSet = new HashSet<string>(camposModificados, StringComparer.OrdinalIgnoreCase);
                var camposParaPersistir = fieldValidation.NormalizedFields
                    .Where(x => camposModificadosSet.Contains(x.Key))
                    .ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);

                if (camposParaPersistir.Count > 0)
                {
                    var updateResult = await _repository.ActualizarRegistroAsync(
                        scriptResult.Data.NombrePlantillaValidacion,
                        campoPrimaryKey,
                        idRegistro,
                        camposParaPersistir,
                        metadata,
                        alias,
                        usuarioId?.ToString() ?? string.Empty);

                    if (!updateResult.Success)
                    {
                        var validationType = updateResult.Meta?.ValidationErrors?.FirstOrDefault()?.Type;
                        var code = string.Equals(validationType, "Unique", StringComparison.OrdinalIgnoreCase)
                            ? TercerosPlantillaValidacionErrorCatalog.EditarDuplicatedField
                            : TercerosPlantillaValidacionErrorCatalog.EditarRepositoryError;

                        return ErrorEditar(code, effectiveRequestId, updateResult.Meta?.ValidationErrors?.FirstOrDefault()?.Field ?? "repository", updateResult.ErrorMessage ?? updateResult.Message);
                    }

                    if (!updateResult.Data)
                    {
                        return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarNotFound, effectiveRequestId, "idRegistro", "El update no afecto registros.");
                    }
                }

                var valoresResult = camposParaPersistir.Count > 0
                    ? await _repository.SolicitaValoresRegistroAsync(
                        scriptResult.Data.NombrePlantillaValidacion,
                        campoPrimaryKey,
                        idRegistro,
                        metadata.Select(x => x.Nombre_Campo).ToList(),
                        alias)
                    : valoresActuales;

                if (!valoresResult.Success)
                {
                    return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarRepositoryError, effectiveRequestId, campoPrimaryKey, valoresResult.ErrorMessage ?? valoresResult.Message);
                }

                var row = valoresResult.Data?.Count == 1
                    ? ToDictionary(valoresResult.Data[0])
                    : new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

                var response = new TerceroOperacionResponseDto
                {
                    IdScript = request.IdScript,
                    IdRegistro = idRegistro,
                    RowTom = new TerceroRowTomDto
                    {
                        IdValue = row.TryGetValue(campoPrimaryKey, out var pkValue) && pkValue != null ? pkValue : idRegistro,
                        TexValue = BuildRowTomText(metadata, row)
                    }
                };

                _logger.LogInformation(
                    "terceros_editar_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idRegistro={IdRegistro} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request.IdScript,
                    idRegistro,
                    timer.ElapsedMilliseconds);

                return new AppResponses<TerceroOperacionResponseDto>
                {
                    success = true,
                    message = "OK",
                    data = response,
                    meta = new AppMeta
                    {
                        Status = duplicidad.HomonimiaConfirmada
                            ? TercerosPlantillaValidacionErrorCatalog.HomonimiaConfirmada
                            : "OK",
                        RequestId = effectiveRequestId
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "terceros_editar_unexpected requestId={RequestId} usuarioId={UsuarioId} idRegistro={IdRegistro} idScript={IdScript} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    idRegistro,
                    request?.IdScript,
                    timer.ElapsedMilliseconds);

                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarUnexpected, effectiveRequestId, "editar", ex.Message);
            }
        }

        public async Task<AppResponses<TerceroOperacionResponseDto>> EliminarAsync(
            int idRegistro,
            TerceroEliminarRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var timer = Stopwatch.StartNew();
            var effectiveRequestId = TercerosPlantillaValidacionErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                var validation = ValidateEliminar(idRegistro, request, defaultDbAlias, effectiveRequestId);
                if (validation != null)
                {
                    return validation;
                }

                var alias = defaultDbAlias.Trim();
                var scriptResult = await _repository.SolicitaScriptFormularioAsync(request.IdScript, alias);
                if (!scriptResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "idScript", scriptResult.ErrorMessage);
                }

                if (scriptResult.Data == null)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, effectiveRequestId, "idScript", "Script activo o plantilla de validacion no encontrados.");
                }

                var camposResult = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(request.IdScript, alias);
                if (!camposResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "campos", camposResult.ErrorMessage ?? camposResult.Message);
                }

                var metadata = camposResult.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                if (metadata.Count == 0)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, effectiveRequestId, "campos", "La plantilla de validacion no tiene campos configurados.");
                }

                var campoPrimaryKey = await ResolvePrimaryKeyAsync(
                    scriptResult.Data.IdPlantillaValidacion,
                    alias,
                    metadata);
                if (string.IsNullOrWhiteSpace(campoPrimaryKey))
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, effectiveRequestId, "campoPrimaryKey", "No existe campo primary key configurado.");
                }

                var valoresActuales = await _repository.SolicitaValoresRegistroAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    idRegistro,
                    metadata.Select(x => x.Nombre_Campo).ToList(),
                    alias);

                if (!valoresActuales.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "idRegistro", valoresActuales.ErrorMessage ?? valoresActuales.Message);
                }

                var currentRows = valoresActuales.Data ?? new List<object>();
                if (currentRows.Count == 0)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarNotFound, effectiveRequestId, "idRegistro", "No se encontro registro de tercero para eliminar.");
                }

                if (currentRows.Count > 1)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarDuplicatedPk, effectiveRequestId, "idRegistro", "La primary key retorno mas de una fila.");
                }

                var row = ToDictionary(currentRows[0]);
                var rowTom = new TerceroRowTomDto
                {
                    IdValue = row.TryGetValue(campoPrimaryKey, out var pkValue) && pkValue != null ? pkValue : idRegistro,
                    TexValue = BuildRowTomText(metadata, row)
                };

                var guiasResult = await _repository.TieneGuiasEnvioAsync(idRegistro, alias);
                if (!guiasResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "guiasEnvio", guiasResult.ErrorMessage ?? guiasResult.Message);
                }

                if (guiasResult.Data)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarHasGuiasEnvio, effectiveRequestId, "idRegistro", "El destinatario externo tiene guias de envio registradas.");
                }

                var plantillasRelacionadasResult = await _repository.SolicitaPlantillasRadicacionConReferenciaAsync(
                    request.IdScript,
                    idRegistro,
                    alias);

                if (!plantillasRelacionadasResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "plantillasRadicacion", plantillasRelacionadasResult.ErrorMessage ?? plantillasRelacionadasResult.Message);
                }

                var plantillasRelacionadas = plantillasRelacionadasResult.Data ?? new List<string>();
                if (plantillasRelacionadas.Count > 0)
                {
                    return ErrorEliminar(
                        TercerosPlantillaValidacionErrorCatalog.EliminarHasPlantillaReferences,
                        effectiveRequestId,
                        "idRegistro",
                        $"Plantillas relacionadas: {string.Join(",", plantillasRelacionadas)}",
                        new Dictionary<string, object?>
                        {
                            ["plantillasRelacionadas"] = plantillasRelacionadas
                        });
                }

                var relacionRadicacionResult = await _repository.ExisteRelacionValidacionRadicacionAsync(
                    scriptResult.Data.IdPlantillaValidacion,
                    idRegistro,
                    alias);

                if (!relacionRadicacionResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "relacionRadicacion", relacionRadicacionResult.ErrorMessage ?? relacionRadicacionResult.Message);
                }

                if (relacionRadicacionResult.Data)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarHasRadicacionRelation, effectiveRequestId, "idRegistro", "El registro esta relacionado con radicados.");
                }

                var deleteResult = await _repository.EliminarRegistroAsync(
                    scriptResult.Data.NombrePlantillaValidacion,
                    campoPrimaryKey,
                    idRegistro,
                    alias);

                if (!deleteResult.Success)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarRepositoryError, effectiveRequestId, "repository", deleteResult.ErrorMessage ?? deleteResult.Message);
                }

                if (!deleteResult.Data)
                {
                    return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarNotFound, effectiveRequestId, "idRegistro", "El delete no afecto registros.");
                }

                _logger.LogInformation(
                    "terceros_eliminar_success requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idRegistro={IdRegistro} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    request.IdScript,
                    idRegistro,
                    timer.ElapsedMilliseconds);

                return new AppResponses<TerceroOperacionResponseDto>
                {
                    success = true,
                    message = "OK",
                    data = new TerceroOperacionResponseDto
                    {
                        IdScript = request.IdScript,
                        IdRegistro = idRegistro,
                        RowTom = rowTom
                    },
                    meta = new AppMeta
                    {
                        Status = "OK",
                        RequestId = effectiveRequestId
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "terceros_eliminar_unexpected requestId={RequestId} usuarioId={UsuarioId} idRegistro={IdRegistro} idScript={IdScript} durationMs={DurationMs}",
                    effectiveRequestId,
                    usuarioId,
                    idRegistro,
                    request?.IdScript,
                    timer.ElapsedMilliseconds);

                return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarUnexpected, effectiveRequestId, "eliminar", ex.Message);
            }
        }

        private static AppResponses<TerceroOperacionResponseDto>? ValidateCrear(
            TerceroGuardarRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (request == null)
            {
                return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, requestId, "request", "Request requerido.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            if (request.IdScript <= 0)
            {
                return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            if (request.Campos == null || request.Campos.Count == 0)
            {
                return ErrorCrear(TercerosPlantillaValidacionErrorCatalog.CrearValidation, requestId, "campos", "Campos requeridos.");
            }

            return null;
        }

        private static AppResponses<TerceroOperacionResponseDto>? ValidateActualizar(
            int idRegistro,
            TerceroActualizarRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (request == null)
            {
                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, requestId, "request", "Request requerido.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            if (idRegistro <= 0)
            {
                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, requestId, "idRegistro", "IdRegistro debe ser mayor que cero.");
            }

            if (request.IdScript <= 0)
            {
                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            if (request.Campos == null || request.Campos.Count == 0)
            {
                return ErrorEditar(TercerosPlantillaValidacionErrorCatalog.EditarValidation, requestId, "campos", "Campos requeridos.");
            }

            return null;
        }

        private static AppResponses<TerceroOperacionResponseDto>? ValidateEliminar(
            int idRegistro,
            TerceroEliminarRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (request == null)
            {
                return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, requestId, "request", "Request requerido.");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarClaimRequired, requestId, "defaulalias", "Claim defaulalias requerido.");
            }

            if (idRegistro <= 0)
            {
                return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, requestId, "idRegistro", "IdRegistro debe ser mayor que cero.");
            }

            if (request.IdScript <= 0)
            {
                return ErrorEliminar(TercerosPlantillaValidacionErrorCatalog.EliminarValidation, requestId, "idScript", "IdScript debe ser mayor que cero.");
            }

            return null;
        }

        private static SharedFieldValidationResult ValidateCamposGuardar(
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string campoPrimaryKey,
            FieldValidationErrorKind primaryKeyErrorKind,
            bool validateRequiredFields = true)
        {
            var metadataByName = metadata
                .Where(x => !string.IsNullOrWhiteSpace(x.Nombre_Campo))
                .ToDictionary(x => x.Nombre_Campo.Trim(), StringComparer.OrdinalIgnoreCase);

            foreach (var field in campos.Keys)
            {
                if (!metadataByName.ContainsKey(field))
                {
                    return SharedFieldValidationResult.Fail(new FieldValidationResult(
                        field,
                        "Campo no permitido para la plantilla.",
                        FieldValidationErrorKind.FieldNotAllowed));
                }

                if (string.Equals(field, campoPrimaryKey, StringComparison.OrdinalIgnoreCase))
                {
                    return SharedFieldValidationResult.Fail(new FieldValidationResult(
                        field,
                        "No se permite enviar la primary key como campo modificable.",
                        primaryKeyErrorKind));
                }
            }

            if (validateRequiredFields)
            {
                var requiredValidation = ValidateRequiredFields(campos, metadata, campoPrimaryKey);
                if (requiredValidation != null)
                {
                    return SharedFieldValidationResult.Fail(requiredValidation);
                }
            }

            var campoTipoInvalido = ValidateFieldTypes(campos, metadata);
            if (campoTipoInvalido != null)
            {
                return SharedFieldValidationResult.Fail(campoTipoInvalido);
            }

            return SharedFieldValidationResult.Success(NormalizeFieldValues(campos));
        }

        private static FieldValidationResult? ValidateRequiredFields(
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string campoPrimaryKey)
        {
            var obligatorioFaltante = metadata
                .Where(x => x.Visible_Campo == 1 &&
                    x.Obligatorio_Campo == 1 &&
                    !string.Equals(x.Nombre_Campo, campoPrimaryKey, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Nombre_Campo?.Trim() ?? string.Empty)
                .FirstOrDefault(x => string.IsNullOrWhiteSpace(x) ||
                    !campos.TryGetValue(x, out var value) ||
                    IsNullOrEmptyValue(value));

            return string.IsNullOrWhiteSpace(obligatorioFaltante)
                ? null
                : new FieldValidationResult(
                    obligatorioFaltante,
                    "Campo obligatorio no enviado.",
                    FieldValidationErrorKind.RequiredField);
        }

        private static string MapCrearFieldValidationCode(FieldValidationErrorKind kind)
        {
            return kind switch
            {
                FieldValidationErrorKind.RequiredField => TercerosPlantillaValidacionErrorCatalog.CrearRequiredField,
                FieldValidationErrorKind.TypeInvalid => TercerosPlantillaValidacionErrorCatalog.CrearFieldTypeInvalid,
                _ => TercerosPlantillaValidacionErrorCatalog.CrearFieldNotAllowed
            };
        }

        private static string MapEditarFieldValidationCode(FieldValidationErrorKind kind)
        {
            return kind switch
            {
                FieldValidationErrorKind.RequiredField => TercerosPlantillaValidacionErrorCatalog.EditarRequiredField,
                FieldValidationErrorKind.TypeInvalid => TercerosPlantillaValidacionErrorCatalog.EditarFieldTypeInvalid,
                FieldValidationErrorKind.PrimaryKeyChangeForbidden => TercerosPlantillaValidacionErrorCatalog.EditarPrimaryKeyChangeForbidden,
                _ => TercerosPlantillaValidacionErrorCatalog.EditarFieldNotAllowed
            };
        }

        private static IReadOnlyDictionary<string, object?> NormalizeFieldValues(
            IReadOnlyDictionary<string, object?> campos)
        {
            return campos.ToDictionary(
                x => x.Key,
                x => NormalizeValue(x.Value),
                StringComparer.OrdinalIgnoreCase);
        }

        private static FieldValidationResult? ValidateFieldTypes(
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata)
        {
            var metadataByName = metadata
                .Where(x => !string.IsNullOrWhiteSpace(x.Nombre_Campo))
                .ToDictionary(x => x.Nombre_Campo.Trim(), StringComparer.OrdinalIgnoreCase);

            foreach (var entry in campos)
            {
                if (!metadataByName.TryGetValue(entry.Key, out var campo) ||
                    IsNullOrEmptyValue(entry.Value))
                {
                    continue;
                }

                var field = campo.Nombre_Campo.Trim();
                var value = NormalizeValue(entry.Value);
                var valueText = value?.ToString() ?? string.Empty;
                var tipoCampo = campo.Tipo_Campo?.Trim() ?? string.Empty;
                var normalizedType = tipoCampo.ToUpperInvariant();

                var varcharLength = ResolveMaxLength(normalizedType);
                if (varcharLength.HasValue && valueText.Length > varcharLength.Value)
                {
                    return new FieldValidationResult(
                        field,
                        $"El campo '{field}' supera la longitud maxima configurada ({varcharLength.Value}).",
                        FieldValidationErrorKind.TypeInvalid);
                }

                if (campo.Campo_correo_electrnico_pqr == 1 &&
                    !Regex.IsMatch(valueText, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                {
                    return new FieldValidationResult(
                        field,
                        $"El campo '{field}' debe tener formato de correo electronico.",
                        FieldValidationErrorKind.TypeInvalid);
                }

                if (normalizedType.StartsWith("INT", StringComparison.OrdinalIgnoreCase) &&
                    !int.TryParse(valueText, out _))
                {
                    return new FieldValidationResult(
                        field,
                        $"El campo '{field}' debe ser entero segun Tipo_Campo '{tipoCampo}'.",
                        FieldValidationErrorKind.TypeInvalid);
                }

                if ((normalizedType.StartsWith("DECIMAL", StringComparison.OrdinalIgnoreCase) ||
                    normalizedType.StartsWith("NUMERIC", StringComparison.OrdinalIgnoreCase) ||
                    normalizedType.StartsWith("DOUBLE", StringComparison.OrdinalIgnoreCase) ||
                    normalizedType.StartsWith("FLOAT", StringComparison.OrdinalIgnoreCase)) &&
                    !decimal.TryParse(valueText, out _))
                {
                    return new FieldValidationResult(
                        field,
                        $"El campo '{field}' debe ser numerico segun Tipo_Campo '{tipoCampo}'.",
                        FieldValidationErrorKind.TypeInvalid);
                }

                if ((normalizedType.StartsWith("DATE", StringComparison.OrdinalIgnoreCase) ||
                    normalizedType.StartsWith("DATETIME", StringComparison.OrdinalIgnoreCase)) &&
                    !DateTime.TryParse(valueText, out _))
                {
                    return new FieldValidationResult(
                        field,
                        $"El campo '{field}' debe ser fecha segun Tipo_Campo '{tipoCampo}'.",
                        FieldValidationErrorKind.TypeInvalid);
                }
            }

            return null;
        }

        private static int? ResolveMaxLength(string? tipoCampo)
        {
            if (string.IsNullOrWhiteSpace(tipoCampo))
            {
                return null;
            }

            var match = Regex.Match(tipoCampo.Trim(), @"^(N?VAR)?CHAR\((\d+)\)$", RegexOptions.IgnoreCase);
            return match.Success && int.TryParse(match.Groups[2].Value, out var length)
                ? length
                : null;
        }

        private static bool IsNullOrEmptyValue(object? value)
        {
            var normalized = NormalizeValue(value);
            return normalized == null || string.IsNullOrWhiteSpace(normalized.ToString());
        }

        private static object? NormalizeValue(object? value)
        {
            if (value is JsonElement jsonElement)
            {
                return jsonElement.ValueKind switch
                {
                    JsonValueKind.String => jsonElement.GetString(),
                    JsonValueKind.Number => jsonElement.GetRawText(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    JsonValueKind.Undefined => null,
                    _ => jsonElement.GetRawText()
                };
            }

            return value;
        }

        private static string BuildRowTomText(
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            IDictionary<string, object?> row)
        {
            var preferredFields = metadata
                .Where(x => x.Campo_Iidenti_pqr == 1 || x.Campo_nombre_pqr == 1)
                .OrderBy(x => x.Campo_Iidenti_pqr == 1 ? 0 : 1)
                .ThenBy(x => x.Orden_Campos)
                .Select(x => x.Nombre_Campo?.Trim() ?? string.Empty)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (preferredFields.Count == 0)
            {
                preferredFields = metadata
                    .Where(x => x.Visible_Campo == 1 && x.IDENTI_CAMPO != 1)
                    .OrderBy(x => x.Orden_Campos)
                    .Select(x => x.Nombre_Campo?.Trim() ?? string.Empty)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Take(3)
                    .ToList();
            }

            var parts = preferredFields
                .Select(field => row.TryGetValue(field, out var value) ? value?.ToString()?.Trim() : string.Empty)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();

            return string.Join(" | ", parts);
        }

        private async Task<DuplicidadEvaluationOutcome> EvaluarDuplicidadAsync(
            int idScript,
            long idPlantillaValidacion,
            string nombrePlantillaValidacion,
            string campoPrimaryKey,
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string defaultDbAlias,
            int? excluirIdRegistro,
            IReadOnlyCollection<string>? camposModificados,
            string requestId,
            bool confirmarHomonimia,
            string? codigoConfirmacionHomonimia,
            TerceroHomonimiaConfirmacionDto? homonimia,
            int? usuarioId,
            Stopwatch timer)
        {
            if (_duplicidadValidacionService == null)
            {
                var missingServiceResponse = TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                    TercerosPlantillaValidacionErrorCatalog.DuplicidadEvaluacionError,
                    requestId,
                    "duplicidad",
                    "Servicio de validacion de duplicidad no disponible.",
                    null);

                missingServiceResponse.data = new TerceroOperacionResponseDto
                {
                    IdScript = idScript,
                    IdRegistro = excluirIdRegistro ?? 0
                };

                _logger.LogError(
                    "terceros_duplicidad_service_missing requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idPlantillaValidacion={IdPlantillaValidacion} durationMs={DurationMs}",
                    requestId,
                    usuarioId,
                    idScript,
                    idPlantillaValidacion,
                    timer.ElapsedMilliseconds);

                return DuplicidadEvaluationOutcome.Blocked(missingServiceResponse);
            }

            var result = await _duplicidadValidacionService.EvaluarAsync(
                idPlantillaValidacion,
                nombrePlantillaValidacion,
                campoPrimaryKey,
                campos,
                metadata,
                defaultDbAlias,
                excluirIdRegistro,
                camposModificados,
                requestId);

            if (result.Success)
            {
                return DuplicidadEvaluationOutcome.Ok();
            }

            if (EsHomonimiaRevisable(result))
            {
                if (EsConfirmacionHomonimiaValida(
                    result.Duplicidad,
                    confirmarHomonimia,
                    codigoConfirmacionHomonimia,
                    homonimia))
                {
                    _logger.LogInformation(
                        "terceros_homonimia_confirmed requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idPlantillaValidacion={IdPlantillaValidacion} codigoRegla={CodigoRegla} candidatos={Candidatos} durationMs={DurationMs}",
                        requestId,
                        usuarioId,
                        idScript,
                        idPlantillaValidacion,
                        result.Duplicidad?.CodigoRegla,
                        result.Duplicidad?.Candidatos.Count ?? 0,
                        timer.ElapsedMilliseconds);

                    return DuplicidadEvaluationOutcome.Confirmed();
                }

                if (confirmarHomonimia || homonimia?.Confirmada == true)
                {
                    var invalid = TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                        TercerosPlantillaValidacionErrorCatalog.HomonimiaConfirmacionInvalida,
                        requestId,
                        result.Duplicidad?.Campos.FirstOrDefault()?.NombreCampo ?? "homonimia",
                        result.ErrorMessage,
                        BuildDuplicidadMetadata(result.Duplicidad));

                    if (result.Duplicidad != null)
                    {
                        invalid.data = new TerceroOperacionResponseDto
                        {
                            IdScript = idScript,
                            IdRegistro = excluirIdRegistro ?? 0,
                            Duplicidad = result.Duplicidad,
                            Homonimia = result.Duplicidad
                        };
                    }

                    _logger.LogWarning(
                        "terceros_homonimia_confirmation_invalid requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idPlantillaValidacion={IdPlantillaValidacion} codigoRegla={CodigoRegla} durationMs={DurationMs}",
                        requestId,
                        usuarioId,
                        idScript,
                        idPlantillaValidacion,
                        result.Duplicidad?.CodigoRegla,
                        timer.ElapsedMilliseconds);

                    return DuplicidadEvaluationOutcome.Blocked(invalid);
                }

                _logger.LogInformation(
                    "terceros_homonimia_detected requestId={RequestId} usuarioId={UsuarioId} idScript={IdScript} idPlantillaValidacion={IdPlantillaValidacion} codigoRegla={CodigoRegla} candidatos={Candidatos} durationMs={DurationMs}",
                    requestId,
                    usuarioId,
                    idScript,
                    idPlantillaValidacion,
                    result.Duplicidad?.CodigoRegla,
                    result.Duplicidad?.Candidatos.Count ?? 0,
                    timer.ElapsedMilliseconds);
            }

            var response = TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                result.ErrorCode ?? TercerosPlantillaValidacionErrorCatalog.DuplicidadEvaluacionError,
                requestId,
                result.Duplicidad?.Campos.FirstOrDefault()?.NombreCampo ?? "duplicidad",
                result.ErrorMessage,
                BuildDuplicidadMetadata(result.Duplicidad));

            if (result.Duplicidad != null)
            {
                response.data = new TerceroOperacionResponseDto
                {
                    IdScript = idScript,
                    IdRegistro = excluirIdRegistro ?? 0,
                    Duplicidad = result.Duplicidad,
                    Homonimia = EsHomonimiaRevisable(result) ? result.Duplicidad : null
                };
            }

            return DuplicidadEvaluationOutcome.Blocked(response);
        }

        private static bool EsHomonimiaRevisable(TercerosDuplicidadEvaluacionResult result)
        {
            return string.Equals(
                result.ErrorCode,
                TercerosPlantillaValidacionErrorCatalog.HomonimiaRequiereRevision,
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool EsConfirmacionHomonimiaValida(
            TerceroDuplicidadResultadoDto? duplicidad,
            bool confirmarHomonimia,
            string? codigoConfirmacionHomonimia,
            TerceroHomonimiaConfirmacionDto? homonimia)
        {
            if (duplicidad == null)
            {
                return false;
            }

            var confirmada = confirmarHomonimia || homonimia?.Confirmada == true;
            if (!confirmada)
            {
                return false;
            }

            var codigo = !string.IsNullOrWhiteSpace(codigoConfirmacionHomonimia)
                ? codigoConfirmacionHomonimia
                : homonimia?.CodigoRegla;

            if (!string.Equals(codigo?.Trim(), duplicidad.CodigoRegla, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var candidatosEsperados = duplicidad.Candidatos
                .Select(x => x.IdRegistro?.ToString())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (homonimia?.CandidatosRevisados == null || homonimia.CandidatosRevisados.Count == 0)
            {
                return false;
            }

            if (candidatosEsperados.Count == 0)
            {
                return false;
            }

            var candidatosRevisados = homonimia.CandidatosRevisados
                .Select(x => x.ToString())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return candidatosRevisados.Count == candidatosEsperados.Count
                && candidatosRevisados.All(candidatosEsperados.Contains);
        }

        private static IReadOnlyDictionary<string, object?>? BuildDuplicidadMetadata(TerceroDuplicidadResultadoDto? duplicidad)
        {
            return duplicidad == null
                ? null
                : new Dictionary<string, object?>
                {
                    ["codigoRegla"] = duplicidad.CodigoRegla,
                    ["accion"] = duplicidad.Accion,
                    ["candidatos"] = duplicidad.Candidatos.Count
                };
        }

        private static IReadOnlyDictionary<string, object?> MergeCamposParaDuplicidad(
            IDictionary<string, object?> valoresActuales,
            IReadOnlyDictionary<string, object?> camposActualizados,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string campoPrimaryKey)
        {
            var merged = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            foreach (var campo in metadata.Where(x => !string.IsNullOrWhiteSpace(x.Nombre_Campo)))
            {
                var nombreCampo = campo.Nombre_Campo.Trim();
                if (string.Equals(nombreCampo, campoPrimaryKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                merged[nombreCampo] = valoresActuales.TryGetValue(nombreCampo, out var actual)
                    ? NormalizeValue(actual)
                    : null;
            }

            foreach (var campo in camposActualizados)
            {
                merged[campo.Key] = NormalizeValue(campo.Value);
            }

            return merged;
        }

        private static IReadOnlyCollection<string> DetectarCamposModificados(
            IDictionary<string, object?> valoresActuales,
            IReadOnlyDictionary<string, object?> camposActualizados,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string campoPrimaryKey)
        {
            var metadataByName = metadata
                .Where(x => !string.IsNullOrWhiteSpace(x.Nombre_Campo))
                .ToDictionary(x => x.Nombre_Campo.Trim(), StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();

            foreach (var campo in camposActualizados)
            {
                if (string.Equals(campo.Key, campoPrimaryKey, StringComparison.OrdinalIgnoreCase) ||
                    !metadataByName.TryGetValue(campo.Key, out var campoMetadata))
                {
                    continue;
                }

                valoresActuales.TryGetValue(campo.Key, out var actual);
                if (!ValoresEquivalentes(actual, campo.Value, campoMetadata))
                {
                    result.Add(campoMetadata.Nombre_Campo.Trim());
                }
            }

            return result;
        }

        private static bool ValoresEquivalentes(
            object? actual,
            object? nuevo,
            CAMPOS_PLANTILLA_VALIDACION_PQR campo)
        {
            var actualNormalizado = NormalizeValue(actual);
            var nuevoNormalizado = NormalizeValue(nuevo);

            if (IsNullOrEmptyValue(actualNormalizado) && IsNullOrEmptyValue(nuevoNormalizado))
            {
                return true;
            }

            if (actualNormalizado == null || nuevoNormalizado == null)
            {
                return false;
            }

            var actualTexto = actualNormalizado.ToString()?.Trim() ?? string.Empty;
            var nuevoTexto = nuevoNormalizado.ToString()?.Trim() ?? string.Empty;
            if (campo.Campo_correo_electrnico_pqr == 1)
            {
                return string.Equals(actualTexto, nuevoTexto, StringComparison.OrdinalIgnoreCase);
            }

            return string.Equals(actualTexto, nuevoTexto, StringComparison.OrdinalIgnoreCase);
        }

        private static AppResponses<TerceroOperacionResponseDto> ErrorCrear(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                code,
                requestId,
                field,
                technicalDetail);
        }

        private static AppResponses<TerceroOperacionResponseDto> ErrorEditar(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                code,
                requestId,
                field,
                technicalDetail);
        }

        private static AppResponses<TerceroOperacionResponseDto> ErrorEliminar(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null,
            IReadOnlyDictionary<string, object?>? metadata = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<TerceroOperacionResponseDto>(
                code,
                requestId,
                field,
                technicalDetail,
                metadata);
        }

        private enum FieldValidationErrorKind
        {
            FieldNotAllowed,
            RequiredField,
            TypeInvalid,
            PrimaryKeyChangeForbidden
        }

        private sealed record FieldValidationResult(string Field, string Message, FieldValidationErrorKind Kind);

        private sealed record SharedFieldValidationResult(
            IReadOnlyDictionary<string, object?> NormalizedFields,
            FieldValidationResult? Error)
        {
            public static SharedFieldValidationResult Success(IReadOnlyDictionary<string, object?> normalizedFields)
            {
                return new SharedFieldValidationResult(normalizedFields, null);
            }

            public static SharedFieldValidationResult Fail(FieldValidationResult error)
            {
                return new SharedFieldValidationResult(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase), error);
            }
        }

        private sealed record DuplicidadEvaluationOutcome(
            AppResponses<TerceroOperacionResponseDto>? Response,
            bool HomonimiaConfirmada)
        {
            public static DuplicidadEvaluationOutcome Ok()
            {
                return new DuplicidadEvaluationOutcome(null, false);
            }

            public static DuplicidadEvaluationOutcome Confirmed()
            {
                return new DuplicidadEvaluationOutcome(null, true);
            }

            public static DuplicidadEvaluationOutcome Blocked(AppResponses<TerceroOperacionResponseDto> response)
            {
                return new DuplicidadEvaluationOutcome(response, false);
            }
        }
    }
}

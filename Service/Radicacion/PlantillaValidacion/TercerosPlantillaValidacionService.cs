using System.Collections;
using System.Diagnostics;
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
    }

    public sealed class TercerosPlantillaValidacionService : ITercerosPlantillaValidacionService
    {
        private const string ModoCrear = "crear";
        private const string ModoEditar = "editar";
        private readonly ITercerosPlantillaValidacionRepository _repository;
        private readonly ICamposPlantillaValidacionR _camposPlantillaValidacionR;
        private readonly ILogger<TercerosPlantillaValidacionService> _logger;

        public TercerosPlantillaValidacionService(
            ITercerosPlantillaValidacionRepository repository,
            ICamposPlantillaValidacionR camposPlantillaValidacionR,
            ILogger<TercerosPlantillaValidacionService> logger)
        {
            _repository = repository;
            _camposPlantillaValidacionR = camposPlantillaValidacionR;
            _logger = logger;
        }

        public async Task<AppResponses<TerceroFormularioResponseDto>> ObtenerFormularioAsync(
            TerceroFormularioRequestDto request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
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

                var campoPrimaryKey = ResolvePrimaryKey(camposMetadata);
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
                        .OrderBy(x => x.Orden_Campos)
                        .Select(x => MapCampo(x, campoPrimaryKey, valores))
                        .ToList(),
                    Permisos = new TerceroFormularioPermisosDto
                    {
                        PuedeAdicionar = modo == ModoCrear,
                        PuedeEditar = modo == ModoEditar,
                        PuedeEliminar = false
                    }
                };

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

        private static string ResolvePrimaryKey(IEnumerable<CAMPOS_PLANTILLA_VALIDACION_PQR> campos)
        {
            return campos.FirstOrDefault(x => x.IDENTI_CAMPO == 1)?.Nombre_Campo?.Trim() ?? string.Empty;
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
                Orden = campo.Orden_Campos,
                Visible = campo.Visible_Campo == 1,
                Obligatorio = campo.Obligatorio_Campo == 1,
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
    }
}

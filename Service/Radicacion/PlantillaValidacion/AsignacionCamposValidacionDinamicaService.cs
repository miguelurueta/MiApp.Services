using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Models.Models.Radicacion.PlantillaValidacion;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
using System.Globalization;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
    public interface IAsignacionCamposValidacionDinamicaService
    {
        Task<AppResponses<AsignacionCamposValidacionDinamicaResponseDto>> AsignarCamposAsync(
            AsignacionCamposValidacionDinamicaRequestDto request,
            string defaultDbAlias,
            string requestId);
    }

    public sealed class AsignacionCamposValidacionDinamicaService : IAsignacionCamposValidacionDinamicaService
    {
        private const string OrigenValidacionDinamica = "VALIDACION_DINAMICA";

        private readonly IRaScriptActividadesR _scriptActividadesR;
        private readonly IPlantillaValidacionR _plantillaValidacionR;
        private readonly ICamposPlantillaValidacionR _camposPlantillaValidacionR;
        private readonly IDetallePlantillaRadicadoR _detallePlantillaRadicadoR;

        public AsignacionCamposValidacionDinamicaService(
            IRaScriptActividadesR scriptActividadesR,
            IPlantillaValidacionR plantillaValidacionR,
            ICamposPlantillaValidacionR camposPlantillaValidacionR,
            IDetallePlantillaRadicadoR detallePlantillaRadicadoR)
        {
            _scriptActividadesR = scriptActividadesR;
            _plantillaValidacionR = plantillaValidacionR;
            _camposPlantillaValidacionR = camposPlantillaValidacionR;
            _detallePlantillaRadicadoR = detallePlantillaRadicadoR;
        }

        public async Task<AppResponses<AsignacionCamposValidacionDinamicaResponseDto>> AsignarCamposAsync(
            AsignacionCamposValidacionDinamicaRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            try
            {
                var requestError = ValidarRequest(request, defaultDbAlias, requestId);
                if (requestError != null)
                {
                    return requestError;
                }

                if (!int.TryParse(request.IdRegistroValidacion, out var idRegistroValidacion))
                {
                    return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "IdRegistroValidacion debe ser numerico.", requestId);
                }

                var script = await _scriptActividadesR.SolicitaEstructuraScripValidacion(request.IdScript, defaultDbAlias);
                if (!script.Success)
                {
                    return Error("VALIDACION_DINAMICA_REPOSITORY_ERROR", "No fue posible consultar el script de validacion.", requestId);
                }

                if (script.Data == null)
                {
                    return Error("VALIDACION_DINAMICA_SCRIPT_NOT_FOUND", "El script de validacion no existe o no esta activo.", requestId);
                }

                if (!string.Equals(script.Data.NOMBRE_CAMPO, request.CampoRadicacion, StringComparison.OrdinalIgnoreCase))
                {
                    return Error("VALIDACION_DINAMICA_FIELD_NOT_ALLOWED", "El campo de radicacion no corresponde al script activo.", requestId);
                }

                var relaciones = await _plantillaValidacionR.SolicitaRelacionCamposValidacionDinamica(
                    request.IdScript,
                    defaultDbAlias);
                if (!relaciones.Success)
                {
                    return Error("VALIDACION_DINAMICA_REPOSITORY_ERROR", "No fue posible consultar la relacion fuente destino.", requestId);
                }

                var relacionesDestino = relaciones.Data ?? new List<RelCamposValRadic>();
                if (relacionesDestino.Count == 0)
                {
                    return Success(request, new List<CampoAsignadoValidacionDinamicaDto>(), requestId);
                }

                var nombrePlantilla = await _plantillaValidacionR.SolicitaNombrePlantillaValidacion(
                    request.IdScript,
                    defaultDbAlias);
                if (!nombrePlantilla.Success || string.IsNullOrWhiteSpace(nombrePlantilla.Data))
                {
                    return Error("VALIDACION_DINAMICA_SOURCE_DATA_NOT_FOUND", "No fue posible resolver la plantilla de validacion.", requestId);
                }

                var idPlantillaValidacion = relacionesDestino.First().Plantilla_Validacion_Id_Plantilla_Validacion;
                var campoPrimary = await _camposPlantillaValidacionR.RetornaCampoPrimarykeyPlantillaValidacion(
                    idPlantillaValidacion,
                    defaultDbAlias);
                if (!campoPrimary.Success || string.IsNullOrWhiteSpace(campoPrimary.Data))
                {
                    return Error("VALIDACION_DINAMICA_SOURCE_DATA_NOT_FOUND", "No fue posible resolver el campo primary de validacion.", requestId);
                }

                var valoresFuente = await _plantillaValidacionR.SolictaDatosFuenteDestinoPlantillaValidacionRemitennte(
                    idRegistroValidacion,
                    nombrePlantilla.Data,
                    campoPrimary.Data,
                    relacionesDestino,
                    defaultDbAlias);
                if (!valoresFuente.Success || valoresFuente.Data == null || valoresFuente.Data.Count == 0)
                {
                    return Error("VALIDACION_DINAMICA_SOURCE_DATA_NOT_FOUND", "No se encontraron datos fuente para el registro seleccionado.", requestId);
                }

                var filaFuente = valoresFuente.Data.First();
                var campos = new List<CampoAsignadoValidacionDinamicaDto>();
                foreach (var relacion in relacionesDestino)
                {
                    var detalleDestino = await _detallePlantillaRadicadoR.RetornaDetalleCampoPlantillaRadicacion(
                        request.IdPlantillaRadicacion,
                        relacion.Campo_Destino_Plan_Radic,
                        defaultDbAlias);

                    if (!detalleDestino.Success)
                    {
                        return Error("VALIDACION_DINAMICA_REPOSITORY_ERROR", "No fue posible consultar el detalle del campo destino.", requestId);
                    }

                    if (detalleDestino.Data == null)
                    {
                        return Error("VALIDACION_DINAMICA_DESTINATION_NOT_FOUND", "El campo destino no pertenece a la plantilla de radicacion.", requestId);
                    }

                    var valorFuente = ObtenerValor(filaFuente, relacion.Campo_Fuente_Plan_Valid);
                    campos.Add(new CampoAsignadoValidacionDinamicaDto
                    {
                        NombreCampo = relacion.Campo_Destino_Plan_Radic,
                        TipoCampo = detalleDestino.Data.Tipo_Campo,
                        Valor = NormalizarValor(valorFuente, detalleDestino.Data),
                        SoloLectura = true,
                        Origen = OrigenValidacionDinamica
                    });
                }

                return Success(request, campos, requestId);
            }
            catch
            {
                return Error("VALIDACION_DINAMICA_UNEXPECTED", "Error inesperado al asignar campos de validacion dinamica.", requestId);
            }
        }

        private static AppResponses<AsignacionCamposValidacionDinamicaResponseDto>? ValidarRequest(
            AsignacionCamposValidacionDinamicaRequestDto request,
            string defaultDbAlias,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Error("VALIDACION_DINAMICA_CLAIM_REQUIRED", "Claim defaulalias requerido.", requestId);
            }

            if (request == null)
            {
                return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "Request requerido.", requestId);
            }

            if (request.IdScript <= 0)
            {
                return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "IdScript debe ser mayor que cero.", requestId);
            }

            if (string.IsNullOrWhiteSpace(request.CampoRadicacion))
            {
                return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "CampoRadicacion es requerido.", requestId);
            }

            if (request.IdPlantillaRadicacion <= 0)
            {
                return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "IdPlantillaRadicacion debe ser mayor que cero.", requestId);
            }

            if (string.IsNullOrWhiteSpace(request.IdRegistroValidacion))
            {
                return Error("VALIDACION_DINAMICA_REQUEST_INVALID", "IdRegistroValidacion es requerido.", requestId);
            }

            return null;
        }

        private static object? ObtenerValor(object fila, string nombreCampo)
        {
            if (fila is IDictionary<string, object> dictionary)
            {
                return dictionary.TryGetValue(nombreCampo, out var value)
                    ? value
                    : dictionary.FirstOrDefault(x => string.Equals(x.Key, nombreCampo, StringComparison.OrdinalIgnoreCase)).Value;
            }

            var property = fila.GetType().GetProperties()
                .FirstOrDefault(x => string.Equals(x.Name, nombreCampo, StringComparison.OrdinalIgnoreCase));

            return property?.GetValue(fila);
        }

        private static string NormalizarValor(object? valor, DetallePlantillaRadicado detalleDestino)
        {
            if (valor == null)
            {
                return string.Empty;
            }

            var tipo = detalleDestino.Tipo_Campo?.Trim().ToUpperInvariant() ?? string.Empty;
            var texto = valor is DateTime fecha
                ? fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : Convert.ToString(valor, CultureInfo.InvariantCulture) ?? string.Empty;

            if (tipo.Contains("DATE") && DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaParseada))
            {
                return fechaParseada.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            if ((tipo.Contains("INT") || tipo.Contains("NUM")) && decimal.TryParse(texto, NumberStyles.Any, CultureInfo.InvariantCulture, out var numero))
            {
                return tipo.Contains("INT")
                    ? Convert.ToInt64(Math.Truncate(numero)).ToString(CultureInfo.InvariantCulture)
                    : numero.ToString(CultureInfo.InvariantCulture);
            }

            if (detalleDestino.tam_campo > 0 && texto.Length > detalleDestino.tam_campo)
            {
                return texto.Substring(0, detalleDestino.tam_campo);
            }

            return texto;
        }

        private static AppResponses<AsignacionCamposValidacionDinamicaResponseDto> Success(
            AsignacionCamposValidacionDinamicaRequestDto request,
            List<CampoAsignadoValidacionDinamicaDto> campos,
            string requestId)
        {
            return new AppResponses<AsignacionCamposValidacionDinamicaResponseDto>
            {
                success = true,
                message = "OK",
                data = new AsignacionCamposValidacionDinamicaResponseDto
                {
                    IdScript = request.IdScript,
                    CampoRadicacion = request.CampoRadicacion,
                    Campos = campos
                },
                meta = new AppMeta
                {
                    Status = "OK",
                    RequestId = requestId,
                    Total = campos.Count
                },
                errors = Array.Empty<object>()
            };
        }

        private static AppResponses<AsignacionCamposValidacionDinamicaResponseDto> Error(
            string code,
            string message,
            string requestId)
        {
            return new AppResponses<AsignacionCamposValidacionDinamicaResponseDto>
            {
                success = false,
                message = $"{code}: {message}",
                data = new AsignacionCamposValidacionDinamicaResponseDto(),
                meta = new AppMeta
                {
                    Status = code,
                    RequestId = requestId
                },
                errors = new object[]
                {
                    new AppError
                    {
                        Type = "Functional",
                        Field = "",
                        Message = message,
                        Code = code,
                        UserMessage = message
                    }
                }
            };
        }
    }
}

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Detalle;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Acciones
{
    public sealed class ConsultaPreviaRadicadoActionService : IConsultaPreviaRadicadoActionService
    {
        private static readonly HashSet<string> CamposOperativosNoCopiables =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "radicado",
                "codigoBarras",
                "fechaRadicacion",
                "idRadicado",
                "idPlantilla",
                "tipo",
                "idExpedienteActual",
                "idEstadoRadicado",
                "idTarea",
                "acciones"
            };

        private readonly IConsultaPreviaRadicadoDetalleService _detalleService;
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly ILogger<ConsultaPreviaRadicadoActionService>? _logger;

        public ConsultaPreviaRadicadoActionService(
            IConsultaPreviaRadicadoDetalleService detalleService,
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            ILogger<ConsultaPreviaRadicadoActionService>? logger = null)
        {
            _detalleService = detalleService;
            _estructuraService = estructuraService;
            _errorFactory = errorFactory;
            _logger = logger;
        }

        public async Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> CopiarDatosAsync(
            ConsultaPreviaRadicadoCopiarDatosRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            var command = BuildCommand(request);
            var validation = ValidateCopiarDatosRequest(command, defaultDbAlias, usuarioId, requestId);
            if (validation != null)
            {
                _logger?.LogWarning(
                    "ConsultaPrevia copiar datos request invalido. requestId={RequestId} usuarioId={UsuarioId} idPlantillaOrigen={IdPlantillaOrigen} idPlantillaDestino={IdPlantillaDestino} tipoDestino={TipoDestino} modo={Modo} radicadoOrigenHash={RadicadoOrigenHash}",
                    requestId,
                    usuarioId,
                    command.IdPlantillaOrigen,
                    command.IdPlantillaDestino,
                    command.TipoDestino,
                    command.Modo,
                    HashRadicado(command.RadicadoOrigen));

                return validation;
            }

            var elapsed = Stopwatch.StartNew();
            try
            {
                _logger?.LogInformation(
                    "ConsultaPrevia copiar datos iniciado. requestId={RequestId} usuarioId={UsuarioId} defaultAlias={DefaultAlias} idPlantillaOrigen={IdPlantillaOrigen} idPlantillaDestino={IdPlantillaDestino} tipoDestino={TipoDestino} modo={Modo} radicadoOrigenHash={RadicadoOrigenHash}",
                    requestId,
                    usuarioId,
                    defaultDbAlias,
                    command.IdPlantillaOrigen,
                    command.IdPlantillaDestino,
                    command.TipoDestino,
                    command.Modo,
                    HashRadicado(command.RadicadoOrigen));

                var origen = await LoadOrigenDetalle(command, defaultDbAlias, usuarioId, requestId, cancellationToken);
                if (!origen.success)
                {
                    return FromDependencyFailure(
                        origen,
                        requestId,
                        ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenNotFound);
                }

                var destino = await LoadPlantillaDestino(command, defaultDbAlias, usuarioId, requestId, cancellationToken);
                if (!destino.success)
                {
                    return FromDependencyFailure(
                        destino,
                        requestId,
                        ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida);
                }

                var mapping = BuildCampoMapping(origen.data, destino.data, command);
                if (mapping.Campos.Count == 0)
                {
                    _logger?.LogWarning(
                        "ConsultaPrevia copiar datos sin campos compatibles. requestId={RequestId} idPlantillaOrigen={IdPlantillaOrigen} idPlantillaDestino={IdPlantillaDestino} camposNoMapeados={CamposNoMapeados} elapsedMs={ElapsedMs}",
                        requestId,
                        command.IdPlantillaOrigen,
                        command.IdPlantillaDestino,
                        mapping.CamposNoMapeados.Count,
                        elapsed.ElapsedMilliseconds);

                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.CopiarSinCamposCompatibles),
                        "campos",
                        requestId,
                        "sin_campos_compatibles");
                }

                var dto = BuildCopiarDatosResponse(command, mapping, requestId);
                _logger?.LogInformation(
                    "ConsultaPrevia copiar datos exitoso. requestId={RequestId} idPlantillaOrigen={IdPlantillaOrigen} idPlantillaDestino={IdPlantillaDestino} tipoDestino={TipoDestino} modo={Modo} camposMapeadosCount={CamposMapeadosCount} camposNoMapeadosCount={CamposNoMapeadosCount} requiereConfirmacionSobrescritura={RequiereConfirmacionSobrescritura} elapsedMs={ElapsedMs}",
                    requestId,
                    command.IdPlantillaOrigen,
                    command.IdPlantillaDestino,
                    command.TipoDestino,
                    command.Modo,
                    dto.Campos.Count,
                    dto.CamposNoMapeados.Count,
                    dto.RequiereConfirmacionSobrescritura,
                    elapsed.ElapsedMilliseconds);

                return Success(dto, requestId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                _logger?.LogError(ex, "ConsultaPrevia copiar datos error repositorio. requestId={RequestId} elapsedMs={ElapsedMs}", requestId, elapsed.ElapsedMilliseconds);
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError),
                    "repository",
                    requestId,
                    ex.Message);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "ConsultaPrevia copiar datos error inesperado. requestId={RequestId} elapsedMs={ElapsedMs}", requestId, elapsed.ElapsedMilliseconds);
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.CopiarUnexpected),
                    "unexpected",
                    requestId,
                    ex.Message);
            }
        }

        private static ConsultaPreviaRadicadoCopiarDatosCommand BuildCommand(ConsultaPreviaRadicadoCopiarDatosRequestDto? request)
        {
            return new ConsultaPreviaRadicadoCopiarDatosCommand
            {
                RadicadoOrigen = NormalizeRadicado(request?.RadicadoOrigen),
                IdPlantillaOrigen = request?.IdPlantillaOrigen ?? 0,
                IdPlantillaDestino = request?.IdPlantillaDestino ?? 0,
                TipoDestino = NormalizeTipo(request?.TipoDestino),
                Modo = NormalizeModo(request?.Modo),
                CamposDestinoActuales = new Dictionary<string, object?>(
                    request?.CamposDestinoActuales ?? new Dictionary<string, object?>(),
                    StringComparer.OrdinalIgnoreCase)
            };
        }

        private AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>? ValidateCopiarDatosRequest(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(command.RadicadoOrigen) || command.RadicadoOrigen.Length > 60)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenInvalido, "radicadoOrigen", requestId);
            }

            if (command.IdPlantillaOrigen <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaOrigenInvalida, "idPlantillaOrigen", requestId);
            }

            if (command.IdPlantillaDestino <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida, "idPlantillaDestino", requestId);
            }

            if (command.TipoDestino is not ("entrante" or "saliente"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido, "tipoDestino", requestId);
            }

            if (command.Modo is not ("remplaza" or "agrega"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.CopiarModoInvalido, "modo", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoCopiarDatosResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        private Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> LoadOrigenDetalle(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _detalleService.GetDetalleAsync(command.RadicadoOrigen, command.IdPlantillaOrigen, command.TipoDestino, defaultDbAlias, usuarioId, requestId, cancellationToken);
        }

        private Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> LoadPlantillaDestino(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _estructuraService.GetEstructuraAsync(command.IdPlantillaDestino, command.TipoDestino, defaultDbAlias, usuarioId, requestId, cancellationToken);
        }

        private static ConsultaPreviaRadicadoCopiarDatosResult BuildCampoMapping(
            ConsultaPreviaRadicadoDetalleDto origen,
            ConsultaPreviaRadicadoEstructuraDto destino,
            ConsultaPreviaRadicadoCopiarDatosCommand command)
        {
            var destinoPorCanonico = destino.Campos
                .Where(c => c.Visible)
                .GroupBy(c => c.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var copiables = new List<ConsultaPreviaRadicadoCampoCopiableModel>();
            var noMapeados = new List<ConsultaPreviaRadicadoCampoNoMapeadoModel>();

            foreach (var origenCampo in origen.Campos.Where(c => c.Visible).OrderBy(c => c.Orden))
            {
                if (CamposOperativosNoCopiables.Contains(origenCampo.NombreCanonico))
                {
                    noMapeados.Add(NoMapeado(origenCampo, "campo_operativo_no_copiable"));
                    continue;
                }

                if (!destinoPorCanonico.TryGetValue(origenCampo.NombreCanonico, out var destinoCampo))
                {
                    noMapeados.Add(NoMapeado(origenCampo, "sin_campo_destino_compatible"));
                    continue;
                }

                copiables.Add(new ConsultaPreviaRadicadoCampoCopiableModel
                {
                    NombreCampoOrigen = origenCampo.NombreCampo,
                    NombreCampoDestino = destinoCampo.NombreCampo,
                    NombreCanonico = origenCampo.NombreCanonico,
                    Etiqueta = string.IsNullOrWhiteSpace(destinoCampo.Etiqueta) ? origenCampo.Etiqueta : destinoCampo.Etiqueta,
                    Valor = NormalizeJsonValue(origenCampo.Valor),
                    Estrategia = "copiar",
                    SobrescribeValorExistente = DetectSobrescritura(command.CamposDestinoActuales, destinoCampo, origenCampo.Valor)
                });
            }

            return new ConsultaPreviaRadicadoCopiarDatosResult
            {
                Campos = copiables,
                CamposNoMapeados = noMapeados,
                RequiereConfirmacionSobrescritura = copiables.Any(c => c.SobrescribeValorExistente)
            };
        }

        private static ConsultaPreviaRadicadoCampoNoMapeadoModel NoMapeado(ConsultaPreviaRadicadoDetalleCampoDto campo, string motivo)
        {
            return new ConsultaPreviaRadicadoCampoNoMapeadoModel
            {
                NombreCampoOrigen = campo.NombreCampo,
                NombreCanonico = string.IsNullOrWhiteSpace(campo.NombreCanonico) ? null : campo.NombreCanonico,
                Etiqueta = campo.Etiqueta,
                Motivo = motivo
            };
        }

        private static bool DetectSobrescritura(IReadOnlyDictionary<string, object?> actuales, ConsultaPreviaRadicadoCampoDto destinoCampo, object? nuevoValor)
        {
            if (actuales.Count == 0)
            {
                return false;
            }

            if (!actuales.TryGetValue(destinoCampo.NombreCanonico, out var actual) && !actuales.TryGetValue(destinoCampo.NombreCampo, out actual))
            {
                return false;
            }

            var actualText = NormalizeComparable(actual);
            var nuevoText = NormalizeComparable(nuevoValor);

            return !string.IsNullOrWhiteSpace(actualText) && !string.Equals(actualText, nuevoText, StringComparison.Ordinal);
        }

        private static ConsultaPreviaRadicadoCopiarDatosResponseDto BuildCopiarDatosResponse(
            ConsultaPreviaRadicadoCopiarDatosCommand command,
            ConsultaPreviaRadicadoCopiarDatosResult result,
            string requestId)
        {
            return new ConsultaPreviaRadicadoCopiarDatosResponseDto
            {
                RadicadoOrigen = command.RadicadoOrigen,
                IdPlantillaOrigen = command.IdPlantillaOrigen,
                IdPlantillaDestino = command.IdPlantillaDestino,
                TipoDestino = command.TipoDestino,
                Modo = command.Modo,
                Campos = result.Campos.Select(c => new ConsultaPreviaRadicadoCampoCopiableDto
                {
                    NombreCampoOrigen = c.NombreCampoOrigen,
                    NombreCampoDestino = c.NombreCampoDestino,
                    NombreCanonico = c.NombreCanonico,
                    Etiqueta = c.Etiqueta,
                    Valor = NormalizeJsonValue(c.Valor),
                    Estrategia = c.Estrategia,
                    SobrescribeValorExistente = c.SobrescribeValorExistente
                }).ToArray(),
                CamposNoMapeados = result.CamposNoMapeados.Select(c => new ConsultaPreviaRadicadoCampoNoMapeadoDto
                {
                    NombreCampoOrigen = c.NombreCampoOrigen,
                    NombreCanonico = c.NombreCanonico,
                    Etiqueta = c.Etiqueta,
                    Motivo = c.Motivo
                }).ToArray(),
                RequiereConfirmacionSobrescritura = result.RequiereConfirmacionSobrescritura,
                RequestId = requestId
            };
        }

        private AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto> FromDependencyFailure<T>(AppResponses<T> source, string requestId, string fallbackCode)
        {
            var code = source.errors?.OfType<AppError>().Select(error => error.Code).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            var mappedCode = code switch
            {
                ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound => ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenNotFound,
                ConsultaPreviaRadicadoErrorCatalog.DetalleRadicadoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarRadicadoOrigenInvalido,
                ConsultaPreviaRadicadoErrorCatalog.DetalleIdPlantillaInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaOrigenInvalida,
                ConsultaPreviaRadicadoErrorCatalog.DetalleTipoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido,
                ConsultaPreviaRadicadoErrorCatalog.DetalleClaimRequired => ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                ConsultaPreviaRadicadoErrorCatalog.DetalleRepositoryError => ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError,
                ConsultaPreviaRadicadoErrorCatalog.NoConfigurada => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida,
                ConsultaPreviaRadicadoErrorCatalog.IdPlantillaInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarPlantillaDestinoInvalida,
                ConsultaPreviaRadicadoErrorCatalog.TipoInvalido => ConsultaPreviaRadicadoErrorCatalog.CopiarTipoDestinoInvalido,
                ConsultaPreviaRadicadoErrorCatalog.ClaimRequired => ConsultaPreviaRadicadoErrorCatalog.CopiarClaimRequired,
                ConsultaPreviaRadicadoErrorCatalog.RepositoryError => ConsultaPreviaRadicadoErrorCatalog.CopiarRepositoryError,
                _ => fallbackCode
            };

            return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoCopiarDatosResponseDto>(ConsultaPreviaRadicadoErrorCatalog.Get(mappedCode), "dependency", requestId);
        }

        private static AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto> Success(ConsultaPreviaRadicadoCopiarDatosResponseDto data, string requestId)
        {
            return new AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>
            {
                success = true,
                message = "OK",
                data = data,
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0",
                    Metadata = new Dictionary<string, object?>
                    {
                        ["camposMapeadosCount"] = data.Campos.Count,
                        ["camposNoMapeadosCount"] = data.CamposNoMapeados.Count,
                        ["requiereConfirmacionSobrescritura"] = data.RequiereConfirmacionSobrescritura
                    }
                }
            };
        }

        private static string NormalizeRadicado(string? radicado) => (radicado ?? string.Empty).Trim();

        private static string NormalizeTipo(string? tipo) => (tipo ?? string.Empty).Trim().ToLowerInvariant();

        private static string NormalizeModo(string? modo) => (modo ?? string.Empty).Trim().ToLowerInvariant();

        private static object? NormalizeJsonValue(object? value)
        {
            if (value is JsonElement element)
            {
                return element.ValueKind switch
                {
                    JsonValueKind.String => element.GetString(),
                    JsonValueKind.Number when element.TryGetInt64(out var longValue) => longValue,
                    JsonValueKind.Number when element.TryGetDouble(out var doubleValue) => doubleValue,
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => element.ToString()
                };
            }

            return value;
        }

        private static string NormalizeComparable(object? value)
        {
            var normalized = NormalizeJsonValue(value);
            return normalized switch
            {
                null => string.Empty,
                string text => text.Trim(),
                DateTime date => date.ToString("O"),
                _ => Convert.ToString(normalized, System.Globalization.CultureInfo.InvariantCulture)?.Trim() ?? string.Empty
            };
        }

        private static string HashRadicado(string radicado)
        {
            if (string.IsNullOrWhiteSpace(radicado))
            {
                return string.Empty;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(radicado.Trim()));
            return Convert.ToHexString(hash)[..12].ToLowerInvariant();
        }
    }
}

using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.TipoTramite;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Radicacion.PlantillaRadicado;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRegistrarRadicacionEntranteService
    {
        Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias,
            string ipUsuario);
    }

    public sealed class RegistrarRadicacionEntranteService : IRegistrarRadicacionEntranteService
    {
        private readonly IDetallePlantillaRadicadoR _detallePlantillaRadicadoRepository;
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _systemPlantillaRadicadoRepository;
        private readonly IRegistrarRadicacionEntranteRepository _registrarRepository;
        private readonly ISolicitaParametrosRadicadosService _solicitaParametrosRadicadosService;
        private readonly ITipoDocEntranteR _tipoDocEntranteRepository;
        private readonly IValidaCamposObligatoriosService _validaCamposObligatoriosService;
        private readonly IValidaDimensionCamposService _validaDimensionCamposService;
        private readonly IValidaCamposDinamicosUnicosRadicacionService _validaCamposDinamicosUnicosRadicacionService;

        public RegistrarRadicacionEntranteService(
            IDetallePlantillaRadicadoR detallePlantillaRadicadoRepository,
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR systemPlantillaRadicadoRepository,
            IRegistrarRadicacionEntranteRepository registrarRepository,
            ISolicitaParametrosRadicadosService solicitaParametrosRadicadosService,
            ITipoDocEntranteR tipoDocEntranteRepository,
            IValidaCamposObligatoriosService validaCamposObligatoriosService,
            IValidaDimensionCamposService validaDimensionCamposService,
            IValidaCamposDinamicosUnicosRadicacionService validaCamposDinamicosUnicosRadicacionService)
        {
            _detallePlantillaRadicadoRepository = detallePlantillaRadicadoRepository;
            _remitDestInternoRepository = remitDestInternoRepository;
            _systemPlantillaRadicadoRepository = systemPlantillaRadicadoRepository;
            _registrarRepository = registrarRepository;
            _solicitaParametrosRadicadosService = solicitaParametrosRadicadosService;
            _tipoDocEntranteRepository = tipoDocEntranteRepository;
            _validaCamposObligatoriosService = validaCamposObligatoriosService;
            _validaDimensionCamposService = validaDimensionCamposService;
            _validaCamposDinamicosUnicosRadicacionService = validaCamposDinamicosUnicosRadicacionService;
        }

        public async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias,
            string ipUsuario)
        {
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }
            if (string.IsNullOrWhiteSpace(ipUsuario))
            {
                ipUsuario = "#IP no disponible";
            }

            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            if (request.IdPlantilla <= 0)
            {
                return Validation("IdPlantilla", "IdPlantilla requerido");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Validation("idUsuarioGestion", "Usuario de gestion no encontrado");
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation("Relacion_Id_Usuario_Radicacion", "Usuario radicador relacionado invalido");
                }

                var requestCanonico = CanonicalizarRequest(request);
                if (requestCanonico.TipoRadicado.IdTipoRadicado <= 0)
                {
                    return Validation("IdTipoRadicado", "IdTipoRadicado requerido");
                }

                if (requestCanonico.Destinatario.id_Remit_Dest_Int <= 0)
                {
                    return Validation("id_Remit_Dest_Int", "Destinatario.id_Remit_Dest_Int requerido");
                }

                if (requestCanonico.Tipo_tramite.tipo_doc_entrante <= 0)
                {
                    return Validation("tipo_doc_entrante", "Tipo_tramite.tipo_doc_entrante requerido");
                }
                if (string.IsNullOrWhiteSpace(requestCanonico.Tipo_tramite.Descripcion))
                {
                    return Validation("Descripcion", "Tipo_tramite.Descripcion requerido");
                }

                var citaEstructuraTipoDoEntrante = await _tipoDocEntranteRepository.SolicitaEstructuraTipoDoEntrante(
                    requestCanonico.Tipo_tramite.tipo_doc_entrante,
                    defaultDbAlias);

                if (!citaEstructuraTipoDoEntrante.success || citaEstructuraTipoDoEntrante.data == null)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = citaEstructuraTipoDoEntrante.message,
                        errors = citaEstructuraTipoDoEntrante.errors,
                        data = null!
                    };
                }

                var parametrosBackendResult = await _solicitaParametrosRadicadosService.SolicitaParametrosRadicados(
                    requestCanonico.Destinatario.id_Remit_Dest_Int,
                    requestCanonico.Tipo_tramite.tipo_doc_entrante,
                    idUsuarioRadicacion,
                    defaultDbAlias);

                if (!parametrosBackendResult.success || parametrosBackendResult.data == null)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = parametrosBackendResult.message,
                        errors = parametrosBackendResult.errors,
                        data = null!
                    };
                }
                parametrosBackendResult.data.RemitDestInterno.IdRemitDestInterno = requestCanonico.Destinatario.id_Remit_Dest_Int;
                parametrosBackendResult.data.RemitDestInterno.Login_Usuario = usuarioGestion.data.Login_Usuario;

                var estructuraPlantilla = await _systemPlantillaRadicadoRepository
                    .SolicitaEstructuraPlantillaRadicacion(requestCanonico.IdPlantilla, defaultDbAlias);

                if (!estructuraPlantilla.Success || estructuraPlantilla.Data == null)
                {
                    return Validation("IdPlantilla", $"No se encontró estructura para idPlantilla={requestCanonico.IdPlantilla}");
                }

                var camposDinamicos = await _detallePlantillaRadicadoRepository
                    .SolicitaCamposDnamicos(requestCanonico.IdPlantilla, defaultDbAlias);

                if (!camposDinamicos.Success || camposDinamicos.Data == null)
                {
                    return Validation("IdPlantilla", $"No se pudo consultar detalle_plantilla_radicado para idPlantilla={requestCanonico.IdPlantilla}");
                }

                var validacionCampos = await _validaCamposObligatoriosService.ValidaCamposObligatoriosAsync(
                    requestCanonico,
                    defaultDbAlias,
                    camposDinamicos.Data);

                if (!validacionCampos.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = validacionCampos.message,
                        errors = validacionCampos.errors,
                        data = null!
                    };
                }

                var validacionDimension = await _validaDimensionCamposService.ValidaDimensionCamposAsync(
                    requestCanonico,
                    defaultDbAlias,
                    camposDinamicos.Data);

                if (!validacionDimension.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = validacionDimension.message,
                        errors = validacionDimension.errors,
                        data = null!
                    };
                }

                var validacionUnicos = await _validaCamposDinamicosUnicosRadicacionService
                    .ValidaCamposDinamicosUnicosRadicacionAsync(
                        requestCanonico,
                        defaultDbAlias,
                        camposDinamicos.Data);

                if (!validacionUnicos.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = validacionUnicos.message,
                        errors = validacionUnicos.errors,
                        data = null!
                    };
                }

                return await _registrarRepository.RegistrarRadicacionEntranteAsync(
                    requestCanonico,
                    idUsuarioRadicacion,
                    idUsuarioGestion,
                    defaultDbAlias,
                    ipUsuario,
                    "RADICACION",
                    estructuraPlantilla.Data,
                    camposDinamicos.Data,
                    parametrosBackendResult.data,
                    citaEstructuraTipoDoEntrante.data);
            }
            catch (Exception ex)
            {
                return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = "Error al registrar radicacion entrante",
                    errors =
                    [
                        new AppError
                        {
                            Field = "RegistrarRadicacionEntranteAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<RegistrarRadicacionEntranteResponseDto> Validation(string field, string message)
        {
            return new AppResponses<RegistrarRadicacionEntranteResponseDto>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = null!
            };
        }

        private static RegistrarRadicacionEntranteRequestDto CanonicalizarRequest(RegistrarRadicacionEntranteRequestDto request)
        {
            var campos = request.Campos
                .Where(c => c != null && !string.IsNullOrWhiteSpace(c.NombreCampo))
                .Select(c => new CampoRadicacionDto
                {
                    IdDetallePlantillaRadicado = c.IdDetallePlantillaRadicado,
                    NombreCampo = c.NombreCampo.Trim(),
                    Valor = c.Valor?.Trim() ?? string.Empty
                })
                .ToList();

            var idTipoRadicado = request.TipoRadicado?.IdTipoRadicado ?? 0;
            if (idTipoRadicado <= 0)
            {
                var campoTipo = campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "IdTipoRadicado", StringComparison.OrdinalIgnoreCase));

                if (campoTipo != null && int.TryParse(campoTipo.Valor, out var parsed) && parsed > 0)
                {
                    idTipoRadicado = parsed;
                }
            }

            var tipoRadicacion = request.TipoRadicado?.TipoRadicacion?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tipoRadicacion))
            {
                var campoTipoRad = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "TipoRadicado", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.NombreCampo, "TipoRadicacion", StringComparison.OrdinalIgnoreCase));
                tipoRadicacion = campoTipoRad?.Valor?.Trim() ?? string.Empty;
            }

            var idTipoPlantillaRdicado = request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado ?? 0;
            if (idTipoPlantillaRdicado <= 0)
            {
                var campoTipoPlantilla = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "Tipo_Radicado_plantilla", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.NombreCampo, "IdTipoPlantillaRdicado", StringComparison.OrdinalIgnoreCase));
                if (campoTipoPlantilla != null && int.TryParse(campoTipoPlantilla.Valor, out var parsedTipoPlantilla) && parsedTipoPlantilla > 0)
                {
                    idTipoPlantillaRdicado = parsedTipoPlantilla;
                }
            }

            var tipoPlantillaRadicado = request.TipoPlantillaRadicado?.TipoPlantillaRadicado?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tipoPlantillaRadicado))
            {
                var campoTipoPlantillaTexto = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "TipoPlantillaRadicado", StringComparison.OrdinalIgnoreCase));
                tipoPlantillaRadicado = campoTipoPlantillaTexto?.Valor?.Trim() ?? string.Empty;
            }

            var radicadoRelacionados = request.radicadoRelacionados
                .Where(r => r != null
                    && (!string.IsNullOrWhiteSpace(r.consecutivoRelacionadohijo)
                        || r.idregistroradicadohijo > 0
                        || r.idplantillahijo > 0))
                .Select(r => new RadicadoRelacionadoDto
                {
                    consecutivoRelacionadohijo = r.consecutivoRelacionadohijo?.Trim() ?? string.Empty,
                    idregistroradicadohijo = r.idregistroradicadohijo,
                    idplantillahijo = r.idplantillahijo
                })
                .ToList();

            return new RegistrarRadicacionEntranteRequestDto
            {
                IdPlantilla = request.IdPlantilla,
                ASUNTO = request.ASUNTO?.Trim() ?? string.Empty,
                Remitente = new RemitenteRadicacionDto
                {
                    Nombre = request.Remitente?.Nombre?.Trim() ?? string.Empty,
                    id_Dest_Ext = request.Remitente?.id_Dest_Ext ?? 0
                },
                Destinatario = new DestinatarioRadicacionDto
                {
                    Destinatario = request.Destinatario?.Destinatario?.Trim() ?? string.Empty,
                    id_Remit_Dest_Int = request.Destinatario?.id_Remit_Dest_Int ?? 0
                },
                Tipo_tramite = new TipoTramiteRadicacionDto
                {
                    Descripcion = request.Tipo_tramite?.Descripcion?.Trim() ?? string.Empty,
                    tipo_doc_entrante = request.Tipo_tramite?.tipo_doc_entrante ?? 0
                },
                RE_flujo_trabajo = new FlujoTrabajoRadicacionDto
                {
                    NombreFlujo = request.RE_flujo_trabajo?.NombreFlujo?.Trim() ?? string.Empty,
                    id_tipo_flujo_workflow = request.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0
                },
                TipoRadicado = new TipoRadicadoEntradaDto
                {
                    TipoRadicacion = tipoRadicacion,
                    IdTipoRadicado = idTipoRadicado
                },
                TipoPlantillaRadicado = new TipoPlantillaRadicadoDto
                {
                    TipoPlantillaRadicado = tipoPlantillaRadicado,
                    IdTipoPlantillaRdicado = idTipoPlantillaRdicado
                },
                expedienteRelacionado = new ExpedienteRelacionadoDto
                {
                    Expediente = request.expedienteRelacionado?.Expediente?.Trim() ?? string.Empty,
                    idExpediente = request.expedienteRelacionado?.idExpediente ?? 0
                },
                radicadoRelacionados = radicadoRelacionados,
                ANEXOS_COR = request.ANEXOS_COR?.Trim() ?? string.Empty,
                FECHALIMITERESPUESTA = request.FECHALIMITERESPUESTA?.Trim() ?? string.Empty,
                numeroFolios = request.numeroFolios,
                Campos = campos
            };
        }

    }
}

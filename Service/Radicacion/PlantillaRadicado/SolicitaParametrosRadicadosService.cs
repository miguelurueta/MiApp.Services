using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Sede;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado
{
    public interface ISolicitaParametrosRadicadosService
    {
        Task<AppResponses<ParametrosRadicadosDto>> SolicitaParametrosRadicados(
            int idUsuarioDestinatario,
            int idTipoDocEntrante,
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    public class SolicitaParametrosRadicadosService : ISolicitaParametrosRadicadosService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ITipoDocEntranteR _tipoDocEntranteRepository;
        private readonly ISedeEmpresaR _sedeEmpresaRepository;

        public SolicitaParametrosRadicadosService(
            IRemitDestInternoR remitDestInternoRepository,
            ITipoDocEntranteR tipoDocEntranteRepository,
            ISedeEmpresaR sedeEmpresaRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _tipoDocEntranteRepository = tipoDocEntranteRepository;
            _sedeEmpresaRepository = sedeEmpresaRepository;
        }

        public async Task<AppResponses<ParametrosRadicadosDto>> SolicitaParametrosRadicados(
            int idUsuarioDestinatario,
            int idTipoDocEntrante,
            int idUsuarioRadicacion,
            string defaultDbAlias)
        {
            if (idUsuarioDestinatario <= 0)
            {
                return Validation("idUsuarioDestinatario", "Id de usuario destinatario requerido");
            }

            if (idTipoDocEntrante <= 0)
            {
                return Validation("idTipoDocEntrante", "Id de tipo documento entrante requerido");
            }

            if (idUsuarioRadicacion <= 0)
            {
                return Validation("idUsuarioRadicacion", "Id de usuario radicador requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            try
            {
                var areaDto = new MiApp.DTOs.DTOs.GestorDocumental.usuario.NombreAreaRemitdestDto
                {
                    IdArea = 0,
                    NombreArea = string.Empty
                };

                var areaResult = await _remitDestInternoRepository
                    .SolicitaIdAreaNombreAreaDestinatario(idUsuarioDestinatario, defaultDbAlias);

                if (!areaResult.success || areaResult.data == null)
                {
                    return new AppResponses<ParametrosRadicadosDto>
                    {
                        success = false,
                        message = string.IsNullOrWhiteSpace(areaResult.message)
                            ? "No se encontró área asociada al destinatario interno."
                            : areaResult.message,
                        errors = areaResult.errors,
                        data = null!
                    };
                }

                areaDto = areaResult.data;

                if (areaDto.IdArea <= 0 || string.IsNullOrWhiteSpace(areaDto.NombreArea))
                {
                    return Validation(
                        "NombreAreaRemitdest",
                        "No se encontró área asociada al destinatario interno.");
                }

                var tipoDocResult = await _tipoDocEntranteRepository
                    .SolicitaEstructuraTipoDoEntrante(idTipoDocEntrante, defaultDbAlias);

                if (!tipoDocResult.success || tipoDocResult.data == null)
                {
                    return new AppResponses<ParametrosRadicadosDto>
                    {
                        success = false,
                        message = tipoDocResult.message,
                        errors = tipoDocResult.errors,
                        data = null!
                    };
                }

                var sedeResult = await _sedeEmpresaRepository
                    .RetornaIdNombreSedeEmpresa(idUsuarioRadicacion, defaultDbAlias);

                if (!sedeResult.success || sedeResult.data == null)
                {
                    return new AppResponses<ParametrosRadicadosDto>
                    {
                        success = false,
                        message = sedeResult.message,
                        errors = sedeResult.errors,
                        data = null!
                    };
                }

               
                return new AppResponses<ParametrosRadicadosDto>
                {
                    success = true,
                    message = "YES",
                    data = new ParametrosRadicadosDto
                    {
                        NombreAreaRemitdest = areaDto,
                        TipoDocEntrante = new TipoDocEntranteParametroDto
                        {
                            IdTipoDocEntrante = tipoDocResult.data.id_Tipo_Doc_Entrante,
                            DescripcionDoc = tipoDocResult.data.Descripcion_Doc ?? string.Empty,
                            SystemPlantillaRadicadoIdPlantilla = tipoDocResult.data.system_plantilla_radicado_id_plantilla,
                            NumeroDiasVence = tipoDocResult.data.numero_dias_vence,
                            EstadoTipoDocumento = tipoDocResult.data.estado_tipo_documento,
                            FlowTipo = tipoDocResult.data.flow_tipo,
                            RequiereRespuesta = tipoDocResult.data.requiere_respuesta,
                            CodigoGabineteWorkflow = tipoDocResult.data.codigo_gabinete_workflow,
                            NombreGabineteWorkflow = tipoDocResult.data.nombre_gabinete_workflow ?? string.Empty,
                            TipoTramite = tipoDocResult.data.tipo_tramite,
                            IdWfFlujoTrabajo = tipoDocResult.data.ID_WF_FLUJOS_TRABAJO,
                            UtilRadicacionSimple = tipoDocResult.data.util_radicacion_simple,
                            UtilEnvioCorreoCertificado = tipoDocResult.data.util_envio_correo_certificado,
                            UtilFirmaDigitalProtocoloRespuesta = tipoDocResult.data.util_firma_digital_protocolo_respuesta,
                            UtilAgregaDigitalProtocoloRespuesta = tipoDocResult.data.util_agrega_digital_protocolo_respuesta
                        },
                        IdSedeNombre = sedeResult.data,
                       
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<ParametrosRadicadosDto>
                {
                    success = false,
                    message = "Error en SolicitaParametrosRadicados",
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "SolicitaParametrosRadicados",
                            Message = ex.Message
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<ParametrosRadicadosDto> Validation(string field, string message)
        {
            return new AppResponses<ParametrosRadicadosDto>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ],
                data = null!
            };
        }
    }
}

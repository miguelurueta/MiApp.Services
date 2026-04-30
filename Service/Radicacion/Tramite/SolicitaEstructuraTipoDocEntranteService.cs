using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface ISolicitaEstructuraTipoDocEntranteService
    {
        Task<AppResponses<TipoDocEntranteParametroDto>> SolicitaEstructuraTipoDocEntranteAsync(
            int idTipoDocEntrante,
            string defaultDbAlias);
    }

    public sealed class SolicitaEstructuraTipoDocEntranteService : ISolicitaEstructuraTipoDocEntranteService
    {
        private readonly ITipoDocEntranteR _tipoDocEntranteRepository;

        public SolicitaEstructuraTipoDocEntranteService(ITipoDocEntranteR tipoDocEntranteRepository)
        {
            _tipoDocEntranteRepository = tipoDocEntranteRepository;
        }

        public async Task<AppResponses<TipoDocEntranteParametroDto>> SolicitaEstructuraTipoDocEntranteAsync(
            int idTipoDocEntrante,
            string defaultDbAlias)
        {
            if (idTipoDocEntrante <= 0)
            {
                return Validation("idTipoDocEntrante", "Id de tipo documento entrante requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            try
            {
                var tipoDocResult = await _tipoDocEntranteRepository
                    .SolicitaEstructuraTipoDoEntrante(idTipoDocEntrante, defaultDbAlias);

                if (!tipoDocResult.success || tipoDocResult.data == null)
                {
                    return new AppResponses<TipoDocEntranteParametroDto>
                    {
                        success = false,
                        message = tipoDocResult.message,
                        errors = tipoDocResult.errors,
                        data = null!
                    };
                }

                return new AppResponses<TipoDocEntranteParametroDto>
                {
                    success = true,
                    message = "YES",
                    data = new TipoDocEntranteParametroDto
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
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<TipoDocEntranteParametroDto>
                {
                    success = false,
                    message = "Error consultando estructura de tipo documento entrante",
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "SolicitaEstructuraTipoDocEntrante",
                            Message = ex.Message
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<TipoDocEntranteParametroDto> Validation(string field, string message)
        {
            return new AppResponses<TipoDocEntranteParametroDto>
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

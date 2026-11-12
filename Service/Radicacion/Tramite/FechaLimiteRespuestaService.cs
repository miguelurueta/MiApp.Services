using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IFechaLimiteRespuestaService
    {
        /// <summary>
        /// Calcula la fecha limite de respuesta de un tramite usando dias habiles.
        /// </summary>
        /// <param name="idTipoTramite">Identificacion del tipo de tramite.</param>
        /// <param name="defaultDbAlias">Alias de conexion a la base de datos.</param>
        /// <param name="fechaBase">Fecha base opcional para calcular desde un radicado existente.</param>
        /// <returns>Respuesta AppResponses con el DTO de fecha limite.</returns>
        Task<AppResponses<FechaLimiteRespuestaDto>> SolicitaFechaLimiteRespuesta(
            int idTipoTramite,
            string defaultDbAlias,
            DateTime? fechaBase = null);
    }

    public sealed class FechaLimiteRespuestaService : IFechaLimiteRespuestaService
    {
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly ITotalDiasVencimientoTramiteRepository _diasVencimientoRepository;
        private readonly IListaDiasFeriadosTramiteRepository _diasFeriadosRepository;
        private readonly IMapper _mapper;
        private readonly Func<DateTime> _todayProvider;

        public FechaLimiteRespuestaService(
            ISystemPlantillaRadicadoR plantillaRepository,
            ITotalDiasVencimientoTramiteRepository diasVencimientoRepository,
            IListaDiasFeriadosTramiteRepository diasFeriadosRepository,
            IMapper mapper)
            : this(plantillaRepository, diasVencimientoRepository, diasFeriadosRepository, mapper, () => DateTime.Today)
        {
        }

        internal FechaLimiteRespuestaService(
            ISystemPlantillaRadicadoR plantillaRepository,
            ITotalDiasVencimientoTramiteRepository diasVencimientoRepository,
            IListaDiasFeriadosTramiteRepository diasFeriadosRepository,
            IMapper mapper,
            Func<DateTime> todayProvider)
        {
            _plantillaRepository = plantillaRepository;
            _diasVencimientoRepository = diasVencimientoRepository;
            _diasFeriadosRepository = diasFeriadosRepository;
            _mapper = mapper;
            _todayProvider = todayProvider;
        }

        /// <summary>
        /// Calcula la fecha limite de respuesta de un tramite usando dias habiles.
        /// </summary>
        /// <param name="idTipoTramite">Identificacion del tipo de tramite.</param>
        /// <param name="defaultDbAlias">Alias de conexion a la base de datos.</param>
        /// <param name="fechaBase">Fecha base opcional para calcular desde un radicado existente.</param>
        /// <returns>Respuesta AppResponses con el DTO de fecha limite.</returns>
        public async Task<AppResponses<FechaLimiteRespuestaDto>> SolicitaFechaLimiteRespuesta(
            int idTipoTramite,
            string defaultDbAlias,
            DateTime? fechaBase = null)
        {
            if (idTipoTramite <= 0)
            {
                return new AppResponses<FechaLimiteRespuestaDto>
                {
                    success = false,
                    message = "IdTipoTramite requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "idTipoTramite",
                            Message = "IdTipoTramite requerido",
                            Type = "Validation"
                        }
                    ],
                    data = null!
                };
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return new AppResponses<FechaLimiteRespuestaDto>
                {
                    success = false,
                    message = "DefaultDbAlias requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "defaultDbAlias",
                            Message = "DefaultDbAlias requerido",
                            Type = "Validation"
                        }
                    ],
                    data = null!
                };
            }

            try
            {
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantillaResult = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);
                if (!plantillaResult.success || plantillaResult.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<FechaLimiteRespuestaDto>(
                        plantillaResult, null, "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
                        "No fue posible validar la plantilla de radicación.");
                }

                var idPlantilla = plantillaResult.data.id_Plantilla;

                var diagnosticoTramite = new DatabaseOperationDiagnostics();
                var diasResult = _diasVencimientoRepository is ITotalDiasVencimientoTramiteConDiagnostico consultaTramite
                    ? await consultaTramite.ConsultarDiasVencimientoConDiagnosticoAsync(idPlantilla, idTipoTramite, defaultDbAlias, diagnosticoTramite)
                    : await _diasVencimientoRepository.SolicitaTotalDiasVencimientoTramite(idPlantilla, idTipoTramite, defaultDbAlias);

                if (!diasResult.success)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<FechaLimiteRespuestaDto>(
                        new AppResponses<SystemPlantillaRadicado> { success = false, meta = new AppMeta
                        { Metadata = new Dictionary<string, object?> { ["Operation"] = "read-da-procedure",
                            ["TechnicalCode"] = diasResult.meta?.Metadata?.GetValueOrDefault("TechnicalCode") ?? "TRAMITE_CONSULTA_SIN_CAUSA_TECNICA" } } }, null,
                        "RADICACION_FECHA_TRAMITE_REPOSITORY_ERROR", "Error consultando dias vencidos del tramite", campo: "IdTipoTramite");
                }

                if (diasResult.meta?.Metadata?.GetValueOrDefault("TramitePertenecePlantilla") is false)
                    return ErroresSeleccionPlantilla.RechazarTramiteDeOtraPlantilla<FechaLimiteRespuestaDto>(null);

                if (diasResult.data <= 0)
                {
                    return new AppResponses<FechaLimiteRespuestaDto>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null!
                    };
                }

                var feriadosResult = await _diasFeriadosRepository.SolicitaListaDiasFeriados(defaultDbAlias);
                if (!feriadosResult.success)
                {
                    return new AppResponses<FechaLimiteRespuestaDto>
                    {
                        success = false,
                        message = feriadosResult.message,
                        errors = feriadosResult.errors,
                        data = null!
                    };
                }

                var feriados = BuildHolidaySet(feriadosResult.data ?? []);
                var startDate = (fechaBase ?? _todayProvider()).Date;
                var fechaLimite = CalcularFechaVencimientoLaboral(startDate, diasResult.data, feriados);

                var model = new FechaLimiteRespuestaModel
                {
                    IdTipoTramite = idTipoTramite,
                    IdPlantilla = idPlantilla,
                    DiasVencimiento = diasResult.data,
                    FechaLimiteRespuesta = fechaLimite.ToString("yyyy-MM-dd")
                };

                return new AppResponses<FechaLimiteRespuestaDto>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = _mapper.Map<FechaLimiteRespuestaDto>(model)
                };
            }
            catch
            {
                return new AppResponses<FechaLimiteRespuestaDto>
                {
                    success = false,
                    message = "Error calculando fecha limite de respuesta",
                    errors =
                    [
                        new AppError
                        {
                            Field = "IdTipoTramite",
                            Message = "Error calculando fecha limite de respuesta",
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static HashSet<DateTime> BuildHolidaySet(IEnumerable<string> holidayStrings)
        {
            var holidays = new HashSet<DateTime>();
            foreach (var item in holidayStrings)
            {
                if (DateTime.TryParse(item, out var date))
                {
                    holidays.Add(date.Date);
                }
            }

            return holidays;
        }

        /// <summary>Normaliza la base no laboral y cuenta los días hábiles siguientes según la regla de Radicación.</summary>
        /// <param name="startDate">Fecha base documental sin componente de hora.</param>
        /// <param name="businessDays">Cantidad configurada de días de vencimiento.</param>
        /// <param name="holidays">Fechas no laborables configuradas por la aplicación.</param>
        /// <returns>Fecha de vencimiento calculada sin modificar la entrada del registro.</returns>
        private static DateTime CalcularFechaVencimientoLaboral(DateTime startDate, int businessDays, HashSet<DateTime> holidays)
        {
            var current = startDate.Date;
            while (!IsBusinessDay(current, holidays)) current = current.AddDays(1);
            var added = 0;

            while (added < businessDays)
            {
                current = current.AddDays(1);
                if (IsBusinessDay(current, holidays))
                {
                    added++;
                }
            }

            return current;
        }

        private static bool IsBusinessDay(DateTime date, HashSet<DateTime> holidays)
        {
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                return false;
            }

            return !holidays.Contains(date.Date);
        }
    }

    public sealed class FechaLimiteRespuestaModel
    {
        public int IdTipoTramite { get; set; }
        public int IdPlantilla { get; set; }
        public int DiasVencimiento { get; set; }
        public string FechaLimiteRespuesta { get; set; } = string.Empty;
    }
}

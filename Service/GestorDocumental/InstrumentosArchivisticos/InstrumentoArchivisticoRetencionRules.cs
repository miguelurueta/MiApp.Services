using System.Globalization;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public static class InstrumentoArchivisticoRetencionRules
{
    public const string MissingConfigurationWarning = "INSTRUMENTO_RETENCION_NOT_CONFIGURED";

    public static bool TryParseFechaBase(string? value, out DateTime fechaBase) =>
        DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out fechaBase);

    public static InstrumentoArchivisticoRetencionDto Calculate(
        int idInstrumento,
        int idTipoInstrumento,
        int idSerie,
        int? idSubSerie,
        DateTime fechaBase,
        InstrumentoRetencionConfigurationRow configuration)
    {
        var normalized = DateTime.SpecifyKind(fechaBase.Date, DateTimeKind.Unspecified);
        DateTime? gestion = null;
        DateTime? central = null;
        var warnings = new List<string>();

        switch (idTipoInstrumento)
        {
            case 1:
                if (configuration.TiempoRetencionGestion <= 0)
                {
                    warnings.Add(MissingConfigurationWarning);
                    break;
                }

                gestion = normalized.AddYears(configuration.TiempoRetencionGestion);
                if (configuration.TiempoRetencionCentral > 0)
                    central = gestion.Value.AddYears(configuration.TiempoRetencionCentral);
                break;
            case 2:
                if (configuration.TiempoRetencionCentral <= 0)
                {
                    warnings.Add(MissingConfigurationWarning);
                    break;
                }

                central = normalized.AddYears(configuration.TiempoRetencionCentral);
                break;
            default:
                throw new NotSupportedException(InstrumentoArchivisticoErrorCatalog.TypeUnsupported);
        }

        return new InstrumentoArchivisticoRetencionDto
        {
            IdInstrumento = idInstrumento,
            IdTipoInstrumento = idTipoInstrumento,
            TipoInstrumento = idTipoInstrumento == 1 ? "TRD" : "TVD",
            IdSerie = idSerie,
            IdSubSerie = idSubSerie,
            FechaBase = normalized,
            FechaRetencionGestion = gestion,
            FechaRetencionCentral = central,
            Warnings = warnings
        };
    }
}

using System;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface ISolicitaCuerpoRadicadoService
    {
        string ConstruirConsecutivoRadicado(
            int idArea,
            int codigoPlantilla,
            string consecutivoRadicadoString,
            SolicitaCuerpoRadicadoConfig? config = null,
            DateTime? fechaRadicado = null);
    }

    public sealed class SolicitaCuerpoRadicadoConfig
    {
        public int AreaPadLength { get; init; } = 4;
        public int PlantillaPadLength { get; init; } = 2;
        public int YearDigits { get; init; } = 2;
    }

    public sealed class SolicitaCuerpoRadicadoService : ISolicitaCuerpoRadicadoService
    {
        public string ConstruirConsecutivoRadicado(
            int idArea,
            int codigoPlantilla,
            string consecutivoRadicadoString,
            SolicitaCuerpoRadicadoConfig? config = null,
            DateTime? fechaRadicado = null)
        {
            var settings = config ?? new SolicitaCuerpoRadicadoConfig();
            ValidateSettings(settings);

            var yearText = (fechaRadicado ?? DateTime.Now).Year.ToString();
            var anioRadic = yearText.Length <= settings.YearDigits
                ? yearText.PadLeft(settings.YearDigits, '0')
                : yearText.Substring(yearText.Length - settings.YearDigits, settings.YearDigits);

            var preConsecutivo =
                anioRadic +
                idArea.ToString().PadLeft(settings.AreaPadLength, '0') +
                codigoPlantilla.ToString().PadLeft(settings.PlantillaPadLength, '0');

            var consecutivoNormalizado = (consecutivoRadicadoString ?? string.Empty).PadLeft(5, '0');
            return preConsecutivo + consecutivoNormalizado;
        }

        private static void ValidateSettings(SolicitaCuerpoRadicadoConfig settings)
        {
            if (settings.AreaPadLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings.AreaPadLength), "AreaPadLength must be greater than zero.");
            }

            if (settings.PlantillaPadLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings.PlantillaPadLength), "PlantillaPadLength must be greater than zero.");
            }

            if (settings.YearDigits <= 0 || settings.YearDigits > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(settings.YearDigits), "YearDigits must be between 1 and 4.");
            }
        }
    }
}


using System;
using System.Globalization;
using System.Threading.Tasks;

namespace MiApp.Services.Service.DateHelper
{
    public interface IDateHelper
    {
        Task<FechaResultado> FormateaFechaAsync();
        Task<Tuple<string, string>> FormateaFechabBsdAsync(DateTime? fechaEntrada);
        Task<Tuple<string, string>> FormateaFechaFrameAsync(object fechaFrame);
        Task<Tuple<string, string>> FormateaFechaTimeFrameworkAsync(DateTime fechaDate);
        Task<Tuple<bool, string>> EsFechaMenorAsync(string fecha1, string fecha2);
    }

    public class DateHelper : IDateHelper
    {
        /// <summary>
        /// Formatea la fecha actual al formato "yyyy/MM/dd HH:mm:ss".
        /// </summary>

        public async Task<FechaResultado> FormateaFechaAsync()
        {
            return await Task.Run(() =>
            {
                var result = new FechaResultado();

                try
                {
                    DateTime fechaActual = DateTime.Now;

                    result.Fecha = fechaActual.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
                    result.FechaDateTIME = fechaActual;  // ⬅️ AHORA TAMBIÉN RETORNA EL DATETIME REAL
                    result.Estado = "YES";
                }
                catch (Exception ex)
                {
                    result.Fecha = "";
                    result.FechaDateTIME = default(DateTime); // ⬅️ Valor seguro en caso de error
                    result.Estado = "#Error formateando fecha: " + ex.Message;
                }

                return result;
            });
        }


        /// <summary>
        /// Convierte múltiples formatos al estándar yyyy-MM-dd.
        /// </summary>
        public async Task<Tuple<string, string>> FormateaFechabBsdAsync(DateTime? fechaEntrada)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // Validar nulo
                    if (!fechaEntrada.HasValue)
                        return Tuple.Create("", "La fecha está vacía o nula.");

                    // Convertir a formato yyyy-MM-dd
                    string fechaFormateada = fechaEntrada.Value
                        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                    return Tuple.Create(fechaFormateada, "YES");
                }
                catch (Exception ex)
                {
                    return Tuple.Create("", $"Error formateando fecha: {ex.Message}");
                }
            });
        }



        /// <summary>
        /// Convierte fecha de un frame a yyyy-MM-dd.
        /// </summary>
        public async Task<Tuple<string, string>> FormateaFechaFrameAsync(object fechaFrame)
        {
            return await Task.Run(() =>
            {
                try
                {
                    DateTime fechaConvertida;

                    if (fechaFrame is DateTime dt)
                    {
                        fechaConvertida = dt;
                    }
                    else if (fechaFrame is string s)
                    {
                        if (!DateTime.TryParse(s, out fechaConvertida))
                            return Tuple.Create("", "Formato de fecha no reconocido.");
                    }
                    else
                    {
                        return Tuple.Create("", "Tipo de dato no soportado.");
                    }

                    return Tuple.Create(fechaConvertida.ToString("yyyy-MM-dd"), "YES");
                }
                catch (Exception ex)
                {
                    return Tuple.Create("", $"Error formateando fecha del frame: {ex.Message}");
                }
            });
        }

        /// <summary>
        /// Replica el comportamiento legacy de Formatea_fecha_time_framework:
        /// ignora la fecha de entrada y retorna la fecha/hora actual del servidor
        /// en formato yyyy-MM-dd HH:mm:ss.
        /// </summary>
        public async Task<Tuple<string, string>> FormateaFechaTimeFrameworkAsync(DateTime fechaDate)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var fechaActual = DateTime.Now.ToString(
                        "yyyy'-'MM'-'dd HH:mm:ss",
                        CultureInfo.InvariantCulture);

                    return Tuple.Create(fechaActual.Trim(), "YES");
                }
                catch (Exception ex)
                {
                    return Tuple.Create(string.Empty, $"Formatea_fecha_time_framework dice {ex.Message}");
                }
            });
        }

        /// <summary>
        /// Determina si fecha1 es menor que fecha2.
        /// </summary>
        public async Task<Tuple<bool, string>> EsFechaMenorAsync(string fecha1, string fecha2)
        {
            return await Task.Run(() =>
            {
                try
                {
                    string[] formatosAceptados =
                    {
                        "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "M/d/yyyy",
                        "yyyy-MM-dd", "yyyy/MM/dd", "dd-MM-yyyy", "d-M-yyyy"
                    };

                    bool ok1 = DateTime.TryParseExact(
                        fecha1, formatosAceptados, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime f1);

                    bool ok2 = DateTime.TryParseExact(
                        fecha2, formatosAceptados, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime f2);

                    if (!ok1 || !ok2)
                        return Tuple.Create(false, "Una o ambas fechas tienen formato inválido.");

                    return Tuple.Create(f1 < f2, "YES");
                }
                catch (Exception ex)
                {
                    return Tuple.Create(false, $"Error comparando fechas: {ex.Message}");
                }
            });
        }
    }
    public class FechaResultado
    {
        public  string Fecha { get; set; }
        public  string Estado { get; set; }
        public DateTime FechaDateTIME { get; set; }
    }

}

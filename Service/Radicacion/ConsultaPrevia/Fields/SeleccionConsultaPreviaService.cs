using System.Globalization;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields;

/// <summary>Comparte opciones y equivalencias acreditadas entre estructura y filtro, sin caché global.</summary>
public interface ISeleccionConsultaPreviaService
{
    /// <summary>Consulta y agrupa las opciones de un campo de selección del contexto autenticado.</summary>
    /// <param name="idPlantilla">ID de plantilla explícito del campo.</param>
    /// <param name="nombreCampo">Nombre físico permitido y configurado por backend.</param>
    /// <param name="alias">Alias autenticado al que pertenece el catálogo.</param>
    /// <param name="cancellationToken">Cancelación de las etapas de lectura.</param>
    /// <returns>Opciones sin duplicados semánticos y equivalencias no ambiguas, o fallo tipado.</returns>
    Task<IReadOnlyList<OpcionSeleccionConsultaPrevia>> ConsultarOpcionesSeleccionConsultaPreviaAsync(
        long idPlantilla, string nombreCampo, string alias, CancellationToken cancellationToken);
}

/// <summary>Agrupa descripciones del catálogo y acredita sus IDs/textos sin inferir opciones desde documentos.</summary>
public sealed class SeleccionConsultaPreviaService : ISeleccionConsultaPreviaService
{
    private readonly ICatalogoSeleccionConsultaPreviaRepository _catalogo;

    /// <summary>Compone la política de selección con la lectura parametrizada del catálogo existente.</summary>
    /// <param name="catalogo">Lectura aislada por alias, plantilla y campo con causa preservada.</param>
    public SeleccionConsultaPreviaService(ICatalogoSeleccionConsultaPreviaRepository catalogo) => _catalogo = catalogo;

    /// <summary>Acredita el campo y obtiene grupos de opciones del catálogo actual sin reutilizar otro contexto.</summary>
    /// <param name="idPlantilla">Plantilla positiva representable como int.</param>
    /// <param name="nombreCampo">GRUPOSOCIAL o MEDIORECEPCION configurado por backend.</param>
    /// <param name="alias">Alias autenticado requerido.</param>
    /// <param name="cancellationToken">Cancelación antes/después de la lectura de catálogo.</param>
    /// <returns>Opciones agrupadas con Value estable y representaciones históricas inequívocas.</returns>
    public async Task<IReadOnlyList<OpcionSeleccionConsultaPrevia>> ConsultarOpcionesSeleccionConsultaPreviaAsync(
        long idPlantilla, string nombreCampo, string alias, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var registros = await _catalogo.ConsultarOpcionesCampoSeleccionAsync(idPlantilla, nombreCampo, alias, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return AgruparOpcionesSeleccionConsultaPrevia(registros);
    }

    /// <summary>Reconoce exclusivamente las dos selecciones autorizadas sin habilitar otros comportamientos dinámicos.</summary>
    /// <param name="nombreCampo">Nombre físico proveniente de metadata backend.</param>
    /// <param name="comportamiento">Comportamiento configurado del campo.</param>
    /// <returns>Verdadero para los campos permitidos con comportamiento SELECCION.</returns>
    public static bool EsCampoSeleccionConsultaPrevia(string nombreCampo, string comportamiento)
        => (string.Equals(nombreCampo, "GRUPOSOCIAL", StringComparison.OrdinalIgnoreCase)
            || string.Equals(nombreCampo, "MEDIORECEPCION", StringComparison.OrdinalIgnoreCase))
            && string.Equals(comportamiento, "SELECCION", StringComparison.OrdinalIgnoreCase);

    /// <summary>Deduplica descripciones y rechaza IDs o tokens que representen más de una opción semántica.</summary>
    /// <param name="registros">Catálogo ya restringido al campo de la plantilla autenticada.</param>
    /// <returns>Grupos ordenados por menor ID, con etiquetas recortadas e IDs/textos equivalentes como strings.</returns>
    public static IReadOnlyList<OpcionSeleccionConsultaPrevia> AgruparOpcionesSeleccionConsultaPrevia(
        IReadOnlyList<RegistroSeleccionConsultaPrevia> registros)
    {
        if (registros.Any(r => r.IdValor <= 0 || string.IsNullOrWhiteSpace(r.Texto))
            || registros.GroupBy(r => r.IdValor).Any(g => g.Select(r => r.Texto.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1))
            throw CrearFalloConfiguracionSeleccionConsultaPrevia();
        var opciones = registros.GroupBy(r => r.Texto.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(grupo =>
            {
                var primero = grupo.OrderBy(r => r.IdValor).First();
                return new OpcionSeleccionConsultaPrevia
                {
                    Valor = primero.IdValor.ToString(CultureInfo.InvariantCulture), Etiqueta = primero.Texto.Trim(),
                    Equivalencias = grupo.Select(r => r.IdValor.ToString(CultureInfo.InvariantCulture))
                        .Concat(grupo.SelectMany(r => new[] { r.Texto, r.Texto.Trim() }))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                };
            }).OrderBy(o => long.Parse(o.Valor, CultureInfo.InvariantCulture)).ToArray();
        var propietario = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var opcion in opciones)
        foreach (var token in opcion.Equivalencias)
        {
            var normalizado = token.Trim();
            if (propietario.TryGetValue(normalizado, out var anterior) && anterior != opcion.Valor)
                throw CrearFalloConfiguracionSeleccionConsultaPrevia();
            propietario[normalizado] = opcion.Valor;
        }
        return opciones;
    }

    /// <summary>Rechaza una configuración ambigua con motivo controlado sin publicar contenido del catálogo.</summary>
    /// <returns>Excepción interna cuyo diagnóstico distingue incompatibilidad de un fallo de proveedor.</returns>
    private static DatabaseOperationDiagnosticException CrearFalloConfiguracionSeleccionConsultaPrevia()
    {
        var diagnostico = new DatabaseOperationDiagnostics();
        diagnostico.Capture("consulta-previa-documental-EsquemaIncompatible", null);
        return new DatabaseOperationDiagnosticException(diagnostico);
    }
}

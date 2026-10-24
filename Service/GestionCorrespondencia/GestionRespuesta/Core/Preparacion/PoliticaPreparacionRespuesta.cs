using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.Models.Models.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;

public interface IPoliticaPreparacionRespuesta
{
    (PoliticaPreparacionDto Politica, IReadOnlyList<BloqueoPreparacionDto> Bloqueos) Resolver(PoliticaPreparacionRow? fuente);
}

public sealed class PoliticaPreparacionRespuesta : IPoliticaPreparacionRespuesta
{
    public (PoliticaPreparacionDto Politica, IReadOnlyList<BloqueoPreparacionDto> Bloqueos) Resolver(PoliticaPreparacionRow? fuente)
    {
        var bloqueos = new List<BloqueoPreparacionDto>();
        var desconocida = new OpcionPreparacionDto(false, false, false, false, "Configuración no verificable.");
        var correo = desconocida;
        var centro = desconocida;
        if (fuente?.Canal is 0 or 1)
        {
            var electronico = fuente.Canal == 1;
            correo = new(electronico, true, electronico, !electronico,
                electronico ? "El trámite exige canal electrónico." : "El trámite permite solicitar correo adicional.");
            centro = new(!electronico, true, !electronico, electronico,
                electronico ? "El trámite permite solicitar centro de envío adicional." : "El trámite exige centro de envío.");
        }
        else bloqueos.Add(new("PREPARACION_CANAL_DESCONOCIDO", "No se pudo determinar el canal requerido del trámite."));

        var firma = desconocida;
        if (fuente is not null && fuente.FirmaDigital is null or 0)
            firma = new(false, false, false, false, "Firma digital no exigida; no hay autorización acreditada para firma opcional.");
        else if (fuente?.FirmaDigital == 1)
            firma = new(true, true, true, false, "El trámite exige firma digital del PDF.");
        else bloqueos.Add(new("PREPARACION_FIRMA_CONFIGURACION_INVALIDA", "La configuración de firma digital no es válida."));

        bool? certificado = fuente?.CorreoCertificado switch { 0 or null => false, 1 => true, _ => null };
        if (fuente is null || certificado is null)
            bloqueos.Add(new("PREPARACION_CORREO_CONFIGURACION_INVALIDA", "No se pudo verificar la modalidad del correo."));
        if (fuente?.Canal == 1)
            bloqueos.Add(new("PREPARACION_CANAL_NO_INTEGRADO", "El envío electrónico aún no está integrado."));
        return (new(correo, firma, centro, certificado, false), bloqueos);
    }
}

using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public interface IExpedienteIndiceXmlWriter
    {
        Task<ExpedienteIndiceXmlUpdateResult> UpdateAsync(string rutaArchivoXml, ExpedienteIndiceXmlDocumentModel document);
    }
}

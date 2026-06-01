using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;

using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public interface IExpedienteIndiceXmlWriter
    {
        Task<ExpedienteIndiceXmlUpdateResult> UpdateAsync(
            string rutaArchivoXml,
            ExpedienteIndiceXmlDocumentModel document,
            StoragePerfContext? perfContext = null);
    }
}

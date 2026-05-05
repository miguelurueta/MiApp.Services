using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public interface IExpedienteIndiceXmlBuilder
    {
        ExpedienteIndiceXmlDocumentModel Build(
            StorageContext context,
            StorageTransactionResult transactionResult,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath);
    }
}

using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.IO;
using System.Xml;
using System;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StorageXmlWriter : IStorageXmlWriter
    {
        private readonly IStoragePathResolver _pathResolver;
        private readonly ILogger<StorageXmlWriter> _logger;

        public StorageXmlWriter(IStoragePathResolver pathResolver, ILogger<StorageXmlWriter> logger)
        {
            _pathResolver = pathResolver;
            _logger = logger;
        }

        public async Task<string> WriteAsync(
            StorageFilePlanModel plan,
            StorageXmlModel xmlModel,
            StorageCompensationPlan compensationPlan,
            string requestId)
        {
            if (plan == null)
            {
                throw new StoragePhysicalException("StorageFilePlanModel requerido");
            }

            if (xmlModel == null)
            {
                throw new StoragePhysicalException("StorageXmlModel requerido");
            }

            var xmlName = string.IsNullOrWhiteSpace(plan.NombreXml)
                ? $"{Path.GetFileNameWithoutExtension(plan.NombreArchivoPrincipal)}.xml"
                : plan.NombreXml;
            var xmlPath = Path.Combine(plan.RutaFinal, xmlName);
            var tempXmlPath = xmlPath + ".tmp";

            if (File.Exists(xmlPath))
            {
                throw new StoragePhysicalException($"XML destino ya existe: {xmlName}");
            }

            var settings = new XmlWriterSettings
            {
                Async = true,
                Indent = true,
                OmitXmlDeclaration = false,
                NewLineHandling = NewLineHandling.Entitize
            };

            await using (var stream = new FileStream(tempXmlPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var xmlWriter = XmlWriter.Create(stream, settings))
            {
                await xmlWriter.WriteStartDocumentAsync();
                await xmlWriter.WriteStartElementAsync(null, "Gabinetes", null);
                await xmlWriter.WriteStartElementAsync(null, "Gabinete", null);

                await xmlWriter.WriteAttributeStringAsync(null, "ID", null, xmlModel.IdAlmacen.ToString());
                await xmlWriter.WriteAttributeStringAsync(null, "DISC", null, xmlModel.Disco.ToString());
                await xmlWriter.WriteAttributeStringAsync(null, "PAG", null, xmlModel.Paginas.ToString());
                await xmlWriter.WriteAttributeStringAsync(null, "IDEX", null, xmlModel.Carpeta.ToString());
                await xmlWriter.WriteAttributeStringAsync(null, "USER", null, xmlModel.Usuario);
                await xmlWriter.WriteAttributeStringAsync(null, "DATE1", null, DateTime.Now.ToString("yyyy/MM/dd"));
                await xmlWriter.WriteAttributeStringAsync(null, "TIME1", null, DateTime.Now.ToString("HH:mm:ss"));

                foreach (var pair in xmlModel.Metadata)
                {
                    var key = SanitizeXmlName(pair.Key);
                    await xmlWriter.WriteAttributeStringAsync(null, key, null, pair.Value ?? string.Empty);
                }
                await xmlWriter.WriteEndElementAsync();
                await xmlWriter.WriteEndElementAsync();
                await xmlWriter.WriteEndDocumentAsync();
                await xmlWriter.FlushAsync();
            }

            File.Move(tempXmlPath, xmlPath, overwrite: false);
            compensationPlan.XmlTemporales.Add(tempXmlPath);
            compensationPlan.XmlFinales.Add(xmlPath);

            _logger.LogInformation(
                "xml generado requestId={RequestId} xml={XmlFile}",
                requestId,
                Path.GetFileName(xmlPath));

            return xmlPath;
        }

        private static string SanitizeXmlName(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return "Campo";
            }

            var cleaned = new string(key.Trim().Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return "Campo";
            }

            if (!char.IsLetter(cleaned[0]) && cleaned[0] != '_')
            {
                return $"F_{cleaned}";
            }

            return cleaned;
        }
    }
}

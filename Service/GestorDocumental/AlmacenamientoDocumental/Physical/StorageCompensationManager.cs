using System.IO;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StorageCompensationManager : IStorageCompensationManager
    {
        private readonly ILogger<StorageCompensationManager> _logger;

        public StorageCompensationManager(ILogger<StorageCompensationManager> logger)
        {
            _logger = logger;
        }

        public Task ExecuteAsync(StorageCompensationPlan compensationPlan, string requestId)
        {
            if (compensationPlan == null)
            {
                return Task.CompletedTask;
            }

            DeleteFiles(compensationPlan.XmlFinales, requestId, "xml_final");
            DeleteFiles(compensationPlan.XmlIndiceExpedienteFinales, requestId, "xml_indice_final");
            DeleteFiles(compensationPlan.XmlTemporales, requestId, "xml_tmp");
            DeleteFiles(compensationPlan.XmlIndiceExpedienteTemporales, requestId, "xml_indice_tmp");
            DeleteFiles(compensationPlan.ArchivosFinales, requestId, "file_final");
            DeleteFiles(compensationPlan.ArchivosTemporales, requestId, "file_tmp");
            DeleteDirectories(compensationPlan.DirectoriosCreados, requestId);

            _logger.LogInformation("compensation completada requestId={RequestId}", requestId);
            return Task.CompletedTask;
        }

        private void DeleteFiles(IEnumerable<string> files, string requestId, string phase)
        {
            foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                        _logger.LogInformation(
                            "compensation remove file requestId={RequestId} phase={Phase} file={FileName}",
                            requestId,
                            phase,
                            Path.GetFileName(file));
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "compensation warning requestId={RequestId} phase={Phase} file={FileName}",
                        requestId,
                        phase,
                        Path.GetFileName(file));
                }
            }
        }

        private void DeleteDirectories(IEnumerable<string> directories, string requestId)
        {
            foreach (var dir in directories
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(d => d.Length))
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    {
                        Directory.Delete(dir, recursive: false);
                        _logger.LogInformation(
                            "compensation remove dir requestId={RequestId} dir={DirectoryName}",
                            requestId,
                            Path.GetFileName(dir));
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "compensation warning requestId={RequestId} phase=dir directory={Directory}",
                        requestId,
                        dir);
                }
            }
        }
    }
}


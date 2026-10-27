using System.Security.Cryptography;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.Common.Audit;
using MiApp.Repository.Repositorio.GestorDocumental.Common.Audit;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ReemplazoPdf
{
    public interface IReemplazoPdfStorageReplacementExecutor
    {
        Task<ReemplazoPdfStorageReplacementResult> ExecuteAsync(ReemplazoPdfStorageReplacementCommand command);
    }

    public sealed class ReemplazoPdfStorageReplacementExecutor : IReemplazoPdfStorageReplacementExecutor
    {
        private readonly IStorageProcessingAdmissionService? _processing;
        private readonly IStorageUploadPathResolver _uploadPathResolver;
        private readonly ILogDocuarchiRepository _replacementLogRepository;
        private readonly ILogger<ReemplazoPdfStorageReplacementExecutor> _logger;

        public ReemplazoPdfStorageReplacementExecutor(
            IStorageUploadPathResolver uploadPathResolver,
            ILogDocuarchiRepository replacementLogRepository,
            ILogger<ReemplazoPdfStorageReplacementExecutor> logger,
            IStorageProcessingAdmissionService? processing = null)
        {
            _processing = processing;
            _uploadPathResolver = uploadPathResolver;
            _replacementLogRepository = replacementLogRepository;
            _logger = logger;
        }

        public async Task<ReemplazoPdfStorageReplacementResult> ExecuteAsync(ReemplazoPdfStorageReplacementCommand command)
        {
            Validate(command);

            var targetFile = Path.GetFullPath(command.TargetFile);
            var replacementFile = Path.GetFullPath(command.ReplacementPdfPath);
            var originalSize = new FileInfo(targetFile).Length;
            var newSize = new FileInfo(replacementFile).Length;
            var originalHash = await ComputeSha256Async(targetFile);
            var newHash = await ComputeSha256Async(replacementFile);
            var backupPath = BuildBackupPath(
                command.NombreGabinete,
                command.IdDocumento,
                Path.GetFileName(targetFile),
                command.RequestId);

            Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
            File.Copy(targetFile, backupPath, overwrite: false);
            File.Copy(replacementFile, targetFile, overwrite: true);

            if (_processing is not null)
                await _processing.RevalidateAfterMutationAsync(command.DefaultDbAlias, command.NombreGabinete, command.IdDocumento, command.RequestId);

            var replacedHash = await ComputeSha256Async(targetFile);
            if (!string.Equals(replacedHash, newHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(command.HashMismatchMessage);
            }

            var result = new ReemplazoPdfStorageReplacementResult
            {
                RutaArchivoFinal = targetFile.Replace('\\', '/'),
                RutaRespaldo = backupPath.Replace('\\', '/'),
                TamanoAnteriorBytes = originalSize,
                TamanoNuevoBytes = newSize,
                HashAnteriorSha256 = originalHash,
                HashNuevoSha256 = newHash
            };

            try
            {
                await _replacementLogRepository.InsertAsync(command.BuildLogEntry(result), command.DefaultDbAlias.Trim());
            }
            catch (Exception ex)
            {
                _logger.LogCritical(
                    ex,
                    "Inconsistencia hibrida: reemplazo fisico aplicado pero auditoria fallo requestId={RequestId} operacion={Operacion} gabinete={Gabinete} idDocumento={IdDocumento} rutaArchivoFinal={RutaArchivoFinal}",
                    command.RequestId,
                    command.OperationName,
                    command.NombreGabinete,
                    command.IdDocumento,
                    result.RutaArchivoFinal);
                throw;
            }

            return result;
        }

        private string BuildBackupPath(string nombreGabinete, long idDocumento, string fileName, string requestId)
        {
            var tempRoot = _uploadPathResolver.GetTempRoot();
            return ReplacementBackupPathBuilder.Build(
                tempRoot,
                nombreGabinete,
                idDocumento,
                fileName,
                requestId,
                DateTime.UtcNow);
        }

        private static void Validate(ReemplazoPdfStorageReplacementCommand command)
        {
            if (command == null) throw new InvalidOperationException("Command requerido");
            if (string.IsNullOrWhiteSpace(command.TargetFile)) throw new InvalidOperationException("TargetFile requerido");
            if (!File.Exists(command.TargetFile)) throw new FileNotFoundException("TargetFile no existe", command.TargetFile);
            if (string.IsNullOrWhiteSpace(command.ReplacementPdfPath)) throw new InvalidOperationException("ReplacementPdfPath requerido");
            if (!File.Exists(command.ReplacementPdfPath)) throw new FileNotFoundException("ReplacementPdfPath no existe", command.ReplacementPdfPath);
            if (string.IsNullOrWhiteSpace(command.NombreGabinete)) throw new InvalidOperationException("NombreGabinete requerido");
            if (command.IdDocumento <= 0) throw new InvalidOperationException("IdDocumento invalido");
            if (string.IsNullOrWhiteSpace(command.RequestId)) throw new InvalidOperationException("RequestId requerido");
            if (string.IsNullOrWhiteSpace(command.DefaultDbAlias)) throw new InvalidOperationException("DefaultDbAlias requerido");
            if (command.BuildLogEntry == null) throw new InvalidOperationException("BuildLogEntry requerido");
        }

        private static async Task<string> ComputeSha256Async(string filePath)
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await SHA256.HashDataAsync(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    public sealed class ReemplazoPdfStorageReplacementCommand
    {
        public required string TargetFile { get; init; }
        public required string ReplacementPdfPath { get; init; }
        public required string NombreGabinete { get; init; }
        public long IdDocumento { get; init; }
        public required string RequestId { get; init; }
        public required string DefaultDbAlias { get; init; }
        public string OperationName { get; init; } = "REEMPLAZO_PDF";
        public string HashMismatchMessage { get; init; } = "Hash del archivo reemplazado no coincide con el PDF preparado";
        public required Func<ReemplazoPdfStorageReplacementResult, LogDocuarchiEntryModel> BuildLogEntry { get; init; }
    }

    public sealed class ReemplazoPdfStorageReplacementResult
    {
        public string RutaArchivoFinal { get; init; } = string.Empty;
        public string RutaRespaldo { get; init; } = string.Empty;
        public long TamanoAnteriorBytes { get; init; }
        public long TamanoNuevoBytes { get; init; }
        public string HashAnteriorSha256 { get; init; } = string.Empty;
        public string HashNuevoSha256 { get; init; } = string.Empty;
    }
}

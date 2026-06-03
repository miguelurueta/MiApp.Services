using System;
using System.IO;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ReemplazoPdf
{
    public static class ReplacementBackupPathBuilder
    {
        public static string Build(
            string tempRoot,
            string nombreGabinete,
            long idDocumento,
            string fileName,
            string requestId,
            DateTime utcNow)
        {
            var backupDir = Path.GetFullPath(Path.Combine(
                tempRoot,
                "replacement-versions",
                nombreGabinete,
                idDocumento.ToString(),
                utcNow.ToString("yyyyMMddHHmmssfff"),
                requestId));
            EnsureUnderRoot(backupDir, tempRoot);

            var backupFile = Path.GetFullPath(Path.Combine(backupDir, fileName));
            EnsureUnderRoot(backupFile, tempRoot);
            return backupFile;
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(fullPath).StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Path traversal detectado");
            }
        }
    }
}

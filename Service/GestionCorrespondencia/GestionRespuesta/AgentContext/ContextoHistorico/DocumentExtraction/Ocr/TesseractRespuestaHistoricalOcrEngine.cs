using System.Diagnostics;
using System.Text;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Services.Service.DocumentProcessing.Ocr.Configuration;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr
{
    public sealed class TesseractRespuestaHistoricalOcrEngine : IConfiguredRespuestaHistoricalOcrEngine
    {
        private readonly RespuestaHistoricalOcrOptions _options;
        private readonly ILogger<TesseractRespuestaHistoricalOcrEngine> _logger;

        public TesseractRespuestaHistoricalOcrEngine(
            IOptions<RespuestaHistoricalOcrOptions> options,
            ILogger<TesseractRespuestaHistoricalOcrEngine> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        public Task<RespuestaHistoricalOcrResult> ExtractConfiguredAsync(RespuestaHistoricalOcrRequest request,
            OcrConfigurationSnapshot snapshot, CancellationToken token = default)
        {
            // A fresh options instance prevents one job from changing another
            // job or a legacy synchronous caller on the shared engine.
            var selected = new RespuestaHistoricalOcrOptions {
                Enabled = _options.Enabled, Provider = snapshot.Provider, Languages = snapshot.Languages,
                TimeoutSeconds = snapshot.TimeoutSeconds, MinTextLength = snapshot.MinTextLength,
                MinMeanConfidence = (int)Math.Ceiling(snapshot.MinMeanConfidence),
                OcrMyPdfForceOcr = snapshot.ForceOcr, OcrMyPdfRedoOcr = snapshot.RedoOcr,
                OcrMyPdfSkipText = snapshot.SkipText, OcrMyPdfDeskew = snapshot.Deskew,
                OcrMyPdfOptimize = snapshot.OptimizeLevel, OcrMyPdfJobs = Math.Clamp(snapshot.MaxParallelJobs, 1, 8),
                TesseractExecutablePath = _options.TesseractExecutablePath,
                OcrMyPdfExecutablePath = _options.OcrMyPdfExecutablePath,
                GhostscriptExecutablePath = _options.GhostscriptExecutablePath,
                ArtifactsRootPath = _options.ArtifactsRootPath, ArtifactStorage = _options.ArtifactStorage,
                TextChunking = _options.TextChunking, SyncExecution = _options.SyncExecution,
                KeepArtifactsOnSuccess = _options.KeepArtifactsOnSuccess, KeepArtifactsOnFailure = _options.KeepArtifactsOnFailure
            };
            return new TesseractRespuestaHistoricalOcrEngine(Options.Create(selected), _logger).ExtractAsync(request, token);
        }

        /// <summary>Ejecuta el proveedor existente conservando texto, calidad y procedencia física de páginas cuando está acreditada.</summary>
        /// <param name="request">Entrada autorizada del trabajo OCR.</param>
        /// <param name="cancellationToken">Cancelación que se propaga al proceso y a las lecturas.</param>
        /// <returns>Texto y páginas internas, o el diagnóstico seguro existente del proveedor.</returns>
        /// <remarks>ExtractAsync conserva el nombre y firma del contrato IRespuestaHistoricalOcrEngine.</remarks>
        public async Task<RespuestaHistoricalOcrResult> ExtractAsync(
            RespuestaHistoricalOcrRequest request,
            CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            var provider = !string.IsNullOrWhiteSpace(request.OcrProvider)
                ? request.OcrProvider.Trim()
                : string.IsNullOrWhiteSpace(_options.Provider) ? "TesseractLocal" : _options.Provider.Trim();
            var languages = string.IsNullOrWhiteSpace(_options.Languages) ? "spa+eng" : _options.Languages.Trim();

            if (!_options.Enabled)
            {
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_DISABLED", "OCR deshabilitado por configuracion", provider, languages, sw.ElapsedMilliseconds, false);
            }

            if (string.IsNullOrWhiteSpace(request.FilePath) || !File.Exists(request.FilePath))
            {
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_SOURCE_NOT_FOUND", "Archivo fuente no disponible para OCR", provider, languages, sw.ElapsedMilliseconds);
            }

            var executable = string.IsNullOrWhiteSpace(_options.TesseractExecutablePath)
                ? "tesseract"
                : _options.TesseractExecutablePath.Trim();

            if (Path.IsPathRooted(executable) && !File.Exists(executable))
            {
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_ENGINE_NOT_FOUND", "Motor OCR local no disponible", provider, languages, sw.ElapsedMilliseconds);
            }

            var artifactDirectory = CreateArtifactDirectory(request);
            try
            {
                if (IsPdf(request))
                {
                    return await ExtraerPdfConPaginasAsync(request, artifactDirectory, provider, languages, sw, cancellationToken);
                }

                return await ExtraerImagenConPaginasAsync(request, artifactDirectory, executable, provider, languages, sw, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                sw.Stop();
                LogUnexpected(request, ex, "OCR");
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_FAILED", "OCR local fallo de forma controlada", provider, languages, sw.ElapsedMilliseconds);
            }
            finally
            {
                if (!_options.KeepArtifactsOnFailure && Directory.Exists(artifactDirectory))
                {
                    TryDeleteDirectory(artifactDirectory);
                }
            }
        }

        /// <summary>Extrae imagen/TIFF con el TSV real de Tesseract, preservando causas controladas y texto.</summary>
        /// <param name="request">Entrada autorizada y límite de texto.</param>
        /// <param name="artifactDirectory">Directorio privado del proceso.</param>
        /// <param name="executable">Ejecutable seleccionado del proveedor.</param>
        /// <param name="provider">Proveedor seleccionado por el trabajo.</param>
        /// <param name="languages">Idiomas efectivos del snapshot.</param>
        /// <param name="sw">Medición de duración de la extracción.</param>
        /// <param name="cancellationToken">Cancelación del proceso y extracción.</param>
        /// <returns>Resultado con procedencia interna cuando puede acreditarse, incluidos resultados de baja calidad con texto.</returns>
        private async Task<RespuestaHistoricalOcrResult> ExtraerImagenConPaginasAsync(
            RespuestaHistoricalOcrRequest request,
            string artifactDirectory,
            string executable,
            string provider,
            string languages,
            Stopwatch sw,
            CancellationToken cancellationToken)
        {
            var outputBase = Path.Combine(artifactDirectory, "ocr-output");
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };
                startInfo.ArgumentList.Add(request.FilePath);
                startInfo.ArgumentList.Add(outputBase);
                startInfo.ArgumentList.Add("-l");
                startInfo.ArgumentList.Add(languages);
                startInfo.ArgumentList.Add("tsv");
                startInfo.ArgumentList.Add("txt");

                using var process = new Process { StartInfo = startInfo };
                try
                {
                    process.Start();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
                {
                    sw.Stop();
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_ENGINE_NOT_FOUND", "Motor OCR local no disponible", provider, languages, sw.ElapsedMilliseconds);
                }

                using var cancellation = cancellationToken.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
                var stdOutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var stdErrTask = process.StandardError.ReadToEndAsync(cancellationToken);
                var timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, 900));
                var waitTask = process.WaitForExitAsync(cancellationToken);
                var completed = await Task.WhenAny(waitTask, Task.Delay(timeout, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(completed, waitTask) && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    sw.Stop();
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_TIMEOUT", "OCR excedio el timeout configurado", provider, languages, sw.ElapsedMilliseconds);
                }

                var stdOut = await stdOutTask;
                var stdErr = await stdErrTask;
                if (process.ExitCode != 0)
                {
                    sw.Stop();
                    _logger.LogWarning(
                        "Tesseract OCR failed requestId={RequestId} stableSourceId={StableSourceId} exitCode={ExitCode} stderrLength={StderrLength} stdoutLength={StdoutLength}",
                        request.RequestId,
                        request.StableSourceId,
                        process.ExitCode,
                        stdErr?.Length ?? 0,
                        stdOut?.Length ?? 0);
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_FAILED", "OCR local no pudo procesar el documento", provider, languages, sw.ElapsedMilliseconds);
                }

                var txtPath = outputBase + ".txt";
                var tsvPath = outputBase + ".tsv";
                var text = File.Exists(txtPath)
                    ? await File.ReadAllTextAsync(txtPath, Encoding.UTF8, cancellationToken)
                    : string.Empty;
                var tsv = File.Exists(tsvPath)
                    ? await File.ReadAllTextAsync(tsvPath, Encoding.UTF8, cancellationToken)
                    : string.Empty;
                var paginas = ProcedenciaPaginasOcr.ObtenerPaginasTesseract(text, tsv);
                var meanConfidence = RespuestaHistoricalOcrQualityEvaluator.CalculateMeanConfidence(tsv);
                sw.Stop();

                if (!RespuestaHistoricalOcrQualityEvaluator.Passes(text, meanConfidence, _options))
                {
                    return AdjuntarPaginasOcr(RespuestaHistoricalOcrResult.Fail(
                        string.IsNullOrWhiteSpace(text) ? "CTX_HIST_OCR_NO_TEXT" : "CTX_HIST_OCR_LOW_CONFIDENCE",
                        string.IsNullOrWhiteSpace(text) ? "OCR no produjo texto util" : "OCR produjo texto con baja confianza",
                        provider,
                        languages,
                        sw.ElapsedMilliseconds,
                        text: text,
                        meanConfidence: meanConfidence), paginas);
                }

                if (!_options.KeepArtifactsOnSuccess)
                {
                    TryDeleteDirectory(artifactDirectory);
                }

                return AdjuntarPaginasOcr(RespuestaHistoricalOcrResult.Ok(text, provider, languages, meanConfidence, sw.ElapsedMilliseconds), paginas);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                sw.Stop();
                LogUnexpected(request, ex, "Tesseract OCR");
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_FAILED", "OCR local fallo de forma controlada", provider, languages, sw.ElapsedMilliseconds);
            }
        }

        /// <summary>Extrae PDF con OCRmyPDF y lectura paginada del PDF resultante, preservando causas controladas y texto.</summary>
        /// <param name="request">Entrada autorizada y límite de texto.</param>
        /// <param name="artifactDirectory">Directorio privado del proceso.</param>
        /// <param name="provider">Proveedor seleccionado por el trabajo.</param>
        /// <param name="languages">Idiomas efectivos del snapshot.</param>
        /// <param name="sw">Medición de duración de la extracción.</param>
        /// <param name="cancellationToken">Cancelación del proceso y extracción.</param>
        /// <returns>Resultado con procedencia interna cuando puede acreditarse, incluidos resultados de baja calidad con texto.</returns>
        private async Task<RespuestaHistoricalOcrResult> ExtraerPdfConPaginasAsync(
            RespuestaHistoricalOcrRequest request,
            string artifactDirectory,
            string provider,
            string languages,
            Stopwatch sw,
            CancellationToken cancellationToken)
        {
            if (!string.Equals(provider, "OcrMyPdfLocal", StringComparison.OrdinalIgnoreCase))
            {
                sw.Stop();
                return RespuestaHistoricalOcrResult.Fail(
                    "CTX_HIST_OCR_PDF_PROVIDER_REQUIRED",
                    "PDF escaneado requiere proveedor OcrMyPdfLocal",
                    provider,
                    languages,
                    sw.ElapsedMilliseconds);
            }

            var executable = string.IsNullOrWhiteSpace(_options.OcrMyPdfExecutablePath)
                ? "ocrmypdf"
                : _options.OcrMyPdfExecutablePath.Trim();

            if (Path.IsPathRooted(executable) && !File.Exists(executable))
            {
                sw.Stop();
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_PDF_ENGINE_NOT_FOUND", "Motor OCR PDF local no disponible", provider, languages, sw.ElapsedMilliseconds);
            }

            var outputPdf = Path.Combine(artifactDirectory, "ocr-output.pdf");
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                if (_options.OcrMyPdfForceOcr)
                {
                    startInfo.ArgumentList.Add("--force-ocr");
                }
                else if (_options.OcrMyPdfRedoOcr)
                {
                    startInfo.ArgumentList.Add("--redo-ocr");
                }
                else if (_options.OcrMyPdfSkipText)
                {
                    startInfo.ArgumentList.Add("--skip-text");
                }

                if (_options.OcrMyPdfDeskew && (_options.OcrMyPdfForceOcr || !_options.OcrMyPdfRedoOcr))
                {
                    startInfo.ArgumentList.Add("--deskew");
                }

                startInfo.ArgumentList.Add("--optimize");
                startInfo.ArgumentList.Add(Math.Clamp(_options.OcrMyPdfOptimize, 0, 3).ToString(System.Globalization.CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add("--jobs");
                startInfo.ArgumentList.Add(Math.Clamp(_options.OcrMyPdfJobs, 1, 8).ToString(System.Globalization.CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add("-l");
                startInfo.ArgumentList.Add(languages);
                startInfo.ArgumentList.Add(request.FilePath);
                startInfo.ArgumentList.Add(outputPdf);
                AppendToolDirectoryToPath(startInfo, _options.TesseractExecutablePath);
                AppendToolDirectoryToPath(startInfo, _options.OcrMyPdfExecutablePath);
                AppendToolDirectoryToPath(startInfo, _options.GhostscriptExecutablePath);

                using var process = new Process { StartInfo = startInfo };
                try
                {
                    process.Start();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
                {
                    sw.Stop();
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_PDF_ENGINE_NOT_FOUND", "Motor OCR PDF local no disponible", provider, languages, sw.ElapsedMilliseconds);
                }

                using var cancellation = cancellationToken.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
                var stdOutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var stdErrTask = process.StandardError.ReadToEndAsync(cancellationToken);
                var timeout = TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, 1800));
                var waitTask = process.WaitForExitAsync(cancellationToken);
                var completed = await Task.WhenAny(waitTask, Task.Delay(timeout, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(completed, waitTask) && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    sw.Stop();
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_TIMEOUT", "OCR PDF excedio el timeout configurado", provider, languages, sw.ElapsedMilliseconds);
                }

                var stdOut = await stdOutTask;
                var stdErr = await stdErrTask;
                if (process.ExitCode != 0 || !File.Exists(outputPdf))
                {
                    sw.Stop();
                    if (!request.OperationId.StartsWith("storage-dispatch:", StringComparison.Ordinal)) {
                        WriteToolOutput(Path.Combine(artifactDirectory, "ocrmypdf.stdout.log"), stdOut);
                        WriteToolOutput(Path.Combine(artifactDirectory, "ocrmypdf.stderr.log"), stdErr);
                    }
                    _logger.LogWarning(
                        "OCRmyPDF failed requestId={RequestId} stableSourceId={StableSourceId} exitCode={ExitCode} stderrLength={StderrLength} stdoutLength={StdoutLength}",
                        request.RequestId,
                        request.StableSourceId,
                        process.ExitCode,
                        stdErr?.Length ?? 0,
                        stdOut?.Length ?? 0);
                    return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_PDF_FAILED", "OCR PDF local no pudo procesar el documento", provider, languages, sw.ElapsedMilliseconds);
                }

                var extraido = ProcedenciaPaginasOcr.ExtraerTextoPdfPorPaginas(outputPdf, request.MaxChars, cancellationToken);
                var text = extraido.Texto;
                var paginas = extraido.Paginas;
                sw.Stop();
                if (!RespuestaHistoricalOcrQualityEvaluator.Passes(text, null, _options))
                {
                    return AdjuntarPaginasOcr(RespuestaHistoricalOcrResult.Fail(
                        string.IsNullOrWhiteSpace(text) ? "CTX_HIST_OCR_NO_TEXT" : "CTX_HIST_OCR_LOW_CONFIDENCE",
                        string.IsNullOrWhiteSpace(text) ? "OCR PDF no produjo texto util" : "OCR PDF produjo texto con baja confianza",
                        provider,
                        languages,
                        sw.ElapsedMilliseconds,
                        text: text), paginas);
                }

                if (!_options.KeepArtifactsOnSuccess)
                {
                    TryDeleteDirectory(artifactDirectory);
                }

                return AdjuntarPaginasOcr(RespuestaHistoricalOcrResult.Ok(text, provider, languages, null, sw.ElapsedMilliseconds), paginas);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                sw.Stop();
                LogUnexpected(request, ex, "OCRmyPDF");
                return RespuestaHistoricalOcrResult.Fail("CTX_HIST_OCR_PDF_FAILED", "OCR PDF local fallo de forma controlada", provider, languages, sw.ElapsedMilliseconds);
            }
        }

        private void LogUnexpected(RespuestaHistoricalOcrRequest request, Exception error, string provider)
        {
            if (request.OperationId.StartsWith("storage-dispatch:", StringComparison.Ordinal))
                _logger.LogWarning("Storage OCR failure requestId={RequestId} stableSourceId={StableSourceId} provider={Provider} errorCode={ErrorCode}",
                    request.RequestId, request.StableSourceId, provider, "CTX_HIST_OCR_FAILED");
            else _logger.LogWarning(error, "OCR unexpected failure requestId={RequestId} stableSourceId={StableSourceId}", request.RequestId, request.StableSourceId);
        }

        private static void WriteToolOutput(string path, string? content)
        {
            try
            {
                File.WriteAllText(path, TruncateToolOutput(content), Encoding.UTF8);
            }
            catch
            {
                // Diagnostic artifact only; OCR result is still persisted through operational status.
            }
        }

        private static string TruncateToolOutput(string? content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return string.Empty;
            }

            const int maxLength = 4000;
            return content.Length <= maxLength
                ? content
                : content.Substring(0, maxLength);
        }

        private static bool IsPdf(RespuestaHistoricalOcrRequest request)
        {
            var extension = string.IsNullOrWhiteSpace(request.Extension)
                ? Path.GetExtension(request.FilePath)
                : request.Extension;
            return string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Adjunta el mapa al resultado exitoso o de baja calidad sin alterar su texto ni diagnóstico.</summary>
        /// <param name="resultado">Resultado ya evaluado por el engine.</param>
        /// <param name="paginas">Tramos acreditados o null cuando no se pudo conservar la procedencia.</param>
        /// <returns>El mismo resultado con su metadata interna de páginas.</returns>
        private static RespuestaHistoricalOcrResult AdjuntarPaginasOcr(RespuestaHistoricalOcrResult resultado, IReadOnlyList<TramoPaginaOcr>? paginas)
        {
            resultado.Paginas = paginas;
            return resultado;
        }

        private static void AppendToolDirectoryToPath(ProcessStartInfo startInfo, string? executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathRooted(executablePath))
            {
                return;
            }

            var directory = Path.GetDirectoryName(executablePath);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return;
            }

            const string pathKey = "PATH";
            var current = startInfo.Environment.TryGetValue(pathKey, out var value)
                ? value
                : Environment.GetEnvironmentVariable(pathKey) ?? string.Empty;

            if (current.Split(Path.PathSeparator).Any(x => string.Equals(x.Trim(), directory, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            startInfo.Environment[pathKey] = string.IsNullOrWhiteSpace(current)
                ? directory
                : $"{directory}{Path.PathSeparator}{current}";
        }

        private string CreateArtifactDirectory(RespuestaHistoricalOcrRequest request)
        {
            var root = string.IsNullOrWhiteSpace(_options.ArtifactsRootPath)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "ContextoHistorico", "OcrArtifacts")
                : _options.ArtifactsRootPath.Trim();
            var fullRoot = Path.GetFullPath(root);
            Directory.CreateDirectory(fullRoot);
            var safeName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{request.DocumentContextId}-{Guid.NewGuid():N}";
            var directory = Path.GetFullPath(Path.Combine(fullRoot, safeName));
            if (!directory.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Ruta de artefacto OCR invalida");
            }

            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void TryDeleteDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup; operational artifacts can be purged by scheduled maintenance.
            }
        }
    }
}
